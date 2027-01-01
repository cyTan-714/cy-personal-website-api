using CyPersonalWebsite.Api.Data;

namespace CyPersonalWebsite.Api.Endpoints;

// A room as the API sends it: the wall's colour, and what stands in each spot (null for an empty one)
public record RoomLayout(RoomWall Wall, RoomThing? Left, RoomThing? Front, RoomThing? Right)
{
    internal static RoomLayout From(IslandRoom room) => new(room.Wall, room.SpotLeft, room.SpotFront, room.SpotRight);
}

// Which places have an inside, how each looks until its member changes it, and what fits where. No
// database in here, only rules. A new place gets its inside here: its name, its standard room, its things.
public static class IslandRoomRules
{
    // The places you can go inside. Only the gym for now.
    private static readonly Dictionary<IslandPiece, RoomLayout> Rooms = new()
    {
        [IslandPiece.Gym] = new(RoomWall.Cocoa, RoomThing.Plant, RoomThing.Kettlebells, RoomThing.Lamp),
    };

    // What can stand in each of these rooms. The same thing can stand in more than one spot.
    private static readonly Dictionary<IslandPiece, RoomThing[]> Things = new()
    {
        [IslandPiece.Gym] =
        [
            RoomThing.Plant, RoomThing.PunchBag, RoomThing.Radio, RoomThing.Dumbbells, RoomThing.Kettlebells,
            RoomThing.Lamp, RoomThing.Trophy, RoomThing.Bench, RoomThing.Bell,
        ],
    };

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

    // An empty spot always fits. The punch bag is too tall for the front: it would hide the sessions on the wall.
    public static bool Fits(IslandPiece place, RoomThing? thing, bool front) =>
        thing is not RoomThing chosen
        || (Things[place].Contains(chosen) && !(front && chosen == RoomThing.PunchBag));
}
