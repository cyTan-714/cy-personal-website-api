using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// A member's island, the last part of GET /api/dashboard. WeeksTrained counts the weeks with at least one
// session. Found lists the hidden places that have opened, and ToFind says how many are still hidden, without
// naming them. Unseen lists what has opened since the site last showed something: Pip celebrates those, and
// the site then sends them to POST /api/dashboard/island/seen.
public record IslandResponse(
    int WeeksTrained,
    List<IslandPlaceResponse> Places,
    List<IslandPart> Found,
    int ToFind,
    List<IslandPart> Unseen);

// One of the five places: how many of your sessions count for it, how far it has grown, and how many sessions
// the next size takes (null once it's full). Size comes from what has opened, so it can be ahead of Sessions
// after you delete some.
public record IslandPlaceResponse(IslandPlace Place, int Sessions, IslandSize Size, int? NextAt);

// What the site sends once Pip has shown something: { "unlocks": ["gymMedium", "waterfall"] }
public record IslandSeenRequest(List<IslandPart>? Unlocks);

// The island on Home. The rules are in IslandRules.cs; this part reads and writes "island_unlocks".
public static class IslandEndpoints
{
    public static IEndpointRouteBuilder MapIslandEndpoints(this IEndpointRouteBuilder app)
    {
        // Remembers what Pip has shown you, on every device. The site names what it showed, so something that
        // opened a moment later still gets its turn. Sending it again keeps the first time.
        app.MapPost("/api/dashboard/island/seen", async (IslandSeenRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var shown = (request.Unlocks ?? []).Distinct().ToList();
            await db.IslandUnlocks
                .Where(u => u.UserId == userId && u.SeenAt == null && shown.Contains(u.Unlock))
                .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.SeenAt, DateTime.UtcNow));
            return Results.NoContent();
        }).RequireAuthorization();

        return app;
    }

    // Your island, from all of your sessions. Anything they've earned that isn't saved yet is saved here, so
    // there's nothing to remember in the many places that save a session, and a member from before the island
    // gets theirs from their whole history on their next visit.
    internal static async Task<IslandResponse> LoadAsync(AppDbContext db, string userId, List<DashboardEndpoints.SessionRow> sessions)
    {
        var saved = await db.IslandUnlocks.AsNoTracking().Where(u => u.UserId == userId).ToListAsync();
        var added = IslandRules.Earned(sessions).Except(saved.Select(u => u.Unlock)).ToList();
        if (added.Count > 0)
        {
            // A phone and a computer can load Home at the same moment and both add the same ones. ON CONFLICT
            // DO NOTHING lets the second skip them, like insertOrIgnore() in Laravel.
            var words = added.Select(part => part.ToString()).ToArray();
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO island_unlocks (user_id, unlock, unlocked_at)
                SELECT {userId}, word, {DateTime.UtcNow} FROM unnest({words}) AS word
                ON CONFLICT DO NOTHING
                """);
        }

        var open = saved.Select(u => u.Unlock).Concat(added).ToHashSet();
        var perPlace = IslandRules.SessionsPerPlace(sessions);
        var found = IslandRules.HiddenPlaces.Where(open.Contains).ToList();
        return new IslandResponse(
            IslandRules.WeeksTrained(sessions),
            IslandRules.Growths.Select(growth => ToPlace(growth, perPlace.GetValueOrDefault(growth.Place), open)).ToList(),
            found,
            IslandRules.HiddenPlaces.Length - found.Count,
            saved.Where(u => u.SeenAt is null).Select(u => u.Unlock).Concat(added).Order().ToList());
    }

    private static IslandPlaceResponse ToPlace(IslandRules.Growth growth, int sessions, HashSet<IslandPart> open)
    {
        if (open.Contains(growth.Full))
        {
            return new IslandPlaceResponse(growth.Place, sessions, IslandSize.Full, null);
        }
        return open.Contains(growth.Medium)
            ? new IslandPlaceResponse(growth.Place, sessions, IslandSize.Medium, growth.FullAt)
            : new IslandPlaceResponse(growth.Place, sessions, IslandSize.Starter, growth.MediumAt);
    }
}
