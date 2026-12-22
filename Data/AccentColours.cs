namespace CyPersonalWebsite.Api.Data;

// The accent colours a member can pick for their own view of the tracker (AppUser.AccentColour). The
// site colours buttons, rings, numbers and the tab bar with it, on every device they sign in on. It only
// changes what the member sees: other people's pages keep their own colours.
public static class AccentColours
{
    // Peach, the colour of the site's public pages (Part 122). Before that it was green.
    public const string Default = "peach";
    public const int MaxLength = 10;

    // The site no longer offers orange: peach took its place, and it shows accounts that still have orange
    // as peach. It stays accepted here for a page that was open since before that.
    public static readonly string[] All = ["peach", "green", "blue", "violet", "pink", "coral", "orange"];

    // "Violet" or " violet " is violet; anything else (or nothing) is null
    public static string? Clean(string? colour)
    {
        var clean = colour?.Trim().ToLowerInvariant();
        return clean is not null && All.Contains(clean) ? clean : null;
    }
}
