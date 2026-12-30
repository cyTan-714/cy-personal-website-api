using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// GET /api/feed: the Community feed, for approved members only. Everyone's shared sessions, newest
// first, a page at a time: the ones members may see by the one rule in SessionAccess.cs (Community,
// Public summary and Public, all in full), yours included. Only me sessions never show, and their
// authors' own notes and comments are never sent (PublicSession has no field for them). There's no following: with sign-up by
// approval, the community is small enough that everyone's sessions is the right feed.
public record FeedResponse(List<FeedItem> Sessions, bool HasMore);

// A session in the feed, as the tracker page shows it, with who it's by. IsYours marks your own, which
// the site shows as "You", and only your own carry KudosFrom: who gave them kudos, oldest first.
public record FeedItem(PublicSession Session, SessionAuthor Author, bool IsYours, List<KudosGiver> KudosFrom);

public static class FeedEndpoints
{
    // Sessions per page, unless ?limit= asks for another number, up to MaxPageSize. Home shows the
    // latest 3 with ?limit=3.
    private const int PageSize = 10;
    private const int MaxPageSize = 30;

    public static IEndpointRouteBuilder MapFeedEndpoints(this IEndpointRouteBuilder app)
    {
        // ?before= and &beforeId= ask for the sessions before the last one shown, as on the tracker page.
        // RequireAuthorization(): the default policy, so signed in and approved, like the tracker itself.
        app.MapGet("/api/feed", async (
            ClaimsPrincipal user, AppDbContext db, UserManager<AppUser> users, IConfiguration config,
            DateTimeOffset? before, int? beforeId, int? limit) =>
        {
            var userId = user.GetUserId();
            const Viewer viewer = Viewer.Member;
            var take = Math.Clamp(limit ?? PageSize, 1, MaxPageSize);

            var found = await SessionEndpoints.LoadFull(db)
                .VisibleTo(viewer)
                .NewestBefore(before?.UtcDateTime, beforeId)
                // One more than a page, to find out whether there are older ones
                .Take(take + 1)
                .ToListAsync();
            var page = found.Take(take).ToList();

            // Who the sessions are by, and the records each set. Each author's records come from only the
            // sessions members can see, the same as on their page, so a PR badge never hints at an Only me
            // session. One history per author on the page: fine for a small community, and the first
            // thing to cache if the feed gets slow.
            var authorIds = page.Select(s => s.UserId).Distinct().ToList();
            var authors = await SessionAuthors.LoadAsync(db, authorIds, await SiteOwner.FindIdAsync(users, config));
            var records = new Dictionary<string, ILookup<int, PersonalRecord>>();
            foreach (var authorId in authorIds)
            {
                records[authorId] = await PublicTrackerEndpoints.RecordsForAsync(db, authorId, viewer);
            }

            // How many kudos each has and whether you gave one; for your own, who gave them
            var kudos = await KudosEndpoints.SummariesAsync(db, page.Select(s => s.Id), userId);
            var givers = await KudosEndpoints.GiversAsync(db, page.Where(s => s.UserId == userId).Select(s => s.Id));
            // Runs' and hikes' outlines, each cut by its author's privacy zones
            var outlines = await RouteOutlines.LoadAsync(db, page, viewer);
            var notes = await NoteEndpoints.CountsAsync(db, page, viewer);

            return Results.Ok(new FeedResponse(
                page.Select(s => new FeedItem(
                        PublicTrackerEndpoints.ToPublicSession(
                            s, viewer, records[s.UserId][s.Id], kudos.GetValueOrDefault(s.Id, KudosSummary.None),
                            outlines.GetValueOrDefault(s.Id), notes.TryGetValue(s.Id, out var count) ? count : null),
                        authors.GetValueOrDefault(s.UserId, SessionAuthors.Unknown),
                        IsYours: s.UserId == userId,
                        KudosFrom: givers.GetValueOrDefault(s.Id) ?? []))
                    .ToList(),
                HasMore: found.Count > take));
        }).RequireAuthorization();

        return app;
    }
}
