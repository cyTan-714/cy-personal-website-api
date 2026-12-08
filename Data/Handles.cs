namespace CyPersonalWebsite.Api.Data;

// A handle is a member's own address on the site: tancheeyang.com/u/aina. It's optional, and having
// one is the member's yes to a page of their own (see the v6 plan). Like DisplayNames, it's public,
// so it must never carry an email address or anything made from one (see "Member privacy" in
// CLAUDE.md). Like a Laravel rule: nullable|between:3,20|regex:/^[a-z0-9_]+$/|unique:users,handle
public static class Handles
{
    public const int MinLength = 3;
    public const int MaxLength = 20;

    // Words that look like the site's own pages, or like someone official. Taken for everyone.
    private static readonly HashSet<string> Reserved =
    [
        "admin", "administrator", "api", "about", "contact", "dashboard", "feed", "help", "home", "login",
        "logout", "me", "member", "members", "mod", "moderator", "new", "official", "owner", "places",
        "privacy", "projects", "resume", "root", "settings", "sign_in", "sign_up", "signin", "signup",
        "staff", "stats", "support", "system", "tracker", "u", "user", "users",
    ];

    // The handle to save (trimmed and in lower case, or null when it's blank) or the message to show
    // under the field. Capitals are allowed in and turned to lower case, so Aina and aina are one handle.
    public static (string? Handle, string? Error) Clean(string? input, string? email)
    {
        var handle = input?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(handle))
        {
            return (null, null);
        }
        if (handle.Length < MinLength || handle.Length > MaxLength)
        {
            return (null, $"Use {MinLength} to {MaxLength} characters.");
        }
        // Only a to z, 0 to 9 and _, so no @, no dots and no look-alike letters from other alphabets
        if (!handle.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_'))
        {
            return (null, "Use only letters, numbers and _.");
        }
        if (LooksLikeEmail(handle, email))
        {
            return (null, "That's the start of your email address. Everyone sees your handle, so pick something else.");
        }
        return (handle, null);
    }

    // Whether no one can have this handle: it's one of the site's words. The site shows it as taken.
    public static bool IsReserved(string handle) => Reserved.Contains(handle);

    // Whether the handle is the part of your email before the @, with its dots, dashes and any +tag
    // left out (jane.doe+gym@example.com gives janedoe). That's the one handle that would give your
    // email away, so it's turned down even though you chose it yourself.
    private static bool LooksLikeEmail(string handle, string? email)
    {
        var at = email?.IndexOf('@') ?? -1;
        if (email is null || at <= 0)
        {
            return false;
        }
        var local = email[..at].ToLowerInvariant();
        var plus = local.IndexOf('+');
        if (plus >= 0)
        {
            local = local[..plus];
        }
        var bare = new string(local.Where(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_').ToArray());
        return bare.Length > 0 && handle == bare;
    }
}
