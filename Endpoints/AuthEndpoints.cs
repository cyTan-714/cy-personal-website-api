using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using CyPersonalWebsite.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CyPersonalWebsite.Api.Endpoints;

// What the site sends to sign up and to sign in. A record is a small class
// for carrying data, filled in from the JSON body of the request. Language is the site's language
// when signing up ("en" or "zh"), for the emails; a site from before Part 75 leaves it out (English).
public record RegisterRequest(string Email, string Password, string? DisplayName, string? HowYouKnowMe, string? Language = null);
public record LoginRequest(string? Email, string? Password);

// What the site sends from the link in the confirmation email, and to ask for a new link
public record ConfirmEmailRequest(string? UserId, string? Token);
public record ResendConfirmationRequest(string? Email);

// A new display name, or null (or blank) to clear it
public record DisplayNameRequest(string? DisplayName);

// A new handle, or null (or blank) to clear it and have no page
public record HandleRequest(string? Handle);

// A new picture, such as "kettlebell-sky", or null (or blank) for your initials on green
public record AvatarRequest(string? Avatar);

// The site's language for you, "en" or "zh"
public record LanguageRequest(string? Language);

// What the site sends to pick an accent colour (Part 91)
public record AccentColourRequest(string? AccentColour);

// Whether a handle could be yours, for the site to say so as you type: the handle as it would be
// saved (lower case), Available, and Error when it breaks a rule. Your own handle counts as available.
// Code and Args are Error's code and values (Endpoints/ErrorCodes.cs), for the site to show it in
// the member's language.
public record HandleCheckResponse(string? Handle, bool Available, string? Error)
{
    public string? Code => ErrorCodes.Find(Error)?.Code;
    public Dictionary<string, string>? Args => ErrorCodes.Find(Error)?.Args;
}

