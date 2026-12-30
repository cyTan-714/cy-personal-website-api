using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// GET /api/u/{handle}: a member's page, tancheeyang.com/u/aina on the site. It's the tracker page
// (PublicTrackerEndpoints.LoadPageAsync) for any approved member who chose a handle, with who it is on
// top. The same rule decides what each viewer gets (SessionAccess.cs): visitors the summary and public
// sessions, members the community ones too, all in full. No handle, no page: 404, the same as a handle
// nobody has, so a waiting account's handle isn't given away either.
public record MemberPageResponse(MemberProfile Member, PublicTrackerResponse Page);

// Who the page is by: their display name (null shows "A member"), their handle, whether they're the
// site's owner, whose page on the site is /tracker, and their picture's key (null for initials).
// Nothing else about the account, and never its email.
public record MemberProfile(string? Name, string Handle, bool IsOwner, string? Avatar);

public static class MemberPageEndpoints
{
    public static IEndpointRouteBuilder MapMemberPageEndpoints(this IEndpointRouteBuilder app)
    {
        // No RequireAuthorization(): like the tracker page, these answer everyone
        var pages = app.MapGroup("/api/u/{handle}");

        // The page. ?asVisitor=true shows a signed-in member what visitors see.
        pages.MapGet("/", async (
            string handle, ClaimsPrincipal user, AppDbContext db, UserManager<AppUser> users, IConfiguration config, bool? asVisitor) =>
        {
            var member = await FindAsync(db, handle);
            if (member is null)
            {
                return Results.NotFound();
            }

            var ownerId = await SiteOwner.FindIdAsync(users, config);
            var viewer = SessionAccess.ViewerOf(user, asVisitor == true);
            return Results.Ok(new MemberPageResponse(
                new MemberProfile(member.DisplayName, member.Handle, member.Id == ownerId, member.Avatar),
                await PublicTrackerEndpoints.LoadPageAsync(db, member.Id, viewer, KudosEndpoints.GiverId(user, viewer))));
        });

        // Older sessions for the page, newest first, as on the tracker page: ?before= and &beforeId= from
        // the last one shown, 10 at a time unless ?limit= says otherwise, and the same ?asVisitor=true.
        // ?type=gym or ?sport=yoga only gives that kind, with the same words as your own sessions list.
        pages.MapGet("/sessions", async (
            string handle, ClaimsPrincipal user, AppDbContext db,
            DateTimeOffset? before, int? beforeId, int? limit, bool? asVisitor, string? type, string? sport) =>
        {
            var errors = SessionEndpoints.ReadFilter(type, sport, null, null, out var sessionType, out var onlySport, out _);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var member = await FindAsync(db, handle);
            if (member is null)
            {
                return Results.NotFound();
            }

            var viewer = SessionAccess.ViewerOf(user, asVisitor == true);
            return Results.Ok(await PublicTrackerEndpoints.LoadOlderAsync(
                db, member.Id, viewer, KudosEndpoints.GiverId(user, viewer), before, beforeId, limit, sessionType, onlySport));
        });

        return app;
    }

    // The approved account with this handle, or null. Handles are saved in lower case, so /u/Aina finds
    // aina. Selects only the fields the page needs, so nothing else about the account (its email
    // above all) leaves the database.
    internal static Task<FoundMember?> FindAsync(AppDbContext db, string handle)
    {
        var wanted = handle.Trim().ToLowerInvariant();
        return db.Users
            .Where(u => u.Handle == wanted && u.ApprovedAt != null)
            .Select(u => new FoundMember(u.Id, u.DisplayName, u.Handle!, u.Avatar))
            .FirstOrDefaultAsync();
    }

    // The fields FindAsync reads, and nothing more
    internal record FoundMember(string Id, string? DisplayName, string Handle, string? Avatar);
}
