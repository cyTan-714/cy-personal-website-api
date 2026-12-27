using CyPersonalWebsite.Api.Data;

namespace CyPersonalWebsite.Api.Endpoints;

// The five places on the island. Gym is Training Grounds, Peaks is Adventure Peaks, Bay is Bluewater Bay,
// Circuit is The Green Circuit and Home is Pip's Home; the site has their names in both languages.
public enum IslandPlace
{
    Gym,
    Peaks,
    Bay,
    Circuit,
    Home,
}

// How far a place has grown. Every island starts small but complete.
public enum IslandSize
{
    Starter,
    Medium,
    Full,
}

// When the island grows and what it hides: all the numbers are here. Only how often you train counts, never
// kilos, distance, records or the streak, and nothing is ever taken away, so a number can change later
// without a member losing something. No database in here, so it's easy to follow and to test.
public static class IslandRules
{
    // A place's two bigger sizes and how many of its sessions open each
    internal sealed record Growth(IslandPlace Place, int MediumAt, int FullAt, IslandPart Medium, IslandPart Full);

    // Pip's Home counts every session, so it needs more of them
    internal static readonly Growth[] Growths =
    [
        new(IslandPlace.Gym, 10, 30, IslandPart.GymMedium, IslandPart.GymFull),
        new(IslandPlace.Peaks, 10, 30, IslandPart.PeaksMedium, IslandPart.PeaksFull),
        new(IslandPlace.Bay, 10, 30, IslandPart.BayMedium, IslandPart.BayFull),
        new(IslandPlace.Circuit, 10, 30, IslandPart.CircuitMedium, IslandPart.CircuitFull),
        new(IslandPlace.Home, 25, 100, IslandPart.HomeMedium, IslandPart.HomeFull),
    ];

    // Five hidden places open the first time you do something
    private static readonly (IslandPart Part, SessionType Type, Sport? Sport)[] FirstTimes =
    [
        (IslandPart.ForestTrail, SessionType.Hike, null),
        (IslandPart.MuayThaiCorner, SessionType.Activity, Sport.MuayThai),
        (IslandPart.YogaGarden, SessionType.Activity, Sport.Yoga),
        (IslandPart.CyclingPath, SessionType.Activity, Sport.Cycling),
        (IslandPart.BadmintonCourt, SessionType.Activity, Sport.Badminton),
    ];

    // Three open by weeks trained: any week with at least one session, in a row or not. Someone who trains
    // once a week finds them as early as someone who trains every day.
    private static readonly (IslandPart Part, int Weeks)[] ByWeeks =
    [
        (IslandPart.Waterfall, 2),
        (IslandPart.Campsite, 6),
        (IslandPart.Lookout, 20),
    ];

    internal static readonly IslandPart[] HiddenPlaces = [.. FirstTimes.Select(f => f.Part), .. ByWeeks.Select(w => w.Part)];

    // How many sessions each place has had
    internal static Dictionary<IslandPlace, int> SessionsPerPlace(IReadOnlyCollection<DashboardEndpoints.SessionRow> sessions)
    {
        var counts = sessions
            .Select(PlaceOf)
            .Where(place => place != IslandPlace.Home)
            .GroupBy(place => place)
            .ToDictionary(group => group.Key, group => group.Count());
        counts[IslandPlace.Home] = sessions.Count;
        return counts;
    }

    // The weeks, Monday to Sunday in Malaysia, with at least one session
    internal static int WeeksTrained(IEnumerable<DashboardEndpoints.SessionRow> sessions) =>
        sessions.Select(s => MalaysiaTime.WeekOf(MalaysiaTime.DateOf(s.StartedAt))).Distinct().Count();

    // Everything these sessions have opened
    internal static List<IslandPart> Earned(IReadOnlyCollection<DashboardEndpoints.SessionRow> sessions)
    {
        var perPlace = SessionsPerPlace(sessions);
        var weeks = WeeksTrained(sessions);
        var earned = new List<IslandPart>();

        foreach (var growth in Growths)
        {
            var count = perPlace.GetValueOrDefault(growth.Place);
            if (count >= growth.MediumAt)
            {
                earned.Add(growth.Medium);
            }
            if (count >= growth.FullAt)
            {
                earned.Add(growth.Full);
            }
        }
        earned.AddRange(FirstTimes
            .Where(first => sessions.Any(s => TypeOf(s) == first.Type && s.Sport == first.Sport))
            .Select(first => first.Part));
        earned.AddRange(ByWeeks.Where(place => weeks >= place.Weeks).Select(place => place.Part));
        return earned;
    }

    // The place a session belongs to. Yoga, your own activities and an "I trained today" that doesn't say
    // what it was belong to no sport's place, so they only count for Pip's Home.
    private static IslandPlace PlaceOf(DashboardEndpoints.SessionRow session) => (TypeOf(session), session.Sport) switch
    {
        (SessionType.Gym, _) => IslandPlace.Gym,
        (SessionType.Activity, Sport.MuayThai) => IslandPlace.Gym,
        (SessionType.Bouldering or SessionType.Hike, _) => IslandPlace.Peaks,
        (SessionType.Activity, Sport.Swimming) => IslandPlace.Bay,
        (SessionType.Run, _) => IslandPlace.Circuit,
        (SessionType.Activity, Sport.Cycling or Sport.Badminton) => IslandPlace.Circuit,
        _ => IslandPlace.Home,
    };

    // "I trained today" counts as what you said you did
    private static SessionType TypeOf(DashboardEndpoints.SessionRow session) => session.TrainedAs ?? session.Type;
}
