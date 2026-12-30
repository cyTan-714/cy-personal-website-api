namespace CyPersonalWebsite.Api.Data;

// What can stand on a member's Community island (Part 160): one house in the middle, a piece on each of
// the four large plots, and a decoration in each of the three small spots. Saved as words ("ClimbingWall"),
// so new ones can join later without touching saved rows. JSON sends them as "climbingWall".
public enum IslandHouse
{
    OrangeRoof,
    BlueRoof,
    LeafRoof,
    LogCabin,
}

public enum IslandPiece
{
    Gym,
    ClimbingWall,
    Pool,
    Track,
    Court,
    Camp,
    YogaGarden,
    PunchBag,
}

public enum IslandDecoration
{
    Flowers,
    Waterfall,
    Lamp,
    Bicycle,
}

// The small island other members visit in Community, one row a member in "community_islands". It isn't
// the island on Home (Data/IslandUnlock.cs): that one grows by itself, and this one its member builds.
// No row means the member never built one, and then it's filled from the sports they share
// (Endpoints/CommunityIslandRules.cs). An empty plot or spot is null. The row goes with the account.
public class CommunityIsland
{
    // Also the primary key: one island a member, like a hasOne in Laravel
    public string UserId { get; set; } = "";

    public IslandHouse House { get; set; }

    // The four large plots, as you look at the island
    public IslandPiece? BackLeft { get; set; }
    public IslandPiece? BackRight { get; set; }
    public IslandPiece? FrontLeft { get; set; }
    public IslandPiece? FrontRight { get; set; }

    // The three small spots
    public IslandDecoration? SpotLeft { get; set; }
    public IslandDecoration? SpotRight { get; set; }
    public IslandDecoration? SpotFront { get; set; }

    // Always stored in UTC
    public DateTime UpdatedAt { get; set; }
}
