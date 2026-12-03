using System.Security.Claims;

namespace CyPersonalWebsite.Api.Endpoints;

public static class UserExtensions
{
    // The signed-in user's id, like auth()->id() in Laravel. For endpoints behind
    // RequireAuthorization(), where someone is always signed in.
    public static string GetUserId(this ClaimsPrincipal user) =>
        user.FindFirst(ClaimTypes.NameIdentifier)?.Value
        ?? throw new InvalidOperationException("Nobody is signed in. Is RequireAuthorization() missing?");
}