// What the API sends back about a user. Never the password hash. IsOwner says the account has the
// Owner role (see Data/SiteOwner.cs): only then does the site show the visitor stats. Approved is
// false while the account waits for the owner (see Data/MemberApproval.cs). Handle is your page's
// address, or null when you haven't chosen one. Avatar is your picture's key, or null for initials.
// Photo is the key of the photo you uploaded ("photo-..."), even while you use an icon, so the site can
// offer it again; null when you have none. Language is the site's language you chose ("en" or "zh").
// Only ever sent to you.
public record UserResponse(string Email, string? DisplayName, bool IsOwner, bool Approved, string? Handle, string? Avatar, string? Photo, string Language, string AccentColour = AccentColours.Default);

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
        //
        // An email that already has an account gets the same answer as a new one, so nobody can use
        // sign-up to find out who has an account (see "Member privacy" in CLAUDE.md). Only the person
        // who owns that address hears about it, by email (TellExistingAccountAsync below).
        auth.MapPost("/register", async (RegisterRequest request, UserManager<AppUser> users, IMailer mailer, IMemoryCache recent, IConfiguration config) =>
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

            // Optional, but never an email address, since other people see it (Data/DisplayNames.cs)
            var (displayName, nameError) = DisplayNames.Clean(request.DisplayName);
            if (nameError is not null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["DisplayName"] = [nameError],
                });
            }

            // The language the site was in, for the emails. Anything unknown is English.
            var language = Languages.Clean(request.Language) ?? Languages.English;

            var user = new AppUser
            {
                UserName = request.Email,
                Email = request.Email,
                DisplayName = displayName,
                HowYouKnowMe = howYouKnowMe,
                CreatedAt = DateTime.UtcNow,
                Language = language,
            };

            // Identity checks the password rules first, and only then the email (its format, then
            // whether it's taken), so a weak password gets the same error whether the email is free or
            // not. Then it hashes the password and saves the user.
            var result = await users.CreateAsync(user, request.Password);
            if (result.Succeeded)
            {
                await SendConfirmationAsync(user, users, mailer, config);
            }
            else if (result.Errors.All(IsEmailTaken))
            {
                await TellExistingAccountAsync(request.Email, users, mailer, recent, config);
            }
            else
            {
                return Results.ValidationProblem(ToErrors(result));
            }

            // The same answer for a new email and a taken one: what the person sent, with no account
            // details. A new account isn't the owner yet: the role is given when the API starts.
            return Results.Ok(new UserResponse(request.Email, displayName, IsOwner: false, Approved: false, Handle: null, Avatar: null, Photo: null, Language: language));
        }).RequireRateLimiting("auth");

        // Confirm an email address, from the link in the email. The site's /confirm-email page sends
        // the link's user and token here. Once confirmed, the owner hears about the new sign-up.
        auth.MapPost("/confirm-email", async (ConfirmEmailRequest request, UserManager<AppUser> users, IMailer mailer, IConfiguration config, PushQueue push) =>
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

            // The email carries the token in a link-safe form (see SendConfirmationAsync)
            var token = LinkTokens.Decode(request.Token);
            if (token is null)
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
            // And on the owner's phones, if notifications are on there (Services/PushQueue.cs)
            if (user.ApprovedAt is null)
            {
                push.Add(new PushJob.NewSignUp());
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
        auth.MapGet("/me", async (ClaimsPrincipal principal, UserManager<AppUser> users, SignInManager<AppUser> signIn, AppDbContext db) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            // The owner approved this account since its login cookie was made: make a fresh cookie
            // without the pending claim, so the tracker opens now rather than within 5 minutes
            var approved = user.ApprovedAt is not null;
            if (approved && MemberApproval.IsPending(principal))
            {
                await signIn.RefreshSignInAsync(user);
            }

            // IsOwner comes from the login cookie, where the Owner policy looks too, so the site never
            // shows the stats link to someone the API would turn away
            var isOwner = principal.IsInRole(SiteOwner.Role);
            return Results.Ok(await ToResponseAsync(db, user, isOwner, approved || isOwner));
        }).RequireAuthorization(MemberApproval.SignedInPolicy);

        // Change or clear your display name: the name other people see on your public sessions,
        // reviews and share cards. null or blank clears it, and those pages say "A member" instead.
        // Answers like /me, so the site can update who's signed in. Waiting accounts can do it too.
        auth.MapPut("/display-name", async (DisplayNameRequest request, ClaimsPrincipal principal, UserManager<AppUser> users, AppDbContext db) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            var (displayName, error) = DisplayNames.Clean(request.DisplayName);
            if (error is not null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["DisplayName"] = [error],
                });
            }

            user.DisplayName = displayName;
            var result = await users.UpdateAsync(user);
            if (!result.Succeeded)
            {
                return Results.ValidationProblem(ToErrors(result));
            }

            var isOwner = principal.IsInRole(SiteOwner.Role);
            return Results.Ok(await ToResponseAsync(db, user, isOwner, user.ApprovedAt is not null || isOwner));
        }).RequireAuthorization(MemberApproval.SignedInPolicy);

        // Choose the site's language: your emails come in it, and the site switches to it when you sign
        // in on another device. Answers like /me. Waiting accounts can do it too.
        auth.MapPut("/language", async (LanguageRequest request, ClaimsPrincipal principal, UserManager<AppUser> users, AppDbContext db) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            // Like Laravel's Rule::in(['en', 'zh'])
            var language = Languages.Clean(request.Language);
            if (language is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["Language"] = ["Use en or zh."],
                });
            }

            user.Language = language;
            var result = await users.UpdateAsync(user);
            if (!result.Succeeded)
            {
                return Results.ValidationProblem(ToErrors(result));
            }

            var isOwner = principal.IsInRole(SiteOwner.Role);
            return Results.Ok(await ToResponseAsync(db, user, isOwner, user.ApprovedAt is not null || isOwner));
        }).RequireAuthorization(MemberApproval.SignedInPolicy);

        // Pick the tracker's accent colour: saved on the account, so every device you sign in on uses
        // it. Answers like /me. Only changes what you see, so there's nothing to approve first.
        auth.MapPut("/accent-colour", async (AccentColourRequest request, ClaimsPrincipal principal, UserManager<AppUser> users, AppDbContext db) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            // Like Laravel's Rule::in(['peach', 'green', ...])
            var colour = AccentColours.Clean(request.AccentColour);
            if (colour is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["AccentColour"] = [AccentColourInvalid],
                });
            }

            user.AccentColour = colour;
            var result = await users.UpdateAsync(user);
            if (!result.Succeeded)
            {
                return Results.ValidationProblem(ToErrors(result));
            }

            var isOwner = principal.IsInRole(SiteOwner.Role);
            return Results.Ok(await ToResponseAsync(db, user, isOwner, user.ApprovedAt is not null || isOwner));
        }).RequireAuthorization(MemberApproval.SignedInPolicy);

        // Could this handle be yours? For the site's field, as you type. It says only whether the
        // handle is free, never anything about who has it. Approved members only, like having a page.
        auth.MapGet("/handle/check", async (string? handle, ClaimsPrincipal principal, UserManager<AppUser> users) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            var (clean, error) = Handles.Clean(handle, user.Email);
            if (error is not null || clean is null)
            {
                return Results.Ok(new HandleCheckResponse(clean, Available: false, error));
            }

            var free = clean == user.Handle || await IsFreeAsync(clean, user.Id, users);
            return Results.Ok(new HandleCheckResponse(clean, free, free ? null : HandleTaken));
        }).RequireAuthorization();

        // Choose, change or clear your handle: your page's address, tancheeyang.com/u/<handle>. null or
        // blank clears it, and your page goes away. 409 when someone else has it (or it's one of the
        // site's own words). Answers like /me. Approved members only: a waiting account has no page.
        auth.MapPut("/handle", async (HandleRequest request, ClaimsPrincipal principal, UserManager<AppUser> users, AppDbContext db) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            var (handle, error) = Handles.Clean(request.Handle, user.Email);
            if (error is not null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["Handle"] = [error],
                });
            }

            if (handle is not null && handle != user.Handle && !await IsFreeAsync(handle, user.Id, users))
            {
                return Results.Problem(HandleTaken, statusCode: StatusCodes.Status409Conflict);
            }

            user.Handle = handle;
            try
            {
                var result = await users.UpdateAsync(user);
                if (!result.Succeeded)
                {
                    return Results.ValidationProblem(ToErrors(result));
                }
            }
            catch (DbUpdateException)
            {
                // Someone saved the same handle a moment ago: the unique index caught it
                return Results.Problem(HandleTaken, statusCode: StatusCodes.Status409Conflict);
            }

            var isOwner = principal.IsInRole(SiteOwner.Role);
            return Results.Ok(await ToResponseAsync(db, user, isOwner, user.ApprovedAt is not null || isOwner));
        }).RequireAuthorization();

        // Choose your picture: one of the site's icons on a colour, such as "kettlebell-sky" (the keys
        // are in Data/Avatars.cs), or "photo" for the photo you uploaded (PUT /api/auth/avatar/photo).
        // null or blank goes back to your initials on green. Choosing an icon keeps your photo, so you
        // can switch back; DELETE /api/auth/avatar/photo removes it. Answers like /me.
        // Approved members only, like the handle: other people only see you once you're let in.
        auth.MapPut("/avatar", async (AvatarRequest request, ClaimsPrincipal principal, UserManager<AppUser> users, AppDbContext db) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            string? avatar = null;
            string? error = null;
            if (request.Avatar?.Trim().ToLowerInvariant() == MemberPhotos.UsePhoto)
            {
                var photoId = await db.MemberPhotos.Where(p => p.UserId == user.Id).Select(p => p.Id).FirstOrDefaultAsync();
                if (photoId is null)
                {
                    error = "Upload a photo first.";
                }
                else
                {
                    avatar = MemberPhotos.KeyFor(photoId);
                }
            }
            else
            {
                (avatar, error) = Avatars.Clean(request.Avatar);
            }
            if (error is not null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["Avatar"] = [error],
                });
            }

            user.Avatar = avatar;
            var result = await users.UpdateAsync(user);
            if (!result.Succeeded)
            {
                return Results.ValidationProblem(ToErrors(result));
            }

            var isOwner = principal.IsInRole(SiteOwner.Role);
            return Results.Ok(await ToResponseAsync(db, user, isOwner, user.ApprovedAt is not null || isOwner));
        }).RequireAuthorization();

        return app;
    }

    // What /me and the endpoints that change your account answer with: your own account, so the email
    // is allowed here (one of the two places it may be sent; see "Member privacy" in CLAUDE.md)
    internal static async Task<UserResponse> ToResponseAsync(AppDbContext db, AppUser user, bool isOwner, bool approved)
    {
        var photoId = await db.MemberPhotos.Where(p => p.UserId == user.Id).Select(p => p.Id).FirstOrDefaultAsync();
        var photo = photoId is null ? null : MemberPhotos.KeyFor(photoId);
        return new(user.Email ?? "", user.DisplayName, isOwner, approved, user.Handle, user.Avatar, photo, user.Language, user.AccentColour);
    }

    // Matches accentColourInvalid in ErrorCodes.cs
    private const string AccentColourInvalid = "Pick one of the colours shown.";

    // The same words for a handle someone has and one of the site's own, so neither says more
    private const string HandleTaken = "That handle is taken. Try another.";

    // Whether no other account has this handle and it isn't one of the site's words. The database
    // only answers yes or no, so nothing about the other account leaves it.
    private static async Task<bool> IsFreeAsync(string handle, string userId, UserManager<AppUser> users) =>
        !Handles.IsReserved(handle)
        && !await users.Users.AnyAsync(u => u.Handle == handle && u.Id != userId);

    // Identity's two "taken" errors. The user name is the email too, so a taken email gives both.
    private static bool IsEmailTaken(IdentityError error) =>
        error.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName);

    // Someone signed up with an email that already has an account. Nothing about that account
    // changes, and only the address's owner hears about it: an unconfirmed account gets its
    // confirmation link again, a confirmed one an email with links to sign in and reset the
    // password. At most one email every 2 minutes, like the others, so this can't flood an inbox.
    private static async Task TellExistingAccountAsync(
        string email, UserManager<AppUser> users, IMailer mailer, IMemoryCache recent, IConfiguration config)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            return;
        }

        if (!user.EmailConfirmed)
        {
            var waitedLongEnough = user.ConfirmationSentAt is null || user.ConfirmationSentAt < DateTime.UtcNow - ResendWait;
            if (waitedLongEnough)
            {
                await SendConfirmationAsync(user, users, mailer, config, signedUpAgain: true);
            }
            return;
        }

        // Remembered in memory, like the password reset emails: a restart forgets it, which is fine
        var cacheKey = $"already-signed-up:{user.Id}";
        if (recent.TryGetValue(cacheKey, out _))
        {
            return;
        }
        recent.Set(cacheKey, true, ResendWait);
        await mailer.SendAsync(Emails.AlreadySignedUp(
            user, SiteLinks.To(config, "/sign-in"), SiteLinks.To(config, "/forgot-password")));
    }

    // Emails a link to the site's /confirm-email page, carrying the account's id and a token that
    // proves the email reached its owner. Tokens work for a day (Identity's default). signedUpAgain:
    // someone signed up again with the address of an account that's still unconfirmed.
    private static async Task SendConfirmationAsync(
        AppUser user, UserManager<AppUser> users, IMailer mailer, IConfiguration config, bool signedUpAgain = false)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var link = SiteLinks.To(config, $"/confirm-email?user={Uri.EscapeDataString(user.Id)}&token={LinkTokens.Encode(token)}");

        await mailer.SendAsync(signedUpAgain ? Emails.ConfirmEmailAgain(user, link) : Emails.ConfirmEmail(user, link));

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
