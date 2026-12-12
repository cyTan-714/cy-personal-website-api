using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Data;

// What other people see of a route: the saved line with the member's privacy zones cut out of it, and
// (unless they turned it off) the first and last 200 m too, so a run that starts at the front door
// doesn't point at it. Nothing is cut when the route is saved: the member always sees all of it, and a
// zone added later hides old routes as well. This runs each time a route is sent to someone else.
//
// The answer is a list of pieces, each a list of [latitude, longitude]: one piece when nothing is cut,
// none when everything is, and more when a zone cuts through the middle.
public static class RoutePrivacy
{
    // How much of each end is hidden when the member hides the ends
    public const int HiddenEndM = 200;

    // A piece shorter than this, left between two cuts, is dropped: it shows nothing useful and its two
    // cut ends sit on the edges of the gaps, close together
    private const double ShortestPieceM = 10;

    // One member's zones and their hide-the-ends setting
    public sealed record Rules(IReadOnlyList<PrivacyZone> Zones, bool HideEnds)
    {
        // A member with no settings row yet: ends hidden, no zones
        public static readonly Rules Default = new([], true);
    }

    // The rules of some members, by user id, in two queries however many members there are (like
    // whereIn('user_id', $ids)). A member left out of the answer has the default rules.
    public static async Task<Dictionary<string, Rules>> LoadAsync(AppDbContext db, IEnumerable<string> userIds)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<string, Rules>();
        }
        var zones = await db.PrivacyZones
            .AsNoTracking()
            .Where(z => ids.Contains(z.UserId))
            .ToListAsync();
        var showEnds = await db.TrackerSettings
            .AsNoTracking()
            .Where(s => ids.Contains(s.UserId) && s.ShowRouteEnds)
            .Select(s => s.UserId)
            .ToListAsync();
        var byUser = zones.ToLookup(z => z.UserId);
        return ids.ToDictionary(id => id, id => new Rules(byUser[id].ToList(), !showEnds.Contains(id)));
    }

    public static async Task<Rules> LoadAsync(AppDbContext db, string userId) =>
        (await LoadAsync(db, [userId]))[userId];

    // The route as others see it. Works in flat metres around the first point (see Geo.Flat), where a
    // zone is a plain circle. The route is a line measured in metres from its start; each zone hides the
    // stretches of it inside the circle, the ends hide the first and last 200 m, and what's left over is
    // drawn, cut exactly at the edges.
    public static List<List<double[]>> ForOthers(SessionRoute route, Rules rules)
    {
        var count = route.LatE6.Length;
        var pieces = new List<List<double[]>>();
        if (count < 2)
        {
            return pieces;
        }

        var flat = new Geo.Flat(route.LatE6[0] / 1e6, route.LonE6[0] / 1e6);
        var points = new (double X, double Y)[count];
        var along = new double[count];
        for (var i = 0; i < count; i++)
        {
            points[i] = flat.ToMetres(route.LatE6[i] / 1e6, route.LonE6[i] / 1e6);
            if (i > 0)
            {
                along[i] = along[i - 1] + Length(points[i - 1], points[i]);
            }
        }
        var total = along[^1];

        // The stretch that may be shown, before the zones cut it
        var from = rules.HideEnds ? HiddenEndM : 0.0;
        var to = rules.HideEnds ? total - HiddenEndM : total;
        if (to - from < ShortestPieceM)
        {
            return pieces;
        }

        // Every stretch inside a zone, as [start, end] in metres along the route. A zone far away from
        // the route lands far away in flat metres too, and simply cuts nothing.
        var hidden = new List<(double Start, double End)>();
        foreach (var zone in rules.Zones)
        {
            var centre = flat.ToMetres(zone.HiddenLatE6 / 1e6, zone.HiddenLonE6 / 1e6);
            for (var i = 0; i + 1 < count; i++)
            {
                if (Inside(points[i], points[i + 1], centre, zone.RadiusM) is (double t0, double t1))
                {
                    var step = along[i + 1] - along[i];
                    hidden.Add((along[i] + t0 * step, along[i] + t1 * step));
                }
            }
        }

        // Walk along the shown stretch, skipping the hidden ones (sorted, so they're met in order)
        var cursor = from;
        foreach (var (start, end) in hidden.OrderBy(h => h.Start))
        {
            if (start > cursor)
            {
                AddPiece(pieces, flat, points, along, cursor, Math.Min(start, to));
            }
            cursor = Math.Max(cursor, end);
            if (cursor >= to)
            {
                break;
            }
        }
        AddPiece(pieces, flat, points, along, cursor, to);
        return pieces;
    }

    // The part of the stretch from a to b inside a circle, as two fractions of the way from a to b
    // (0 is a, 1 is b), or null when the stretch doesn't go in. A point on the stretch is a + t(b - a);
    // it's on the circle where its distance from the centre is the radius, which is a quadratic in t.
    private static (double, double)? Inside((double X, double Y) a, (double X, double Y) b, (double X, double Y) centre, double radius)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var fx = a.X - centre.X;
        var fy = a.Y - centre.Y;
        var qa = dx * dx + dy * dy;
        var qb = 2 * (fx * dx + fy * dy);
        var qc = fx * fx + fy * fy - radius * radius;
        if (qa == 0)
        {
            // Two points in the same place: inside or not, nothing to cut along
            return null;
        }
        var discriminant = qb * qb - 4 * qa * qc;
        if (discriminant <= 0)
        {
            return null;
        }
        var root = Math.Sqrt(discriminant);
        var t0 = Math.Max(0, (-qb - root) / (2 * qa));
        var t1 = Math.Min(1, (-qb + root) / (2 * qa));
        return t0 < t1 ? (t0, t1) : null;
    }

    // Adds the part of the route from one distance along it to another, if it's long enough: the point
    // where it starts, every saved point in between, and the point where it ends
    private static void AddPiece(List<List<double[]>> pieces, Geo.Flat flat, (double X, double Y)[] points, double[] along, double start, double end)
    {
        if (end - start < ShortestPieceM)
        {
            return;
        }
        var piece = new List<double[]> { ToPoint(flat, At(points, along, start)) };
        for (var i = 0; i < points.Length; i++)
        {
            if (along[i] > start && along[i] < end)
            {
                piece.Add(ToPoint(flat, points[i]));
            }
        }
        piece.Add(ToPoint(flat, At(points, along, end)));
        pieces.Add(piece);
    }

    // The place a distance along the route
    private static (double X, double Y) At((double X, double Y)[] points, double[] along, double distance)
    {
        var i = Array.FindLastIndex(along, a => a <= distance);
        if (i < 0)
        {
            return points[0];
        }
        if (i >= points.Length - 1)
        {
            return points[^1];
        }
        var step = along[i + 1] - along[i];
        var t = step > 0 ? (distance - along[i]) / step : 0;
        return (points[i].X + t * (points[i + 1].X - points[i].X), points[i].Y + t * (points[i + 1].Y - points[i].Y));
    }

    // Back to [latitude, longitude], to six decimal places like the saved points (about 10 cm)
    private static double[] ToPoint(Geo.Flat flat, (double X, double Y) point)
    {
        var (lat, lon) = flat.ToDegrees(point.X, point.Y);
        return [Math.Round(lat, 6), Math.Round(lon, 6)];
    }

    private static double Length((double X, double Y) a, (double X, double Y) b) =>
        Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
}
