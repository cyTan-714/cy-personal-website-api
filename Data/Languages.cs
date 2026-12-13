namespace CyPersonalWebsite.Api.Data;

// The languages the site comes in. A member's choice (AppUser.Language) decides which language their
// emails are written in; the site itself follows the choice too, on any device they sign in on.
public static class Languages
{
    public const string English = "en";
    public const string Chinese = "zh"; // Simplified Chinese
    public const int MaxLength = 5;

    public static readonly string[] All = [English, Chinese];

    // "zh", "ZH" or " zh " is zh; anything else (or nothing) is null
    public static string? Clean(string? language)
    {
        var clean = language?.Trim().ToLowerInvariant();
        return clean is not null && All.Contains(clean) ? clean : null;
    }
}
