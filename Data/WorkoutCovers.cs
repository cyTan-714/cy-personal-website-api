namespace CyPersonalWebsite.Api.Data;

// A workout's cover: the picture on its card on the site's Workouts page. It's saved as a short key
// such as "chest", and the site has the picture for each key (public/images/workouts/<key>.webp), so
// nothing but the key is stored. No key (null) is a plain card. Like a Laravel rule:
// nullable|in:chest,back,legs,...
//
// The site has the same list (src/lib/workoutCovers.ts). Add to both, and never rename or take away
// a key that's in use: the site shows a plain card for a key it doesn't know.
public static class WorkoutCovers
{
    public const int MaxLength = 20;

    public static readonly IReadOnlyList<string> Keys =
        ["chest", "back", "legs", "glutes", "arms", "core", "shoulders", "fullbody"];

    // The key to save (trimmed and in lower case, or null for no cover) or the message to show
    public static (string? Cover, string? Error) Clean(string? input)
    {
        var cover = input?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(cover))
        {
            return (null, null);
        }
        if (cover.Length > MaxLength || !Keys.Contains(cover))
        {
            return (null, "Pick one of the covers shown.");
        }
        return (cover, null);
    }
}
