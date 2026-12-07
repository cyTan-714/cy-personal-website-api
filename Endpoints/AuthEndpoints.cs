using System.Security.Claims;
using System.Text;
using CyPersonalWebsite.Api.Data;
using CyPersonalWebsite.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace CyPersonalWebsite.Api.Endpoints;

// What the site sends to sign up and to sign in. A record is a small class
// for carrying data, filled in from the JSON body of the request.
public record RegisterRequest(string Email, string Password, string? DisplayName, string? HowYouKnowMe);
public record LoginRequest(string? Email, string? Password);

// What the site sends from the link in the confirmation email, and to ask for a new link
public record ConfirmEmailRequest(string? UserId, string? Token);
public record ResendConfirmationRequest(string? Email);

// What the API sends back about a user. Never the password hash. IsOwner says the account has the
// Owner role (see Data/SiteOwner.cs): only then does the site show the visitor stats. Approved is
// false while the account waits for the owner (see Data/MemberApproval.cs).
public record UserResponse(string Email, string? DisplayName, bool IsOwner, bool Approved);

public static class AuthEndpoints
{
    // How long before someone can ask for another confirmation email
    private static readonly TimeSpan ResendWait = TimeSpan.FromMinutes(2);

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        // Everything below starts with /api/auth, like Route::prefix('api/auth')->group(...)
        var auth = app.MapGroup("/api/auth");

        // Is sign-up open? The site's sign-up page asks this before showing the form.
        // It only reads a setting, so it's a GET that anyone may call.
        auth.MapGet("/registration", (IConfiguration config) => new
        {
            open = config.GetValue<bool>("Auth:AllowRegistration")
        });

