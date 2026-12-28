namespace CyPersonalWebsite.Api.Data;

// Everything that can open on a member's island on Home: a bigger building in one of the five places, or
// a hidden place. When each one opens is in Endpoints/IslandRules.cs. Saved as a word ("GymMedium"), so new
// ones can join and the order here can change without touching saved rows. JSON sends them as "gymMedium".
public enum IslandPart
{
    GymMedium,
    GymFull,
    PeaksMedium,
    PeaksFull,
    BayMedium,
    BayFull,
    CircuitMedium,
    CircuitFull,
    HomeMedium,
    HomeFull,

    // The hidden places
    ForestTrail,
    MuayThaiCorner,
    YogaGarden,
    CyclingPath,
    BadmintonCourt,
    Waterfall,
    Campsite,
    Lookout,
}

// One thing that has opened on a member's island (Part 134), one row in "island_unlocks". Rows are only
// ever added: deleting a session later never takes a building or a place away. The key is the pair
// (user_id, unlock), so nothing opens twice, and the rows go with the account.
public class IslandUnlock
{
    public string UserId { get; set; } = "";

    public IslandPart Unlock { get; set; }

    // Always stored in UTC
    public DateTime UnlockedAt { get; set; }

    // When the site showed it to the member, on any device. Null means Pip still has to celebrate it.
    public DateTime? SeenAt { get; set; }
}
