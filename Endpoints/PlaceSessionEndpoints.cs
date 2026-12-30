using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// GET /api/places/{slug}/sessions: the sessions at a place that the caller may see, from everyone,
// newest first, a page at a time. The one rule in SessionAccess.cs decides: visitors get the summary
// and public ones, members (signed in) the community ones too, all of them in full. Count is how many
// there are in all, and Viewer says which view it is.
public record PlaceSessionsResponse(Viewer Viewer, int Count, List<PlaceSession> Sessions, bool HasMore);

// A session at a place, the same as on the tracker page, with who it's by. IsYours marks the caller's own
// sessions, so the site can show "You" and leave out the Kudos button (you can't give your own kudos).
// It's always false for visitors and in the visitors' view, and it only ever tells you about your own.
public record PlaceSession(PublicSession Session, SessionAuthor Author, bool IsYours);

// Who logged a session: their display name, never their email (null if they haven't set one),
// whether they're the site's owner, whose log is the tracker page, and their handle, for a link to
// their page (null when they have none, and then no link), and their picture's key (null for initials)
public record SessionAuthor(string? Name, bool IsOwner, string? Handle, string? Avatar);

public static class PlaceSessionEndpoints
{
    // Sessions per page, unless ?limit= asks for another number, up to MaxPageSize
    private const int PageSize = 10;
    private const int MaxPageSize = 30;

    public static IEndpointRouteBuilder MapPlaceSessionEndpoints(this IEndpointRouteBuilder app)
    {
        // Anyone can call it, like the place itself. ?before= and &beforeId= ask for the sessions
        // before the last one shown, and ?asVisitor=true shows a signed-in member what visitors see.
        app.MapGet("/api/places/{slug}/sessions", async (
            string slug, ClaimsPrincipal user, AppDbContext db, UserManager<AppUser> users, IConfiguration config,
            DateTimeOffset? before, int? beforeId, int? limit, bool? asVisitor) =>
        {
            var placeId = await db.Places.Where(p => p.Slug == slug).Select(p => (int?)p.Id).FirstOrDefaultAsync();
            if (placeId is null)
            {
                return Results.NotFound();
            }

            var viewer = SessionAccess.ViewerOf(user, asVisitor == true);
            var take = Math.Clamp(limit ?? PageSize, 1, MaxPageSize);
            var count = await db.TrainingSessions.Where(s => s.PlaceId == placeId).VisibleTo(viewer).CountAsync();
            var found = await SessionEndpoints.LoadFull(db)
                .Where(s => s.PlaceId == placeId)
                .VisibleTo(viewer)
                .NewestBefore(before?.UtcDateTime, beforeId)
                // One more than a page, to find out whether there are older ones
                .Take(take + 1)
                .ToListAsync();
            var page = found.Take(take).ToList();

            // Who the sessions on this page are by (SessionAuthors.cs), and their records
            var authorIds = page.Select(s => s.UserId).Distinct().ToList();
            var authors = await SessionAuthors.LoadAsync(db, authorIds, await SiteOwner.FindIdAsync(users, config));
            var records = new Dictionary<string, ILookup<int, PersonalRecord>>();
            foreach (var authorId in authorIds)
            {
                records[authorId] = await ClimbRecordsAsync(db, authorId, viewer);
            }

            // The signed-in member looking (null for visitors and the visitors' view): whether they gave
            // each session kudos, and which sessions are theirs
            var memberId = KudosEndpoints.GiverId(user, viewer);
            var kudos = await KudosEndpoints.SummariesAsync(db, page.Select(s => s.Id), memberId);
            var notes = await NoteEndpoints.CountsAsync(db, page, viewer);

            return Results.Ok(new PlaceSessionsResponse(
                viewer,
                count,
                page.Select(s => new PlaceSession(
                        PublicTrackerEndpoints.ToPublicSession(
                            s, viewer, records[s.UserId][s.Id], kudos.GetValueOrDefault(s.Id, KudosSummary.None),
                            notesCount: notes.TryGetValue(s.Id, out var notesOnIt) ? notesOnIt : null),
                        authors.GetValueOrDefault(s.UserId, SessionAuthors.Unknown),
                        IsYours: memberId != null && s.UserId == memberId))
                    .ToList(),
                HasMore: found.Count > take));
        });

        return app;
    }

    // One person's bouldering records ("First 7 dots"), by session id. They're worked out from that
    // person's bouldering sessions at every place, but only the ones this viewer can see, the same rule
    // as the tracker page, so a record never hints at a session the viewer can't see.
    private static async Task<ILookup<int, PersonalRecord>> ClimbRecordsAsync(AppDbContext db, string userId, Viewer viewer)
    {
        var history = await DashboardEndpoints.LoadRowsAsync(
            db, db.TrainingSessions.Where(s => s.UserId == userId && s.Type == SessionType.Bouldering).VisibleTo(viewer));
        return DashboardEndpoints.Records(history.Sessions, history.Sets, history.Sends).ToLookup(record => record.SessionId);
    }
}
