using CyPersonalWebsite.Api.Data;

namespace CyPersonalWebsite.Api.Endpoints;

// Checks and small sums the tracker endpoints share, like custom rules reused across Laravel
// form requests
public static class TrackerRules
{
    public const string StepMessage = "Use a step from 0.25 to 50 kg, with up to 2 decimal places.";

    // Runs and hikes: the sessions that always have a distance, and can have a route. A swim or a ride has
    // one too when you give it, but follows its own rules (ActivityRules.cs).
    public static bool HasDistance(SessionType type) => type is SessionType.Run or SessionType.Hike;

    // A set's volume: weight × reps. A dumbbell weight is for one dumbbell, so it counts twice,
    // one in each hand.
    public static decimal Volume(decimal weightKg, int reps, Equipment equipment) =>
        weightKg * reps * (equipment == Equipment.Dumbbell ? 2 : 1);

    // A weight step from 0.25 to 50 kg, with no more than 2 decimal places
    public static bool IsValidStep(decimal step) =>
        step is >= 0.25m and <= 50m && decimal.Round(step, 2) == step;

    // "  Cable   crossover " becomes "Cable crossover"
    public static string CleanName(string? name) =>
        string.Join(' ', (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    // A blank note is saved as null
    public static string? CleanNote(string? note) =>
        string.IsNullOrWhiteSpace(note) ? null : note.Trim();

    // A link for a public page: a full http or https address of up to 300 characters. Anything
    // else, such as javascript:..., is turned away, so a link on the site can never run a script.
    public static bool IsWebLink(string link) =>
        link.Length <= 300
        && Uri.TryCreate(link, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}
