using CyPersonalWebsite.Api.Data;

namespace CyPersonalWebsite.Api.Endpoints;

// A room as the API sends it: the wall's colour, and what stands in each spot (null for an empty one)
public record RoomLayout(RoomWall Wall, RoomThing? Left, RoomThing? Front, RoomThing? Right)
{
    internal static RoomLayout From(IslandRoom room) => new(room.Wall, room.SpotLeft, room.SpotFront, room.SpotRight);
}

// Which places have an inside, how each looks until its member changes it, and what fits where. No
// database in here, only rules. A new place gets its inside here: its standard room, and its things.
public static class IslandRoomRules
{
    // The places you can go inside, and how each looks at first: the wall, then left, front and right
    private static readonly Dictionary<IslandPiece, RoomLayout> Rooms = new()
    {
        [IslandPiece.Gym] = new(RoomWall.Cocoa, RoomThing.Plant, RoomThing.Kettlebells, RoomThing.Lamp),
        [IslandPiece.ClimbingWall] = new(RoomWall.Lilac, RoomThing.CrashPad, RoomThing.ChalkBucket, RoomThing.RopeStand),
        [IslandPiece.Pool] = new(RoomWall.Sky, RoomThing.SunLounger, RoomThing.BeachBall, RoomThing.Parasol),
        [IslandPiece.Track] = new(RoomWall.Peach, RoomThing.Hurdle, RoomThing.Cones, RoomThing.WaterTable),
        [IslandPiece.Court] = new(RoomWall.Sage, RoomThing.RacketStand, RoomThing.Shuttlecocks, RoomThing.UmpireChair),
        [IslandPiece.Camp] = new(RoomWall.Butter, RoomThing.Backpack, RoomThing.Campfire, RoomThing.CampChair),
        [IslandPiece.YogaGarden] = new(RoomWall.Peach, RoomThing.YogaMats, RoomThing.SingingBowl, RoomThing.Fountain),
        [IslandPiece.PunchBag] = new(RoomWall.Butter, RoomThing.GloveStand, RoomThing.KickPads, RoomThing.Gong),
    };

    // These five go anywhere
    private static readonly RoomThing[] Anywhere =
        [RoomThing.Plant, RoomThing.Radio, RoomThing.Lamp, RoomThing.Trophy, RoomThing.Bell];

    // And each place has four of its own. The same thing can stand in more than one spot.
    private static readonly Dictionary<IslandPiece, RoomThing[]> Own = new()
    {
        [IslandPiece.Gym] = [RoomThing.PunchBag, RoomThing.Dumbbells, RoomThing.Kettlebells, RoomThing.Bench],
        [IslandPiece.ClimbingWall] = [RoomThing.CrashPad, RoomThing.ChalkBucket, RoomThing.ShoeRack, RoomThing.RopeStand],
        [IslandPiece.Pool] = [RoomThing.SunLounger, RoomThing.Parasol, RoomThing.SwimBoards, RoomThing.BeachBall],
        [IslandPiece.Track] = [RoomThing.Hurdle, RoomThing.WaterTable, RoomThing.RunningShoes, RoomThing.Cones],
        [IslandPiece.Court] = [RoomThing.RacketStand, RoomThing.Shuttlecocks, RoomThing.UmpireChair, RoomThing.CourtBench],
        [IslandPiece.Camp] = [RoomThing.Campfire, RoomThing.Backpack, RoomThing.CampChair, RoomThing.CampStove],
        [IslandPiece.YogaGarden] = [RoomThing.YogaMats, RoomThing.StoneStack, RoomThing.SingingBowl, RoomThing.Fountain],
        [IslandPiece.PunchBag] = [RoomThing.GloveStand, RoomThing.CornerStool, RoomThing.KickPads, RoomThing.Gong],
    };

    // Too tall for the front: they would hide the sessions on the wall
    private static readonly RoomThing[] Tall = [RoomThing.PunchBag, RoomThing.Parasol, RoomThing.UmpireChair];

    // The place a web address names ("gym", "climbingWall"), or null when it has no inside
    public static IslandPiece? Find(string place)
    {
        foreach (var known in Rooms.Keys)
        {
            if (string.Equals(known.ToString(), place, StringComparison.OrdinalIgnoreCase))
            {
                return known;
            }
        }
        return null;
    }

    public static bool HasInside(IslandPiece place) => Rooms.ContainsKey(place);

    // The room of a member who never changed it
    public static RoomLayout Standard(IslandPiece place) => Rooms[place];

    // An empty spot always fits
    public static bool Fits(IslandPiece place, RoomThing? thing, bool front) =>
        thing is not RoomThing chosen
        || ((Anywhere.Contains(chosen) || Own[place].Contains(chosen)) && !(front && Tall.Contains(chosen)));
}
