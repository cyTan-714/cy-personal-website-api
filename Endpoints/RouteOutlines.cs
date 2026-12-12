using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// The small line a run or hike shows on other people's pages (the tracker page, members' pages, the
// Community feed): its route as others see it (see Data/RoutePrivacy.cs), thinned to about 120 points,
// enough to draw a card's outline or a small map without sending the whole route for every session.
// Only for a viewer who sees the session in full (SessionAccess.InFull); a summary shows no route.
public static class RouteOutlines
{
    private const int MaxPoints = 120;

    // Your own lists draw the outline as a small picture, so fewer points do
    private const int MaxThumbnailPoints = 60;

    // Each session's outline, by session id, for the sessions given that have one this viewer may see.
    // A few queries for the whole page, however many sessions are on it: the routes, then their authors'
    // zones and settings.
    public static async Task<Dictionary<int, List<List<double[]>>>> LoadAsync(
        AppDbContext db, IEnumerable<TrainingSession> sessions, Viewer viewer)
    {
        var shown = sessions
            .Where(s => TrackerRules.HasDistance(s.Type) && SessionAccess.InFull(s.Visibility, viewer))
            .ToList();
        var outlines = new Dictionary<int, List<List<double[]>>>();
        if (shown.Count == 0)
        {
            return outlines;
        }

        var ids = shown.Select(s => s.Id).ToList();
        var routes = await db.SessionRoutes
            .AsNoTracking()
            .Where(r => ids.Contains(r.SessionId))
            .ToDictionaryAsync(r => r.SessionId);
        var rules = await RoutePrivacy.LoadAsync(db, shown.Where(s => routes.ContainsKey(s.Id)).Select(s => s.UserId));

        foreach (var session in shown)
        {
            if (routes.TryGetValue(session.Id, out var route))
            {
                var pieces = RoutePrivacy.ForOthers(route, rules.GetValueOrDefault(session.UserId, RoutePrivacy.Rules.Default));
                if (pieces.Count > 0)
                {
                    outlines[session.Id] = Thin(pieces, MaxPoints);
                }
            }
        }
        return outlines;
    }

    // Your own runs' and hikes' outlines, by session id, for your own lists (History and Home's recent
    // sessions): the whole route, nothing cut, because only you see these lists. One query for the page.
    public static async Task<Dictionary<int, List<List<double[]>>>> LoadOwnAsync(AppDbContext db, IEnumerable<TrainingSession> sessions)
    {
        var ids = sessions.Where(s => TrackerRules.HasDistance(s.Type)).Select(s => s.Id).ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<int, List<List<double[]>>>();
        }

        // Only the two columns the outline needs, like ->select('session_id', 'lat_e6', 'lon_e6')
        var routes = await db.SessionRoutes
            .AsNoTracking()
            .Where(r => ids.Contains(r.SessionId))
            .Select(r => new { r.SessionId, r.LatE6, r.LonE6 })
            .ToListAsync();
        return routes
            .Where(r => r.LatE6.Length >= 2)
            .ToDictionary(
                r => r.SessionId,
                r => Thin([r.LatE6.Select((lat, i) => new[] { lat / 1e6, r.LonE6[i] / 1e6 }).ToList()], MaxThumbnailPoints));
    }

    // Keeps the shape with fewer points: thinning within 5 m, then 10, 20 and so on, until the pieces
    // have maxPoints or fewer between them. Five decimal places is about a metre, plenty for an outline.
    private static List<List<double[]>> Thin(List<List<double[]>> pieces, int maxPoints)
    {
        var flat = new Geo.Flat(pieces[0][0][0], pieces[0][0][1]);
        var metres = pieces
            .Select(piece => piece.Select(p => flat.ToMetres(p[0], p[1])).ToList())
            .ToList();

        for (var toleranceM = 5.0; ; toleranceM *= 2)
        {
            var keeps = metres
                .Select(piece => Geo.KeepForShape(piece.Select(m => m.X).ToList(), piece.Select(m => m.Y).ToList(), toleranceM))
                .ToList();
            // Each piece keeps at least its two ends, so the loop always ends
            if (keeps.Sum(keep => keep.Count(k => k)) <= maxPoints || toleranceM > 100_000)
            {
                return pieces
                    .Select((piece, i) => piece
                        .Where((_, j) => keeps[i][j])
                        .Select(p => new[] { Math.Round(p[0], 5), Math.Round(p[1], 5) })
                        .ToList())
                    .ToList();
            }
        }
    }
}
