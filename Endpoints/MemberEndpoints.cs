using CyPersonalWebsite.Api.Data;
using CyPersonalWebsite.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// One account, as the owner sees it on the Members page
public record MemberResponse(
    string Id,
    string Email,
    string? DisplayName,
    string? HowYouKnowMe,
    DateTime CreatedAt,
    DateTime? ApprovedAt,
    bool IsOwner,
    string? Avatar);

// The accounts waiting for approval, oldest first, and the approved ones, most recently approved first
public record MembersResponse(List<MemberResponse> Waiting, List<MemberResponse> Approved);

// The owner's Members page: who signed up, and letting them in or not. Only accounts that confirmed
// their email are listed; the others are deleted after a week (Services/UnconfirmedAccountCleanup.cs).
public static class MemberEndpoints
{
    public static IEndpointRouteBuilder MapMemberEndpoints(this IEndpointRouteBuilder app)
    {
        // Owner only, like the visitor stats: 401 signed out, 403 for any other account
        var members = app.MapGroup("/api/members").RequireAuthorization(SiteOwner.Policy);

        members.MapGet("", async (AppDbContext db, UserManager<AppUser> users, IConfiguration config) =>
        {
            var ownerId = await SiteOwner.FindIdAsync(users, config);
            var confirmed = db.Users.Where(u => u.EmailConfirmed);

            var waiting = await confirmed
                .Where(u => u.ApprovedAt == null)
                .OrderBy(u => u.CreatedAt)
                .Select(u => new MemberResponse(u.Id, u.Email ?? "", u.DisplayName, u.HowYouKnowMe, u.CreatedAt, u.ApprovedAt, u.Id == ownerId, u.Avatar))
                .ToListAsync();

            var approved = await confirmed
                .Where(u => u.ApprovedAt != null)
                .OrderByDescending(u => u.ApprovedAt)
                .Select(u => new MemberResponse(u.Id, u.Email ?? "", u.DisplayName, u.HowYouKnowMe, u.CreatedAt, u.ApprovedAt, u.Id == ownerId, u.Avatar))
                .ToListAsync();

            return Results.Ok(new MembersResponse(waiting, approved));
        });

        // How many are waiting, for the badge on the Members link. Cheaper than the whole list.
        members.MapGet("/waiting-count", async (AppDbContext db) => Results.Ok(new
        {
            count = await db.Users.CountAsync(u => u.EmailConfirmed && u.ApprovedAt == null),
        }));

        // Let someone in, and email them that they're in. Approving twice changes nothing.
        members.MapPost("/{id}/approve", async (string id, UserManager<AppUser> users, IMailer mailer, IConfiguration config) =>
        {
            var user = await users.FindByIdAsync(id);
            if (user is null || !user.EmailConfirmed)
            {
                return Results.NotFound();
            }
            if (user.ApprovedAt is not null)
            {
                return Results.NoContent();
            }

            user.ApprovedAt = DateTime.UtcNow;
            var result = await users.UpdateAsync(user);
            if (!result.Succeeded)
            {
                return Results.Problem("Couldn't approve this account. Try again.");
            }

            await mailer.SendAsync(Emails.Approved(user, SiteLinks.To(config, "/dashboard")));
            return Results.NoContent();
        });

        // Turn someone away: the account is deleted, so the email can sign up again, and no email is
        // sent. Only for accounts still waiting, so an approved member's history can't go by mistake.
        members.MapPost("/{id}/reject", async (string id, UserManager<AppUser> users) =>
        {
            var user = await users.FindByIdAsync(id);
            if (user is null || !user.EmailConfirmed)
            {
                return Results.NotFound();
            }
            if (user.ApprovedAt is not null)
            {
                return Results.Problem("This account is already approved.", statusCode: StatusCodes.Status409Conflict);
            }

            var result = await users.DeleteAsync(user);
            return result.Succeeded ? Results.NoContent() : Results.Problem("Couldn't delete this account. Try again.");
        });

        // Remove a member's uploaded photo, if it's not right for the site. They go back to their initials
        // and can choose again. 204, or 404 when they have no photo.
        members.MapDelete("/{id}/photo", async (string id, UserManager<AppUser> users, AppDbContext db) =>
        {
            var user = await users.FindByIdAsync(id);
            if (user is null)
            {
                return Results.NotFound();
            }
            return await AvatarPhotoEndpoints.RemoveAsync(db, users, user) ? Results.NoContent() : Results.NotFound();
        });

        return app;
    }
}
