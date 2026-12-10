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
                    outlines[session.Id] = Thin(pieces);
                }
            }
        }
        return outlines;
    }

    // Keeps the shape with fewer points: thinning within 5 m, then 10, 20 and so on, until the pieces
    // have MaxPoints or fewer between them. Five decimal places is about a metre, plenty for an outline.
    private static List<List<double[]>> Thin(List<List<double[]>> pieces)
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
            if (keeps.Sum(keep => keep.Count(k => k)) <= MaxPoints || toleranceM > 100_000)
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