        // Sign up. Closed unless the Auth:AllowRegistration setting is true. The new account can't sign
        // in until it confirms its email, and can't see anything until the owner approves it.
        auth.MapPost("/register", async (RegisterRequest request, UserManager<AppUser> users, IMailer mailer, IConfiguration config) =>
        {
            if (!config.GetValue<bool>("Auth:AllowRegistration"))
            {
                return Results.Problem("Sign-up is closed.", statusCode: StatusCodes.Status403Forbidden);
            }

            // Like a Laravel form request's rules: required|max:500
            var howYouKnowMe = request.HowYouKnowMe?.Trim();
            if (string.IsNullOrEmpty(howYouKnowMe))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["HowYouKnowMe"] = ["Say how you know me, so I can let you in."],
                });
            }
            if (howYouKnowMe.Length > MemberApproval.HowYouKnowMeMaxLength)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["HowYouKnowMe"] = [$"Keep it under {MemberApproval.HowYouKnowMeMaxLength} characters."],
                });
            }

            var user = new AppUser
            {
                UserName = request.Email,
                Email = request.Email,
                DisplayName = request.DisplayName,
                HowYouKnowMe = howYouKnowMe,
                CreatedAt = DateTime.UtcNow,
            };

            // Checks the email and password rules, hashes the password, then saves the user
            var result = await users.CreateAsync(user, request.Password);
            if (!result.Succeeded)
            {
                return Results.ValidationProblem(ToErrors(result));
            }

            await SendConfirmationAsync(user, users, mailer, config);

            // A new account isn't the owner yet: the role is given when the API starts
            return Results.Ok(new UserResponse(user.Email ?? "", user.DisplayName, IsOwner: false, Approved: false));
        }).RequireRateLimiting("auth");

        // Confirm an email address, from the link in the email. The site's /confirm-email page sends
        // the link's user and token here. Once confirmed, the owner hears about the new sign-up.
        auth.MapPost("/confirm-email", async (ConfirmEmailRequest request, UserManager<AppUser> users, IMailer mailer, IConfiguration config) =>
        {
            var user = string.IsNullOrEmpty(request.UserId) ? null : await users.FindByIdAsync(request.UserId);
            if (user is null || string.IsNullOrEmpty(request.Token))
            {
                return InvalidLink();
            }

            // Opening the link a second time is fine, and doesn't tell the owner twice
            if (user.EmailConfirmed)
            {
                return Results.NoContent();
            }

            // Identity's tokens have characters like + and / that links mangle, so the email carries
            // them in a link-safe form (see SendConfirmationAsync); this turns them back
            string token;
            try
            {
                token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.Token));
            }
            catch (FormatException)
            {
                return InvalidLink();
            }

            var result = await users.ConfirmEmailAsync(user, token);
            if (!result.Succeeded)
            {
                return InvalidLink();
            }

            var ownerEmail = config["Site:OwnerEmail"];
            if (!string.IsNullOrWhiteSpace(ownerEmail) && user.ApprovedAt is null)
            {
                await mailer.SendAsync(Emails.NewSignUp(ownerEmail.Trim(), user, SiteLinks.To(config, "/dashboard/members")));
            }

            return Results.NoContent();
        }).RequireRateLimiting("auth");

        // A new confirmation link, for someone who lost the first one or let it expire. The answer is
        // always 204, whether the email has an account or not, so nobody can use this to find out who
        // has signed up. At most one email every 2 minutes per account.
        auth.MapPost("/confirm-email/resend", async (ResendConfirmationRequest request, UserManager<AppUser> users, IMailer mailer, IConfiguration config) =>
        {
            var user = string.IsNullOrWhiteSpace(request.Email) ? null : await users.FindByEmailAsync(request.Email.Trim());
            var waitedLongEnough = user?.ConfirmationSentAt is null || user.ConfirmationSentAt < DateTime.UtcNow - ResendWait;
            if (user is not null && !user.EmailConfirmed && waitedLongEnough)
            {
                await SendConfirmationAsync(user, users, mailer, config);
            }
            return Results.NoContent();
        }).RequireRateLimiting("auth");

        // Sign in. If it works, the answer carries the login cookie for the browser to keep.
        auth.MapPost("/login", async (LoginRequest request, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
            {
                return WrongEmailOrPassword();
            }

            var user = await users.FindByEmailAsync(request.Email.Trim());
            if (user is null)
            {
                return WrongEmailOrPassword();
            }

            // Checks the password first, and only then whether the email is confirmed. Identity's own
            // RequireConfirmedEmail checks it before the password, which would tell anyone typing a
            // stranger's email that it has an unconfirmed account. lockoutOnFailure: count wrong
            // passwords towards the lockout (see Program.cs).
            var result = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);

            if (result.IsLockedOut)
            {
                return Results.Problem(
                    "Too many wrong passwords. Try again in a few minutes.",
                    statusCode: StatusCodes.Status429TooManyRequests);
            }

            if (!result.Succeeded)
            {
                return WrongEmailOrPassword();
            }

            // The right password, but the email isn't confirmed yet. "code" lets the site offer to send
            // the link again.
            if (!user.EmailConfirmed)
            {
                return Results.Problem(
                    "Confirm your email address first: open the link in the email we sent you.",
                    statusCode: StatusCodes.Status403Forbidden,
                    extensions: new Dictionary<string, object?> { ["code"] = "emailNotConfirmed" });
            }

            // isPersistent: stay signed in after the browser closes
            await signIn.SignInAsync(user, isPersistent: true);
            return Results.NoContent();
        }).RequireRateLimiting("auth");

        // Sign out: tells the browser to delete the login cookie
        auth.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        });

        // Who is signed in? RequireAuthorization() works like Laravel's ->middleware('auth'):
        // without a valid login cookie the answer is 401 and this code never runs. The SignedIn policy
        // lets in accounts still waiting for approval too, so the site can show them the waiting screen.
        auth.MapGet("/me", async (ClaimsPrincipal principal, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            // The owner approved this account since its login cookie was made: make a fresh cookie
            // without the pending claim, so the tracker opens now rather than within 30 minutes
            var approved = user.ApprovedAt is not null;
            if (approved && MemberApproval.IsPending(principal))
            {
                await signIn.RefreshSignInAsync(user);
            }

            // IsOwner comes from the login cookie, where the Owner policy looks too, so the site never
            // shows the stats link to someone the API would turn away
            var isOwner = principal.IsInRole(SiteOwner.Role);
            return Results.Ok(new UserResponse(user.Email ?? "", user.DisplayName, isOwner, approved || isOwner));
        }).RequireAuthorization(MemberApproval.SignedInPolicy);

        return app;
    }

    // Emails a link to the site's /confirm-email page, carrying the account's id and a token that
    // proves the email reached its owner. Tokens work for a day (Identity's default).
    private static async Task SendConfirmationAsync(AppUser user, UserManager<AppUser> users, IMailer mailer, IConfiguration config)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var linkSafeToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var link = SiteLinks.To(config, $"/confirm-email?user={Uri.EscapeDataString(user.Id)}&token={linkSafeToken}");

        await mailer.SendAsync(Emails.ConfirmEmail(user, link));

        user.ConfirmationSentAt = DateTime.UtcNow;
        await users.UpdateAsync(user);
    }

    // The same message for a wrong email or a wrong password,
    // so nobody can use this to find out which emails have accounts
    private static IResult WrongEmailOrPassword() =>
        Results.Problem("Wrong email or password.", statusCode: StatusCodes.Status401Unauthorized);

    private static IResult InvalidLink() =>
        Results.Problem(
            "This link has expired or isn't valid. Sign in to get a new one.",
            statusCode: StatusCodes.Status400BadRequest);

    // Turns Identity's errors into { "PasswordTooShort": ["Passwords must be at least 10 characters."] }
    private static Dictionary<string, string[]> ToErrors(IdentityResult result) =>
        result.Errors
            .GroupBy(error => error.Code)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray());
}
