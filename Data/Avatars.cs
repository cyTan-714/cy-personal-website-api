namespace CyPersonalWebsite.Api.Data;

// A member's picture: one of the site's own icons on one of its colours, chosen in Settings > Sharing
// or from More. It's saved as a short key such as "kettlebell-sky", and the site draws the icon itself,
// so for an icon nothing is stored but the key. "initials-sky" keeps your initials on a colour, and no
// key at all (null) is the green initials everyone had before avatars. Like a Laravel rule:
// nullable|in:dumbbell-emerald,dumbbell-sky,...
//
// An uploaded photo is the other kind of picture: its key is "photo-" and the photo's code, and it's
// set by PUT /api/auth/avatar/photo, never through Clean (see Data/MemberPhotos.cs).
//
// The picture is public, like the display name. It's made only from these lists, so it can never
// carry an email or anything else about the account (see "Member privacy" in CLAUDE.md).
//
// The site has the same two lists (src/lib/avatars.ts). Add to both, and never rename or take away a
// key that's in use: the site shows initials for a key it doesn't know, so an old picture would
// quietly turn back into initials.
public static class Avatars
{
    public const int MaxLength = 32;

    // "initials" isn't an icon: it's your initials, in the colour you pick
    public static readonly IReadOnlyList<string> Icons =
    [
        "initials", "dumbbell", "kettlebell", "hold", "mountain", "runner", "bike", "swim", "heart",
        "flame", "bolt", "trophy", "timer",
    ];

    public static readonly IReadOnlyList<string> Colours = ["emerald", "sky", "violet", "rose", "amber", "slate"];

    // Every key there is, such as "bike-amber", built once from the two lists
    private static readonly HashSet<string> Keys =
        Icons.SelectMany(icon => Colours.Select(colour => $"{icon}-{colour}")).ToHashSet();

    // The key to save (trimmed and in lower case, or null when it's blank) or the message to show.
    // "initials-emerald" is saved as null, since that's what no choice looks like anyway.
    public static (string? Avatar, string? Error) Clean(string? input)
    {
        var avatar = input?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(avatar) || avatar == "initials-emerald")
        {
            return (null, null);
        }
        if (avatar.Length > MaxLength || !Keys.Contains(avatar))
        {
            return (null, "Pick one of the pictures and colours shown.");
        }
        return (avatar, null);
    }
}
