using Microsoft.AspNetCore.Identity;

namespace CyPersonalWebsite.Api.Data;

// A user account. IdentityUser already has Email, PasswordHash, the lockout
// fields and more, a bit like Laravel's User model. We only add what's missing.
public class AppUser : IdentityUser
{
    // The name the site shows, such as "Chee Yang"
    public string? DisplayName { get; set; }
}
