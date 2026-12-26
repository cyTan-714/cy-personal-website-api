using System.Globalization;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;
using static System.FormattableString;

namespace CyPersonalWebsite.Api.Endpoints;

// What the coach's note is written from (Part 109): the numbers of one finished week, worked out here in
// C# from the same rows as the dashboard. The model gets these facts and nothing else: no name, email,
// handle, session titles, notes, places or routes. Exercise names are sent, the member's own included,
// because a note about "bench press" says more than one about "exercise 12". An activity is sent as its
// sport ("badminton"), and the member's own activities only as "otherActivity", never by name.
public record CoachFacts(
    DateOnly WeekStart,
    DateOnly WeekEnd,
    int WeeklyTarget,
    int Sessions,
    int SessionsWeekBefore,
    int StreakWeeks,
    List<string> DaysTrained,
    int Minutes,
    Dictionary<string, int> SessionsByType,
    CoachGymFacts? Gym,
    CoachClimbFacts? Bouldering,
    CoachFootFacts? RunsAndHikes,
    List<string> RecordsSet);

public record CoachGymFacts(int Sessions, decimal LiftedKg, decimal LiftedKgWeekBefore, Dictionary<string, int> SetsByMuscle, List<CoachExerciseFacts> Exercises);

public record CoachExerciseFacts(string Name, string? Muscle, int Sets, string BestSet);

public record CoachClimbFacts(int Sessions, int Sends, string? HardestSend);

public record CoachFootFacts(int Runs, int Hikes, double RunKm, double HikeKm, int ClimbM);

public static class CoachFactsBuilder
{
    // The facts of the week that starts on monday, or null when nothing was logged that week (then the
    // model isn't asked at all, and the site says something kind on its own)
    internal static async Task<CoachFacts?> BuildAsync(AppDbContext db, string userId, DateOnly monday, int target)
    {
        var (sessions, sets, sends) = await DashboardEndpoints.LoadRowsAsync(db, db.TrainingSessions.Where(s => s.UserId == userId));
        var start = MalaysiaTime.StartOf(monday);
        var end = MalaysiaTime.StartOf(monday.AddDays(7));
        var weekBefore = MalaysiaTime.StartOf(monday.AddDays(-7));
        bool InWeek(DateTime startedAt) => startedAt >= start && startedAt < end;

        var week = sessions.Where(s => InWeek(s.StartedAt)).ToList();
        if (week.Count == 0)
        {
            return null;
        }

        var weekSets = sets.Where(set => InWeek(set.StartedAt)).ToList();
        var weekSends = sends.Where(send => InWeek(send.StartedAt)).ToList();

        return new CoachFacts(
            monday,
            monday.AddDays(6),
            target,
            week.Count,
            sessions.Count(s => s.StartedAt >= weekBefore && s.StartedAt < start),
            // The streak as it stood on that Sunday
            DashboardEndpoints.Streak(sessions, monday.AddDays(6), target).Weeks,
            week.Select(s => MalaysiaTime.DateOf(s.StartedAt)).Distinct().Order()
                .Select(day => day.DayOfWeek.ToString()).ToList(),
            week.Where(s => s.EndedAt is not null).Sum(s => (int)(s.EndedAt!.Value - s.StartedAt).TotalMinutes),
            week.GroupBy(KindName).ToDictionary(group => group.Key, group => group.Count()),
            await GymAsync(db, week, weekSets, sets, start, weekBefore),
            Climbs(week, weekSends),
            Foot(week),
            RecordLines(sessions, sets, sends, InWeek));
    }

    // "gym", "run", "badminton": what kind of session it was, in a word the model understands. An "I trained
    // today" has the same word with WithoutDetails after it ("gymWithoutDetails"), so the note doesn't look
    // for sets or a distance it never had. Your own activities stay "otherActivity": their names are yours.
    private static string KindName(DashboardEndpoints.SessionRow session) => session.Type == SessionType.Trained
        ? (session.TrainedAs is SessionType kind ? KindName(kind, session.Sport) : "trained") + "WithoutDetails"
        : KindName(session.Type, session.Sport);

    private static string KindName(SessionType type, Sport? sport) => (type, sport) switch
    {
        (SessionType.Activity, null or Sport.Other) => "otherActivity",
        (SessionType.Activity, Sport named) => Camel(named.ToString()),
        _ => Camel(type.ToString()),
    };

    private static async Task<CoachGymFacts?> GymAsync(
        AppDbContext db, List<DashboardEndpoints.SessionRow> week, List<DashboardEndpoints.SetRow> weekSets,
        List<DashboardEndpoints.SetRow> allSets, DateTime start, DateTime weekBefore)
    {
        var gymSessions = week.Count(s => s.Type == SessionType.Gym);
        if (gymSessions == 0)
        {
            return null;
        }

        // The muscle each exercise works, in one small query for the exercises of that week
        var exerciseIds = weekSets.Select(set => set.ExerciseId).Distinct().ToList();
        var muscles = await db.Exercises
            .Where(e => exerciseIds.Contains(e.Id))
            .Select(e => new { e.Id, e.Muscle })
            .ToDictionaryAsync(e => e.Id, e => e.Muscle);

        var exercises = weekSets
            .GroupBy(set => set.ExerciseId)
            .Select(group =>
            {
                var best = group.OrderByDescending(set => set.WeightKg).ThenByDescending(set => set.Reps).First();
                var muscle = muscles.GetValueOrDefault(group.Key);
                return new CoachExerciseFacts(
                    best.Name,
                    muscle is null ? null : Camel(muscle.Value.ToString()),
                    group.Count(),
                    best.WeightKg > 0 ? Invariant($"{best.WeightKg:0.##} kg x {best.Reps}") : $"{best.Reps} reps");
            })
            .OrderByDescending(e => e.Sets)
            .Take(12)
            .ToList();

        return new CoachGymFacts(
            gymSessions,
            Math.Round(Lifted(weekSets), 0),
            Math.Round(Lifted(allSets.Where(set => set.StartedAt >= weekBefore && set.StartedAt < start)), 0),
            exercises.Where(e => e.Muscle is not null)
                .GroupBy(e => e.Muscle!)
                .ToDictionary(group => group.Key, group => group.Sum(e => e.Sets)),
            exercises);
    }

