using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using CyPersonalWebsite.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CyPersonalWebsite.Api.Endpoints;

// How many kudos a session has, and whether you gave one of them. Every session other people see
// carries it (PublicSession.KudosCount and GaveKudos), and PUT and DELETE answer with it.
public record KudosSummary(int Count, bool Gave)
{
    public static readonly KudosSummary None = new(0, false);
}

// Someone who gave kudos to your session: their display name (null shows "A member") and their handle,
// for a link to their page, and their picture's key (null for initials). Never an email.
public record KudosGiver(string? Name, string? Handle, string? Avatar);

// PUT and DELETE /api/sessions/{id}/kudos: give kudos to someone else's session, or take it back.
// Approved members only, and only on a session members may see (SessionAccess.cs): Community, Public
// summary or Public. Anything else is 404, the same as a session that doesn't exist, so this never
// tells anyone a private session is there. Not on your own: 400.
public static class KudosEndpoints
{
    public static IEndpointRouteBuilder MapKudosEndpoints(this IEndpointRouteBuilder app)
    {
        var kudos = app.MapGroup("/api/sessions/{id:int}/kudos").RequireAuthorization();

        // Give kudos. Giving it again changes nothing (like firstOrCreate in Laravel). A new kudos tells the
        // session's author on their phones, if they have notifications on (Services/PushQueue.cs).
        kudos.MapPut("/", async (int id, ClaimsPrincipal user, AppDbContext db, PushQueue push, IMemoryCache cache) =>
        {
            var userId = user.GetUserId();
            var ownerId = await SessionOwnerAsync(db, id);
            if (ownerId is null)
            {
                return Results.NotFound();
            }
            if (ownerId == userId)
            {
                return Results.Problem("You can't give kudos to your own session.", statusCode: StatusCodes.Status400BadRequest);
            }

            var already = await db.SessionKudos.AnyAsync(k => k.SessionId == id && k.UserId == userId);
            if (!already)
            {
                db.SessionKudos.Add(new SessionKudos { SessionId = id, UserId = userId, CreatedAt = DateTime.UtcNow });
                try
                {
                    await db.SaveChangesAsync();
                    // Once an hour per member and session at most, so taking kudos back and giving it
                    // again can't buzz someone's phone over and over
                    if (cache.TryGetValue(("kudos-push", id, userId), out _) is false)
                    {
                        cache.Set(("kudos-push", id, userId), true, TimeSpan.FromHours(1));
                        push.Add(new PushJob.Kudos(id, userId));
                    }
                }
                catch (DbUpdateException)
                {
                    // Two taps at once: the other one saved it, which is what this one wanted
                }
            }

            return Results.Ok(await SummaryAsync(db, id, userId));
        });

        // Take your kudos back. Taking back one you didn't give changes nothing.
        kudos.MapDelete("/", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            if (await SessionOwnerAsync(db, id) is null)
            {
                return Results.NotFound();
            }

            await db.SessionKudos.Where(k => k.SessionId == id && k.UserId == userId).ExecuteDeleteAsync();
            return Results.Ok(await SummaryAsync(db, id, userId));
        });

        return app;
    }

    // Whose session this is, when members may see it; null when it doesn't exist or is Only me
    private static Task<string?> SessionOwnerAsync(AppDbContext db, int id) =>
        db.TrainingSessions
            .Where(s => s.Id == id)
            .VisibleTo(Viewer.Member)
            .Select(s => s.UserId)
            .FirstOrDefaultAsync();

    private static async Task<KudosSummary> SummaryAsync(AppDbContext db, int sessionId, string userId) =>
        (await SummariesAsync(db, [sessionId], userId)).GetValueOrDefault(sessionId, KudosSummary.None);

    // Who may give kudos on a page: a member, as themself. A visitor, or a member looking with
    // ?asVisitor=true, sees the counts but gives none, so Gave is always false for them.
    internal static string? GiverId(ClaimsPrincipal user, Viewer viewer) =>
        viewer == Viewer.Member ? user.FindUserId() : null;

    // The kudos on these sessions, by session id, with whether this member gave one. One query for a
    // whole page, like withCount('kudos') in Laravel. Sessions with none are left out.
    internal static async Task<Dictionary<int, KudosSummary>> SummariesAsync(
        AppDbContext db, IEnumerable<int> sessionIds, string? giverId)
    {
        var ids = sessionIds.Distinct().ToList();
        var rows = await db.SessionKudos
            .Where(k => ids.Contains(k.SessionId))
            .GroupBy(k => k.SessionId)
            .Select(g => new { SessionId = g.Key, Count = g.Count(), Mine = g.Count(k => k.UserId == giverId) })
            .ToListAsync();
        return rows.ToDictionary(row => row.SessionId, row => new KudosSummary(row.Count, row.Mine > 0));
    }

    // Who gave kudos to these sessions, by session id, oldest first. Only for the session's own author:
    // your session page and your cards in the feed. Reads only names, handles and pictures.
    internal static async Task<Dictionary<int, List<KudosGiver>>> GiversAsync(AppDbContext db, IEnumerable<int> sessionIds)
    {
        var ids = sessionIds.Distinct().ToList();
        var rows = await (
                from k in db.SessionKudos
                join u in db.Users on k.UserId equals u.Id
                where ids.Contains(k.SessionId)
                orderby k.CreatedAt
                select new { k.SessionId, u.DisplayName, u.Handle, u.Avatar })
            .ToListAsync();
        return rows
            .GroupBy(row => row.SessionId)
            .ToDictionary(g => g.Key, g => g.Select(row => new KudosGiver(row.DisplayName, row.Handle, row.Avatar)).ToList());
    }
}
