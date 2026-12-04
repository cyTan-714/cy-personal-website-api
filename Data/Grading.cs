namespace CyPersonalWebsite.Api.Data;

// The grades of each grade system, easiest first, so a grade's place in its list says how hard
// it is. The site gets these lists from GET /api/grading, and the API checks every logged grade
// against them.
public static class Grading
{
    // BUMP's dots, from 1 dot to 12 dots, then Alien for the hardest problems
    private static readonly string[] BumpDotGrades =
        ["1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "Alien"];

    // VB (beginner), then V0 to V17
    private static readonly string[] VGrades =
    [
        "VB", "V0", "V1", "V2", "V3", "V4", "V5", "V6", "V7", "V8",
        "V9", "V10", "V11", "V12", "V13", "V14", "V15", "V16", "V17",
    ];

    // Font: 3, then 4A up to 9A, each letter grade followed by its + grade
    private static readonly string[] FontGrades =
    [
        "3", "4A", "4A+", "4B", "4B+", "4C", "4C+", "5A", "5A+", "5B", "5B+", "5C", "5C+",
        "6A", "6A+", "6B", "6B+", "6C", "6C+", "7A", "7A+", "7B", "7B+", "7C", "7C+",
        "8A", "8A+", "8B", "8B+", "8C", "8C+", "9A",
    ];

    // Rough V-scale and Font estimates for each of BUMP's dots, in the same order as the dots.
    // They come from Gear Loop. BUMP publishes no official conversion, so they're only ever
    // shown as estimates, with their source.
    public static readonly (string V, string Font)[] BumpEstimates =
    [
        ("VB", "3"),
        ("V0", "4B–4B+"),
        ("V1", "5A–5B"),
        ("V2", "5B–5C"),
        ("V3", "5C+–6A+"),
        ("V4", "6A+–6B+"),
        ("V5", "6C–6C+"),
        ("V6", "6C+–7A"),
        ("V7", "7A+–7B"),
        ("V8", "7B–7B+"),
        ("V9", "7C"),
        ("V10", "7C+"),
        ("≥ V10", "≥ 7C+"),
    ];

    public const string EstimatesSource = "Gear Loop";
    public const string EstimatesUrl = "https://gearloop.app/gyms/bump-bouldering-jaya-one-petaling-jaya/";

    // A system's grades, easiest first
    public static IReadOnlyList<string> GradesOf(GradeSystem system) => system switch
    {
        GradeSystem.BumpDots => BumpDotGrades,
        GradeSystem.V => VGrades,
        GradeSystem.Font => FontGrades,
        _ => [],
    };

    // The grade written the way its list writes it ("v4" becomes "V4", "alien" becomes "Alien"),
    // or null when the system has no such grade
    public static string? Normalize(GradeSystem system, string? grade)
    {
        var wanted = grade?.Trim() ?? "";
        return GradesOf(system).FirstOrDefault(g => string.Equals(g, wanted, StringComparison.OrdinalIgnoreCase));
    }

    // Gear Loop's rough V-scale and Font estimates for one of BUMP's dots, such as ("V5", "6C–6C+")
    // for 7 dots. Null for the other systems, which have no estimates.
    public static (string V, string Font)? EstimateOf(GradeSystem system, string grade)
    {
        var rank = Rank(system, grade);
        if (system != GradeSystem.BumpDots || rank < 0)
        {
            return null;
        }
        return BumpEstimates[rank];
    }

    // How hard a grade is within its system: 0 for the easiest, -1 for a grade it doesn't have
    public static int Rank(GradeSystem system, string grade)
    {
        var grades = GradesOf(system);
        for (var i = 0; i < grades.Count; i++)
        {
            if (grades[i] == grade)
            {
                return i;
            }
        }
        return -1;
    }
}
