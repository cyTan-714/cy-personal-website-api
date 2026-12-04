using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.AspNetCore.Identity;

namespace CyPersonalWebsite.Api.Endpoints;

// What the site sends to sign up and to sign in. A record is a small class
// for carrying data, filled in from the JSON body of the request.
public record RegisterRequest(string Email, string Password, string? DisplayName);
public record LoginRequest(string Email, string Password);

// What the API sends back about a user. Never the password hash. IsOwner says the account has the
// Owner role (see Data/SiteOwner.cs): only then does the site show the visitor stats.
public record UserResponse(string Email, string? DisplayName, bool IsOwner);

public static class AuthEndpoints
{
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

        // Sign up. Closed unless the Auth:AllowRegistration setting is true.
        auth.MapPost("/register", async (RegisterRequest request, UserManager<AppUser> users, IConfiguration config) =>
        {
            if (!config.GetValue<bool>("Auth:AllowRegistration"))
            {
                return Results.Problem("Sign-up is closed.", statusCode: StatusCodes.Status403Forbidden);
            }

            var user = new AppUser
            {
                UserName = request.Email,
                Email = request.Email,
                DisplayName = request.DisplayName,
            };

            // Checks the email and password rules, hashes the password, then saves the user
            var result = await users.CreateAsync(user, request.Password);
            if (!result.Succeeded)
            {
                return Results.ValidationProblem(ToErrors(result));
            }

            // A new account isn't the owner yet: the role is given when the API starts
            return Results.Ok(new UserResponse(user.Email ?? "", user.DisplayName, IsOwner: false));
        }).RequireRateLimiting("auth");

        // Sign in. If it works, the answer carries the login cookie for the browser to keep.
        auth.MapPost("/login", async (LoginRequest request, SignInManager<AppUser> signIn) =>
        {
            // isPersistent: stay signed in after the browser closes.
            // lockoutOnFailure: count wrong passwords towards the lockout (see Program.cs).
            var result = await signIn.PasswordSignInAsync(
                request.Email, request.Password, isPersistent: true, lockoutOnFailure: true);

            if (result.IsLockedOut)
            {
                return Results.Problem(
                    "Too many wrong passwords. Try again in a few minutes.",
                    statusCode: StatusCodes.Status429TooManyRequests);
            }

            if (!result.Succeeded)
            {
                // The same message for a wrong email or a wrong password,
                // so nobody can use this to find out which emails have accounts
                return Results.Problem("Wrong email or password.", statusCode: StatusCodes.Status401Unauthorized);
            }

            return Results.NoContent();
        }).RequireRateLimiting("auth");

        // Sign out: tells the browser to delete the login cookie
        auth.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        });

        // Who is signed in? RequireAuthorization() works like Laravel's ->middleware('auth'):
        // without a valid login cookie the answer is 401 and this code never runs.
        auth.MapGet("/me", async (ClaimsPrincipal principal, UserManager<AppUser> users) =>
        {
            var user = await users.GetUserAsync(principal);
            // IsOwner comes from the login cookie, where the Owner policy looks too, so the site never
            // shows the stats link to someone the API would turn away
            return user is null
                ? Results.Unauthorized()
                : Results.Ok(new UserResponse(user.Email ?? "", user.DisplayName, principal.IsInRole(SiteOwner.Role)));
        }).RequireAuthorization();

        return app;
    }

    // Turns Identity's errors into { "PasswordTooShort": ["Passwords must be at least 10 characters."] }
    private static Dictionary<string, string[]> ToErrors(IdentityResult result) =>
        result.Errors
            .GroupBy(error => error.Code)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray());
}
