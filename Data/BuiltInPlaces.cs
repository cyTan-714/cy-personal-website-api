namespace CyPersonalWebsite.Api.Data;

// The places everyone can pick from without adding them: BUMP Bouldering's three branches.
// HasData in AppDbContext puts them into the database with the migration, like StarterExercises.
//
// Each Id is fixed for good, because sessions point at it. Ids up to 999 are kept for this list;
// places people add themselves start at 1000. Another gym joins this list only once its details
// are confirmed.
public static class BuiltInPlaces
{
    // When the list was written. HasData needs fixed values, so not DateTime.UtcNow.
    private static readonly DateTime Added = new(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc);

    public static Place[] All { get; } =
    [
        Make(1, "bump-jaya-one", "Jaya One", "Petaling Jaya", "https://www.bumpbouldering.com/jaya-one"),
        Make(2, "bump-pavilion-bukit-jalil", "Pavilion Bukit Jalil", "Kuala Lumpur", "https://www.bumpbouldering.com/pavilion-bukit-jalil"),
        // Inside Sunway Square Mall. BUMP's site has no page for this branch yet, so it links to the home page.
        Make(3, "bump-sunway-square", "Sunway Square", "Bandar Sunway", "https://www.bumpbouldering.com/"),
    ];

    private static Place Make(int id, string slug, string branch, string area, string website) => new()
    {
        Id = id,
        Slug = slug,
        Name = "BUMP Bouldering",
        Branch = branch,
        Area = area,
        GradeSystem = GradeSystem.BumpDots,
        Website = website,
        // A Google Maps search for the gym's name, as it's listed on Google Maps, which opens its page
        MapUrl = "https://www.google.com/maps/search/?api=1&query=" + Uri.EscapeDataString($"BUMP Bouldering {branch}"),
        CreatedAt = Added,
        UpdatedAt = Added,
    };
}
