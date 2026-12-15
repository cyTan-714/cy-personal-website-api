namespace CyPersonalWebsite.Api.Data;

// The accent colours a member can pick for their own view of the tracker (AppUser.AccentColour). The
// site colours buttons, rings, numbers and the tab bar with it, on every device they sign in on. It only
// changes what the member sees: other people's pages keep their own colours.
public static class AccentColours
{
    public const string Default = "green";
    public const int MaxLength = 10;

    public static readonly string[] All = ["green", "blue", "violet", "pink", "coral", "orange"];

    // "Violet" or " violet " is violet; anything else (or nothing) is null
    public static string? Clean(string? colour)
    {
        var clean = colour?.Trim().ToLowerInvariant();
        return clean is not null && All.Contains(clean) ? clean : null;
    }
}
