using CyPersonalWebsite.Api.Data;
using CyPersonalWebsite.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;

namespace CyPersonalWebsite.Api.Endpoints;

public record ForgotPasswordRequest(string? Email);
public record ResetPasswordRequest(string? UserId, string? Token, string? Password);

// Resetting a forgotten password, like Laravel's Password::sendResetLink() and Password::reset():
// ask for a link by email, then choose a new password from the link.
public static class PasswordResetEndpoints
{
    // At most one reset email every 2 minutes per account, so nobody can flood someone's inbox
    private static readonly TimeSpan ResendWait = TimeSpan.FromMinutes(2);

    public static IEndpointRouteBuilder MapPasswordResetEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth");

        // Emails a reset link. The answer is always 204, whether the email has an account or not, so
        // nobody can use this to find out who has signed up. Only confirmed accounts get one: an
        // unconfirmed account can still ask for a new confirmation link instead.
        auth.MapPost("/forgot-password", async (ForgotPasswordRequest request, UserManager<AppUser> users, IMailer mailer, IMemoryCache recent, IConfiguration config) =>
        {
            var user = string.IsNullOrWhiteSpace(request.Email) ? null : await users.FindByEmailAsync(request.Email.Trim());

            // The last send is remembered in memory, like Laravel's RateLimiter::hit() with a cache store.
            // A restart forgets it, which is fine: it only spaces out emails.
            var cacheKey = $"password-reset:{user?.Id}";
            if (user is not null && user.EmailConfirmed && !recent.TryGetValue(cacheKey, out _))
            {
                recent.Set(cacheKey, true, ResendWait);
                var token = await users.GeneratePasswordResetTokenAsync(user);
                var link = SiteLinks.To(config, $"/reset-password?user={Uri.EscapeDataString(user.Id)}&token={LinkTokens.Encode(token)}");
                await mailer.SendAsync(Emails.PasswordReset(user, link));
            }

            return Results.NoContent();
        }).RequireRateLimiting("auth");

        // Sets the new password from the link's user and token. Changing it ends every other sign-in of
        // the account (Identity renews its security stamp), lifts a lockout from wrong guesses, and
        // emails the person, so a reset they didn't ask for doesn't go unnoticed.
        auth.MapPost("/reset-password", async (ResetPasswordRequest request, UserManager<AppUser> users, IMailer mailer, IConfiguration config) =>
        {
            var user = string.IsNullOrEmpty(request.UserId) ? null : await users.FindByIdAsync(request.UserId);
            var token = LinkTokens.Decode(request.Token);
            if (user is null || token is null)
            {
                return InvalidLink();
            }

            var result = await users.ResetPasswordAsync(user, token, request.Password ?? "");
            if (!result.Succeeded)
            {
                // A wrong or used token is a dead link; anything else is the new password breaking a rule
                return result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.InvalidToken))
                    ? InvalidLink()
                    : Results.ValidationProblem(result.Errors
                        .GroupBy(error => error.Code)
                        .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray()));
            }

            await users.ResetAccessFailedCountAsync(user);
            await users.SetLockoutEndDateAsync(user, null);
            await mailer.SendAsync(Emails.PasswordChanged(user, SiteLinks.To(config, "/forgot-password")));
            return Results.NoContent();
        }).RequireRateLimiting("auth");

        return app;
    }

    private static IResult InvalidLink() =>
        Results.Problem(
            "This link has expired or has already been used. Ask for a new one.",
            statusCode: StatusCodes.Status400BadRequest);
}