    private static decimal Lifted(IEnumerable<DashboardEndpoints.SetRow> sets) =>
        sets.Sum(set => TrackerRules.Volume(set.WeightKg, set.Reps, set.Equipment));

    private static CoachClimbFacts? Climbs(List<DashboardEndpoints.SessionRow> week, List<DashboardEndpoints.SendRow> sends)
    {
        var climbSessions = week.Count(s => s.Type == SessionType.Bouldering);
        if (climbSessions == 0)
        {
            return null;
        }
        var hardest = DashboardEndpoints.HardestOf(sends);
        return new CoachClimbFacts(climbSessions, sends.Count, hardest is null ? null : Grade(hardest.System, hardest.Grade));
    }

    private static CoachFootFacts? Foot(List<DashboardEndpoints.SessionRow> week)
    {
        var runs = week.Where(s => s.Type == SessionType.Run).ToList();
        var hikes = week.Where(s => s.Type == SessionType.Hike).ToList();
        if (runs.Count + hikes.Count == 0)
        {
            return null;
        }
        return new CoachFootFacts(
            runs.Count,
            hikes.Count,
            Math.Round(runs.Sum(s => s.DistanceM ?? 0) / 1000.0, 1),
            Math.Round(hikes.Sum(s => s.DistanceM ?? 0) / 1000.0, 1),
            runs.Concat(hikes).Sum(s => s.ElevationGainM ?? 0));
    }

    // Each record set that week, in words, from the dashboard's own record rules
    private static List<string> RecordLines(
        List<DashboardEndpoints.SessionRow> sessions, List<DashboardEndpoints.SetRow> sets,
        List<DashboardEndpoints.SendRow> sends, Func<DateTime, bool> inWeek)
    {
        var lines = new List<string>();
        foreach (var record in DashboardEndpoints.Records(sessions, sets, sends).Where(r => inWeek(r.StartedAt)).Reverse())
        {
            lines.Add(record switch
            {
                GymRecord gym => Invariant($"{gym.Name}: {gym.WeightKg:0.##} kg x {gym.Reps} (best before: {gym.PreviousWeightKg:0.##} kg x {gym.PreviousReps})"),
                BoulderingRecord climb => $"First {Grade(climb.GradeSystem, climb.Grade)} sent (hardest before: {Grade(climb.GradeSystem, climb.PreviousBest)})",
                _ => "",
            });
        }
        foreach (var record in DashboardEndpoints.OnFootRecords(sessions).Where(r => inWeek(r.StartedAt)).Reverse())
        {
            lines.Add(record.Kind switch
            {
                OnFootRecordKind.Fastest1k => $"Fastest 1 km: {Time(record.Value)} (before: {Time(record.Previous)})",
                OnFootRecordKind.Fastest5k => $"Fastest 5 km: {Time(record.Value)} (before: {Time(record.Previous)})",
                OnFootRecordKind.Fastest10k => $"Fastest 10 km: {Time(record.Value)} (before: {Time(record.Previous)})",
                OnFootRecordKind.LongestRun => $"Longest run: {Km(record.Value)} (before: {Km(record.Previous)})",
                OnFootRecordKind.LongestHike => $"Longest hike: {Km(record.Value)} (before: {Km(record.Previous)})",
                _ => $"Biggest climb on a hike: {record.Value} m up (before: {record.Previous} m)",
            });
        }
        foreach (var record in DashboardEndpoints.ActivityRecords(sessions).Where(r => inWeek(r.StartedAt)).Reverse())
        {
            var name = record.Kind == ActivityRecordKind.LongestSwim ? "Longest swim" : "Longest ride";
            lines.Add(Invariant($"{name}: {record.Value / 1000.0:0.0#} km (before: {record.Previous / 1000.0:0.0#} km)"));
        }
        return lines.Where(line => line.Length > 0).Take(10).ToList();
    }

    // "7 dots on BUMP's scale", "V4", "Font 6A+": how a person would say a grade
    private static string Grade(GradeSystem system, string grade) => system switch
    {
        GradeSystem.BumpDots => $"{grade} on BUMP's dot scale",
        GradeSystem.V => grade,
        _ => $"Font {grade}",
    };

    private static string Time(int seconds) =>
        seconds >= 3600 ? TimeSpan.FromSeconds(seconds).ToString(@"h\:mm\:ss") : TimeSpan.FromSeconds(seconds).ToString(@"m\:ss");

    private static string Km(int metres) => (metres / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " km";

    // "Bouldering" → "bouldering", like the JSON the site gets
    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];
}
