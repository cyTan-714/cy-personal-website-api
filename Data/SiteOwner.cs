using Microsoft.AspNetCore.Identity;

namespace CyPersonalWebsite.Api.Data;

// The site's owner: you. The account whose email is in the Site:OwnerEmail setting gets the Owner
// role, and the "Owner" policy (see Program.cs) lets only that role into owner-only endpoints, such
// as the visitor stats. Like a role from a Laravel permissions package, checked by a gate. The
// public tracker page shows the owner's log too.
//
// The role follows the setting: each time the API starts, the account with that email gets it, and
// any other account that has it loses it. An account created after the API started gets it at the
// next start. The role travels in the login cookie, so it takes effect at your next sign-in.
public static class SiteOwner
{
    // The role's name, and the name of the policy that asks for it
    public const string Role = "Owner";
    public const string Policy = "Owner";

    // The owner's user id, or null when Site:OwnerEmail is empty or no account has that email
    public static async Task<string?> FindIdAsync(UserManager<AppUser> users, IConfiguration config) =>
        (await FindAsync(users, config))?.Id;

    // Makes the Owner role match the setting. Program.cs runs it once, when the API starts.
    public static async Task SyncRoleAsync(IServiceProvider services, IConfiguration config)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        var users = services.GetRequiredService<UserManager<AppUser>>();

        if (!await roles.RoleExistsAsync(Role))
        {
            await roles.CreateAsync(new IdentityRole(Role));
        }

        var owner = await FindAsync(users, config);

        // Anyone else with the role loses it, so changing the setting moves the role. A new security
        // stamp ends their sign-in within 30 minutes, so their login cookie stops carrying the role.
        foreach (var user in await users.GetUsersInRoleAsync(Role))
        {
            if (user.Id != owner?.Id)
            {
                await users.RemoveFromRoleAsync(user, Role);
                await users.UpdateSecurityStampAsync(user);
            }
        }

        if (owner is not null && !await users.IsInRoleAsync(owner, Role))
        {
            await users.AddToRoleAsync(owner, Role);
        }

        // The owner never has to confirm an email or wait for approval, so you can't lock yourself out,
        // even with a test account made on your computer
        if (owner is not null && (!owner.EmailConfirmed || owner.ApprovedAt is null))
        {
            owner.EmailConfirmed = true;
            owner.ApprovedAt ??= DateTime.UtcNow;
            await users.UpdateAsync(owner);
        }
    }

    // The account with the email in Site:OwnerEmail, read like config('site.owner_email') in Laravel
    private static async Task<AppUser?> FindAsync(UserManager<AppUser> users, IConfiguration config)
    {
        var email = config["Site:OwnerEmail"];
        return string.IsNullOrWhiteSpace(email) ? null : await users.FindByEmailAsync(email.Trim());
    }
}
