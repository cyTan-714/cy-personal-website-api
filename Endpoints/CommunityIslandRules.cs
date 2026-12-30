using CyPersonalWebsite.Api.Data;

namespace CyPersonalWebsite.Api.Endpoints;

// An island as the API sends it and takes it: the house, and what stands on each plot and spot (null
// for an empty one)
public record IslandLayout(
    IslandHouse House,
    IslandPiece? BackLeft,
    IslandPiece? BackRight,
    IslandPiece? FrontLeft,
    IslandPiece? FrontRight,
    IslandDecoration? SpotLeft,
    IslandDecoration? SpotRight,
    IslandDecoration? SpotFront)
{
    internal static IslandLayout From(CommunityIsland island) => new(
        island.House,
        island.BackLeft,
        island.BackRight,
        island.FrontLeft,
        island.FrontRight,
        island.SpotLeft,
        island.SpotRight,
        island.SpotFront);
}

// How many sessions of one kind a member shares, and when the newest one started. Sport is only set
// for an activity. An "I trained today" counts as what it says it was.
public record SharedKind(SessionType Type, Sport? Sport, int Sessions, DateTime NewestAt);

// Which piece belongs to which kind of training, and the island a member who never built one gets.
// No database in here, only rules, so they're easy to read and check.
public static class CommunityIslandRules
{
    // Where sessions of this kind stand on an island. Null for a kind with no large piece: a ride
    // (its bicycle is a decoration), a member's own activity, or an "I trained today" that doesn't say.
    public static IslandPiece? PieceFor(SessionType type, Sport? sport) => (type, sport) switch
    {
        (SessionType.Gym, _) => IslandPiece.Gym,
        (SessionType.Bouldering, _) => IslandPiece.ClimbingWall,
        (SessionType.Run, _) => IslandPiece.Track,
        (SessionType.Hike, _) => IslandPiece.Camp,
        (SessionType.Activity, Sport.Swimming) => IslandPiece.Pool,
        (SessionType.Activity, Sport.Badminton) => IslandPiece.Court,
        (SessionType.Activity, Sport.Yoga) => IslandPiece.YogaGarden,
        (SessionType.Activity, Sport.MuayThai) => IslandPiece.PunchBag,
        _ => null,
    };

    // The island of a member who never built one: a piece for each of the four kinds they share most, the
    // front plots first, with flowers and a lamp so it never looks bare. Pass only the kinds other members
    // may see: an "Only me" sport must not turn up on an island.
    public static IslandLayout Filled(string memberId, IReadOnlyCollection<SharedKind> shared)
    {
        var pieces = shared
            .Select(kind => (Piece: PieceFor(kind.Type, kind.Sport), kind.Sessions))
            .Where(kind => kind.Piece is not null)
            .OrderByDescending(kind => kind.Sessions)
            // The same order every time when two are level
            .ThenBy(kind => kind.Piece)
            .Select(kind => kind.Piece)
            .Take(4)
            .ToList();

        return new IslandLayout(
            HouseFor(memberId),
            BackLeft: pieces.ElementAtOrDefault(2),
            BackRight: pieces.ElementAtOrDefault(3),
            FrontLeft: pieces.ElementAtOrDefault(0),
            FrontRight: pieces.ElementAtOrDefault(1),
            SpotLeft: shared.Any(kind => kind.Sport == Sport.Cycling) ? IslandDecoration.Bicycle : null,
            SpotRight: IslandDecoration.Lamp,
            SpotFront: IslandDecoration.Flowers);
    }

    // One of the four houses, always the same one for the same member, so new islands don't all look
    // alike. Not GetHashCode(): .NET gives a text a different one each time the API starts.
    private static IslandHouse HouseFor(string memberId)
    {
        var houses = Enum.GetValues<IslandHouse>();
        return houses[memberId.Sum(letter => letter) % houses.Length];
    }
}
