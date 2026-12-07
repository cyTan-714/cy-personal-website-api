using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace CyPersonalWebsite.Api.Data;

// Who counts as a member. Signing up isn't enough: the account has to confirm its email address and
// then be approved by the owner. Until then it can sign in, but only to see "Waiting for approval".
//
// How the API keeps a waiting account out:
// - Its login cookie carries a "pending" claim (added by MemberClaimsFactory, below).
// - The default policy (Program.cs) turns away anyone with that claim, so every endpoint behind a
//   plain RequireAuthorization() answers 403. Like a Laravel 'approved' middleware added to the
//   'auth' group, so no route can forget it.
// - /api/auth/me uses the SignedIn policy instead, so the site can still ask who is signed in.
// - Pages that show other people's sessions treat a waiting account as a visitor (SessionAccess.cs).
//
// The claim says "pending" rather than "approved" on purpose: login cookies made before this existed
// have neither, and all of those accounts were approved, so they keep working without signing in again.
public static class MemberApproval
{
    public const string PendingClaim = "pending";

    // Just signed in, approved or not. Only for endpoints a waiting account needs, like /api/auth/me.
    public const string SignedInPolicy = "SignedIn";

    public const int HowYouKnowMeMaxLength = 500;

    // Whether this sign-in is still waiting for approval. The owner never is.
    public static bool IsPending(ClaimsPrincipal user) =>
        user.HasClaim(PendingClaim, "true") && !user.IsInRole(SiteOwner.Role);
}

// Builds what goes in the login cookie when someone signs in. Identity's own factory adds the user's
// id, email and roles; this adds the pending claim while the account waits for approval. Identity
// rebuilds the cookie every 5 minutes (see Program.cs), and /api/auth/me does it straight away once the account is
// approved, so the claim doesn't linger.
public class MemberClaimsFactory(
    UserManager<AppUser> users,
    RoleManager<IdentityRole> roles,
    IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AppUser, IdentityRole>(users, roles, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        if (user.ApprovedAt is null)
        {
            identity.AddClaim(new Claim(MemberApproval.PendingClaim, "true"));
        }
        return identity;
    }
}
