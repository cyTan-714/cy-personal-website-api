namespace CyPersonalWebsite.Api.Data;

// The colour of a room's back wall
public enum RoomWall
{
    Cocoa,
    Peach,
    Butter,
    Sage,
    Sky,
    Lilac,
}

// What can stand in a room. Which of them fit in which place and spot is in Endpoints/IslandRoomRules.cs.
public enum RoomThing
{
    Plant,
    PunchBag,
    Radio,
    Dumbbells,
    Kettlebells,
    Lamp,
    Trophy,
    Bench,
    Bell,

    // The climbing hall
    CrashPad,
    ChalkBucket,
    ShoeRack,
    RopeStand,

    // The pool house
    SunLounger,
    Parasol,
    SwimBoards,
    BeachBall,

    // Beside the running track
    Hurdle,
    WaterTable,
    RunningShoes,
    Cones,

    // The badminton hall
    RacketStand,
    Shuttlecocks,
    UmpireChair,
    CourtBench,

    // The tent
    Campfire,
    Backpack,
    CampChair,
    CampStove,

    // The yoga pavilion
    YogaMats,
    StoneStack,
    SingingBowl,
    Fountain,

    // The Muay Thai ring
    GloveStand,
    CornerStool,
    KickPads,
    Gong,
}

// The inside of one place on a member's Community island (Part 168), in "island_rooms": a wall colour and
// what stands in its three spots. A member can have one row for each kind of place. No row means they never
// changed that room, and then it looks as IslandRoomRules.Standard says. Saved as words of at most 20
// letters, like the island itself (Data/CommunityIsland.cs), so a new thing needs no migration. An empty
// spot is null. The rows go with the account.
public class IslandRoom
{
    // The primary key is the pair: one room a place for each member
    public string UserId { get; set; } = "";
    public IslandPiece Place { get; set; }

    public RoomWall Wall { get; set; }

    // The three spots, as you look into the room
    public RoomThing? SpotLeft { get; set; }
    public RoomThing? SpotFront { get; set; }
    public RoomThing? SpotRight { get; set; }

    // Always stored in UTC
    public DateTime UpdatedAt { get; set; }
}
