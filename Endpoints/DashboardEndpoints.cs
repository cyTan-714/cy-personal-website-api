using System.Globalization;
using System.Security.Claims;
using System.Text.Json.Serialization;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// GET /api/dashboard: everything the tracker's dashboard shows, in one answer. Days and weeks are
// Malaysian ones (see MalaysiaTime.cs), and a week runs from Monday to Sunday.
// ShowWelcome: whether Home shows the welcome card (no sessions yet, and you haven't closed it).
// SetUp: whether you've saved the first-time setup, which ticks its step on that card. Both come
// last, so a site from before them just doesn't read them.
// ActivityRecords: your latest swim and ride records. WhatsNewSeenOn: the date of the newest "What's new"
// you've seen, null for none; the site shows its pop-up when it has a later one. Island: your island
// (IslandEndpoints.cs), which only a site from Part 135 on reads.
public record DashboardResponse(
    DateOnly Today,
    WeekSummary ThisWeek,
    StreakSummary Streak,
    BodyWeightSummary BodyWeight,
    ActivitySummary Activity,
    GradePyramid? Pyramid,
    List<PersonalRecord> Records,
    List<SessionListItem> RecentSessions,
    bool ShowWelcome,
    bool SetUp,
    List<OnFootRecord> OnFootRecords,
    List<ActivityRecord> ActivityRecords,
    DateOnly? WhatsNewSeenOn,
    IslandResponse Island);

// What the site sends when you close "What's new": the date of the newest one it showed
public record WhatsNewSeenRequest(DateOnly Date);

// This week so far. Week is its number in the year, the way calendars number weeks (ISO weeks).
// SessionsByDay has seven numbers, Monday first. LiftedKg adds up the volume of this week's gym
// sessions, the same way as a session's volumeKg, and LastWeekLiftedKg is all of last week's, to
// compare with. HardestSend is this week's hardest send, in the grade system you sent the most in.
// RunM and HikeM add up this week's runs and hikes in metres, and ClimbM how far they went up (the ones
// without a climb count as 0). They come last, so a site from before them just doesn't read them.
public record WeekSummary(
    int Week,
    DateOnly From,
    DateOnly To,
    int Sessions,
    int Target,
    List<int> SessionsByDay,
    decimal LiftedKg,
    decimal LastWeekLiftedKg,
    int Sends,
    GradeValue? HardestSend,
    int RunM,
    int HikeM,
    int ClimbM);

// The weeks in a row that reached your weekly target. This week joins the count once it reaches the
// target (IncludesThisWeek); until then it doesn't break the streak either, as there's still time.
// Best is your longest run ever. Past weeks are measured against today's target.
public record StreakSummary(int Weeks, bool IncludesThisWeek, int Best);

// Your latest weigh-in and your goal, for the body-weight tile
public record BodyWeightSummary(WeighInResponse? Latest, GoalResponse? Goal);

// The activity grid: every day with a session in the 52 weeks up to and including this one. From is
// a Monday, so the grid starts at the top of a column. Minutes adds up the sessions that have a
// length, and Untimed counts the ones added afterwards without one.
public record ActivitySummary(DateOnly From, DateOnly To, int Sessions, List<ActivityDay> Days);

public record ActivityDay(DateOnly Date, int Sessions, int Minutes, int Untimed);

// A grade and the grade system it's in, such as 7 in BUMP dots
public record GradeValue(GradeSystem System, string Grade);

// Your sends per grade over the last 90 days, in the grade system you sent the most in. Grades runs
// from the grade above your hardest send (the next one to get, at 0) down to your easiest send, the
// way the pyramid reads from the top. HardestFlash is the hardest problem you sent on the first go.
public record GradePyramid(GradeSystem System, int Days, List<GradeCount> Grades, GradeInfo HardestSend, string? HardestFlash);

public record GradeCount(string Grade, int Sends);

// A personal record, the same kind a session's own page shows. "type" says which kind it is, like a
// TypeScript union: a gym record is a set that beat your best of an exercise (60 kg × 5, up from
// 57.5 kg × 5), a bouldering record the first time you sent a grade (7 dots, up from 6).
// [JsonPolymorphic] writes "type": "gym" or "type": "bouldering" into each one's JSON.
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(GymRecord), "gym")]
[JsonDerivedType(typeof(BoulderingRecord), "bouldering")]
[JsonDerivedType(typeof(OnFootRecord), "onFoot")]
[JsonDerivedType(typeof(ActivityRecord), "activity")]
public abstract record PersonalRecord(int SessionId, DateTime StartedAt);

public record GymRecord(
    int SessionId,
    DateTime StartedAt,
    int ExerciseId,
    string Name,
    decimal WeightKg,
    int Reps,
    decimal PreviousWeightKg,
    int PreviousReps) : PersonalRecord(SessionId, StartedAt);

public record BoulderingRecord(
    int SessionId,
    DateTime StartedAt,
    GradeSystem GradeSystem,
    string Grade,
    string PreviousBest) : PersonalRecord(SessionId, StartedAt);

// A run's or hike's record: a fastest 1K, 5K or 10K (Value and Previous in seconds, lower is better), the
// longest run or hike (in metres) or the biggest climb (in metres up, hikes only: a run's climb isn't compared with a hike's, and runs set no climb record). Like the
// gym's, the first of each kind has nothing to beat, so it isn't a record. Sent in lists of their own
// (DashboardResponse.OnFootRecords, a session's OnFootRecords), so a version of the site from before runs
// never meets one in the records it already shows.
public record OnFootRecord(
    int SessionId,
    DateTime StartedAt,
    OnFootRecordKind Kind,
    int Value,
    int Previous) : PersonalRecord(SessionId, StartedAt);

// A swim's or ride's record: the longest so far, in metres. In a list of its own too
// (ActivityRecords), for the same reason.
public record ActivityRecord(
    int SessionId,
    DateTime StartedAt,
    ActivityRecordKind Kind,
    int Value,
    int Previous) : PersonalRecord(SessionId, StartedAt);

public enum ActivityRecordKind
{
    LongestSwim,
    LongestRide,
}

// In the order a session's records are listed. JSON sends them as "fastest1k", "longestRun" and so on.
public enum OnFootRecordKind
{
    Fastest1k,
    Fastest5k,
    Fastest10k,
    LongestRun,
    LongestHike,
    BiggestClimb,
}

public static class DashboardEndpoints
{
    // The grade pyramid covers the last 90 days
    private const int PyramidDays = 90;
    private const int RecordCount = 10;

    // A run added by hand has no route to time its fastest stretch, so it counts as a 5K (say) when its
    // distance is 5 km up to 5% over, timed by the whole run: a parkrun logged as 5.1 km still counts
    private const double WholeRunSlack = 1.05;
    private const int RecentCount = 5;

    // The rows the numbers are added up from: sessions, their done sets and their sends. A session row
    // carries its type, and a run's or hike's distance and climb (null for the others). Efforts are its
    // route's fastest 1 km, 5 km and 10 km in seconds (SessionRoute.BestEffortSeconds): null without a
    // route, empty when the route has no times. Sport is an activity's.
    public sealed record SessionRow(
        int Id, DateTime StartedAt, DateTime? EndedAt, SessionType Type, int? DistanceM, int? ElevationGainM, int[]? Efforts = null,
        Sport? Sport = null, SessionType? TrainedAs = null);

    public sealed record SetRow(
        int SessionId,
        DateTime StartedAt,
        int ExerciseId,
        string Name,
        Equipment Equipment,
        int ExercisePosition,
        int Position,
        decimal WeightKg,
        int Reps);

    public sealed record SendRow(int SessionId, DateTime StartedAt, GradeSystem System, string Grade, int Attempts, int Position);

    // All three for some sessions, as LoadRowsAsync loads them
    public sealed record HistoryRows(List<SessionRow> Sessions, List<SetRow> Sets, List<SendRow> Sends);

    public static IEndpointRouteBuilder MapDashboardEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dashboard", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            // The first visit also sets up your account (see TrackerSetup). The weekly target is
            // checked when it's saved; the clamp is only a guard, so the streak's count always stops.
            var settings = await TrackerSetup.EnsureAsync(db, userId);
            var target = Math.Clamp(settings.WeeklyTarget, 1, 14);
            var today = MalaysiaTime.Today();

            // What the numbers need from your whole history. The three lists come back in one record,
            // and the brackets unpack it into three variables, like [$a, $b, $c] = ... in PHP.
            var (sessions, sets, sends) = await LoadRowsAsync(db, db.TrainingSessions.Where(s => s.UserId == userId));
            // Every record you've set, newest first: the latest ten for the records tile, and how many each
            // recent session set, for its PR badge
            var records = Records(sessions, sets, sends).ToList();
            var onFootRecords = OnFootRecords(sessions).ToList();
            var activityRecords = ActivityRecords(sessions).ToList();
            var recordCounts = records.Concat(onFootRecords).Concat(activityRecords)
                .GroupBy(record => record.SessionId)
                .ToDictionary(group => group.Key, group => group.Count());

            var recentSessions = await SessionEndpoints.LoadFull(db)
                .Where(s => s.UserId == userId)
                .OrderByDescending(s => s.StartedAt)
                .ThenByDescending(s => s.Id)
                .Take(RecentCount)
                .ToListAsync();
            var outlines = await RouteOutlines.LoadOwnAsync(db, recentSessions);

            return Results.Ok(new DashboardResponse(
                today,
                ThisWeek(sessions, sets, sends, today, target),
                Streak(sessions, today, target),
                await WeightEndpoints.LoadSummaryAsync(db, userId),
                Activity(sessions, today),
                Pyramid(sends, today),
                records.Take(RecordCount).ToList(),
                recentSessions.Select(s => SessionEndpoints.ToListItem(s, recordCounts.GetValueOrDefault(s.Id), outlines.GetValueOrDefault(s.Id))).ToList(),
                // Worked out each time rather than stored: your first session hides the card by itself
                settings.WelcomeDismissedAt is null && sessions.Count == 0,
                settings.SetUpAt is not null,
                onFootRecords.Take(RecordCount).ToList(),
                activityRecords.Take(RecordCount).ToList(),
                settings.WhatsNewSeenOn,
                await IslandEndpoints.LoadAsync(db, userId, sessions)));
        }).RequireAuthorization();

        // Remembers the newest "What's new" you've seen, on every device: { "date": "2026-12-28" }. It only
        // moves forward, so a phone still showing an older version of the site can't bring old news back.
        app.MapPost("/api/dashboard/whats-new/seen", async (WhatsNewSeenRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var settings = await TrackerSetup.EnsureAsync(db, user.GetUserId());
            if (settings.WhatsNewSeenOn is null || settings.WhatsNewSeenOn < request.Date)
            {
                settings.WhatsNewSeenOn = request.Date;
                await db.SaveChangesAsync();
            }
            return Results.NoContent();
        }).RequireAuthorization();

        // Closes the welcome card for good, on every device. Sending it again changes nothing, so
        // the first time you closed it is the one kept (like updating a column only whereNull()).
        app.MapPost("/api/dashboard/welcome/dismiss", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var settings = await TrackerSetup.EnsureAsync(db, user.GetUserId());
            if (settings.WelcomeDismissedAt is null)
            {
                settings.WelcomeDismissedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }
            return Results.NoContent();
        }).RequireAuthorization();

        return app;
    }

    // Loads the rows the numbers are added up from, for some sessions: all of yours for the
    // dashboard, or the ones a viewer may see for the public page (see PublicTrackerEndpoints.cs).
    // A personal log holds a few hundred sessions and a few thousand sets, so the database sends them
    // in three small queries, and C# adds them up: like ->select([...])->get() and then collection
    // methods in Laravel.
    // The sets and sends only ever come from the sessions passed in. In SQL that's
    // "session_id IN (SELECT id FROM training_sessions WHERE ...)", like
    // ->whereIn('session_id', $sessions->select('id')) in Laravel.
    internal static async Task<HistoryRows> LoadRowsAsync(AppDbContext db, IQueryable<TrainingSession> sessions)
    {
        var sessionIds = sessions.Select(s => s.Id);

        var sessionRows = await LoadSessionRowsAsync(sessions);
        var sets = await db.SessionSets
            .Where(set => set.Done && sessionIds.Contains(set.SessionExercise.SessionId))
            .Select(set => new SetRow(
                set.SessionExercise.SessionId,
                set.SessionExercise.Session.StartedAt,
                set.SessionExercise.ExerciseId,
                set.SessionExercise.Exercise.Name,
                set.SessionExercise.Exercise.Equipment,
                set.SessionExercise.Position,
                set.Position,
                set.WeightKg,
                set.Reps))
            .ToListAsync();
        var sends = await db.SessionClimbs
            .Where(c => c.Sent && c.Session.GradeSystem != null && sessionIds.Contains(c.SessionId))
            .Select(c => new SendRow(
                c.SessionId,
                c.Session.StartedAt,
                c.Session.GradeSystem!.Value,
                c.Grade,
                c.Attempts,
                c.Position))
            .ToListAsync();

        return new HistoryRows(sessionRows, sets, sends);
    }

    // Only the session rows, for the run and hike records, which need nothing else. The route's efforts
    // come along in the same query (a LEFT JOIN, as s.Route can be missing).
    internal static Task<List<SessionRow>> LoadSessionRowsAsync(IQueryable<TrainingSession> sessions) =>
        sessions
            .Select(s => new SessionRow(
                s.Id,
                s.StartedAt,
                s.EndedAt,
                s.Type,
                s.DistanceM,
                s.ElevationGainM,
                s.Route != null ? s.Route.BestEffortSeconds : null,
                s.Sport,
                s.TrainedAs))
            .ToListAsync();

    private static WeekSummary ThisWeek(List<SessionRow> sessions, List<SetRow> sets, List<SendRow> sends, DateOnly today, int target)
    {
        var monday = MalaysiaTime.WeekOf(today);
        // The week in UTC, which is how the database stores times: from Monday's midnight in Malaysia
        // up to the next Monday's
        var start = MalaysiaTime.StartOf(monday);
        var end = MalaysiaTime.StartOf(monday.AddDays(7));
        var lastWeekStart = MalaysiaTime.StartOf(monday.AddDays(-7));

        var sessionsByDay = new int[7];
        var thisWeek = sessions.Where(s => s.StartedAt >= start && s.StartedAt < end).ToList();
        foreach (var session in thisWeek)
        {
            // DayNumber counts days from the year 1, so the difference is 0 for Monday ... 6 for Sunday
            sessionsByDay[MalaysiaTime.DateOf(session.StartedAt).DayNumber - monday.DayNumber]++;
        }

        var weekSends = sends.Where(s => s.StartedAt >= start && s.StartedAt < end).ToList();

        return new WeekSummary(
            ISOWeek.GetWeekOfYear(today.ToDateTime(TimeOnly.MinValue)),
            monday,
            monday.AddDays(6),
            sessionsByDay.Sum(),
            target,
            sessionsByDay.ToList(),
            LiftedKg(sets, start, end),
            LiftedKg(sets, lastWeekStart, start),
            weekSends.Count,
            HardestOf(weekSends),
            thisWeek.Where(s => s.Type == SessionType.Run).Sum(s => s.DistanceM ?? 0),
            thisWeek.Where(s => s.Type == SessionType.Hike).Sum(s => s.DistanceM ?? 0),
            thisWeek.Where(s => TrackerRules.HasDistance(s.Type)).Sum(s => s.ElevationGainM ?? 0));
    }

    // The gym volume of the sessions that started from one time up to another
    private static decimal LiftedKg(List<SetRow> sets, DateTime from, DateTime until) =>
        sets.Where(set => set.StartedAt >= from && set.StartedAt < until)
            .Sum(set => TrackerRules.Volume(set.WeightKg, set.Reps, set.Equipment));

    // The hardest of some sends, in the grade system with the most of them (if two have as many,
    // the one you climbed in last). Null when there are none.
    internal static GradeValue? HardestOf(List<SendRow> sends)
    {
        if (sends.Count == 0)
        {
            return null;
        }

        var system = sends
            .GroupBy(s => s.System)
            .OrderByDescending(group => group.Count())
            .ThenByDescending(group => group.Max(s => s.StartedAt))
            .First()
            .Key;
        var hardest = sends
            .Where(s => s.System == system)
            .MaxBy(s => Grading.Rank(system, s.Grade))!;
        return new GradeValue(system, hardest.Grade);
    }

    internal static StreakSummary Streak(List<SessionRow> sessions, DateOnly today, int target)
    {
        // How many sessions each week has, by the week's Monday
        var perWeek = sessions
            .GroupBy(s => MalaysiaTime.WeekOf(MalaysiaTime.DateOf(s.StartedAt)))
            .ToDictionary(week => week.Key, week => week.Count());
        bool Reached(DateOnly monday) => perWeek.GetValueOrDefault(monday) >= target;

        var thisWeek = MalaysiaTime.WeekOf(today);
        var includesThisWeek = Reached(thisWeek);

        // Count back from this week if it has reached the target already, otherwise from last week.
        // The weeks before your first session have none, so the count always stops.
        var weeks = 0;
        for (var monday = includesThisWeek ? thisWeek : thisWeek.AddDays(-7); Reached(monday); monday = monday.AddDays(-7))
        {
            weeks++;
        }

        // Your longest run, going week by week from your first session's week up to this one
        var best = 0;
        var run = 0;
        if (perWeek.Count > 0)
        {
            for (var monday = perWeek.Keys.Min(); monday <= thisWeek; monday = monday.AddDays(7))
            {
                run = Reached(monday) ? run + 1 : 0;
                best = Math.Max(best, run);
            }
        }

        return new StreakSummary(weeks, includesThisWeek, best);
    }

    internal static ActivitySummary Activity(List<SessionRow> sessions, DateOnly today)
    {
        // 52 weeks, ending with this one
        var from = MalaysiaTime.WeekOf(today).AddDays(-7 * 51);
        var start = MalaysiaTime.StartOf(from);
        var days = sessions
            .Where(s => s.StartedAt >= start)
            .GroupBy(s => MalaysiaTime.DateOf(s.StartedAt))
            .OrderBy(day => day.Key)
            .Select(day => new ActivityDay(
                day.Key,
                day.Count(),
                day.Sum(s => LengthInMinutes(s)),
                day.Count(s => s.EndedAt is null)))
            .ToList();
        return new ActivitySummary(from, today, days.Sum(day => day.Sessions), days);
    }

    // A session's length in whole minutes, rounded the way the site rounds it, or 0 when it was
    // added without an end time
    private static int LengthInMinutes(SessionRow session) =>
        session.EndedAt is DateTime ended
            ? (int)Math.Round((ended - session.StartedAt).TotalMinutes, MidpointRounding.AwayFromZero)
            : 0;

    internal static GradePyramid? Pyramid(List<SendRow> sends, DateOnly today)
    {
        var start = MalaysiaTime.StartOf(today.AddDays(1 - PyramidDays));
        var recentSends = sends.Where(s => s.StartedAt >= start).ToList();
        if (HardestOf(recentSends) is not GradeValue hardest)
        {
            return null;
        }

        var system = hardest.System;
        var grades = Grading.GradesOf(system);
        var inSystem = recentSends.Where(s => s.System == system).ToList();
        var counts = inSystem
            .GroupBy(s => s.Grade)
            .ToDictionary(grade => grade.Key, grade => grade.Count());

        // From the grade above your hardest send (unless that's the hardest grade there is) down to
        // your easiest send
        var top = Math.Min(Grading.Rank(system, hardest.Grade) + 1, grades.Count - 1);
        var bottom = Math.Max(0, inSystem.Min(s => Grading.Rank(system, s.Grade)));
        var rows = new List<GradeCount>();
        for (var rank = top; rank >= bottom; rank--)
        {
            rows.Add(new GradeCount(grades[rank], counts.GetValueOrDefault(grades[rank])));
        }

        var estimate = Grading.EstimateOf(system, hardest.Grade);
        var hardestFlash = inSystem
            .Where(s => s.Attempts == 1)
            .MaxBy(s => Grading.Rank(system, s.Grade))
            ?.Grade;

        return new GradePyramid(
            system,
            PyramidDays,
            rows,
            new GradeInfo(hardest.Grade, estimate?.V, estimate?.Font),
            hardestFlash);
    }

    // Every personal record in the sessions given (all of yours on the dashboard, the ones a viewer
    // may see on the public page), newest first. The same rules as a session's own page:
    // a gym session's best set of an exercise is a record when it beats your best from the sessions
    // before it, and a bouldering session's hardest send is one when it beats every send before it in
    // the same grade system. Here they're worked out for all the sessions at once, going through
    // them from the first and keeping the bests so far.
    internal static IEnumerable<PersonalRecord> Records(List<SessionRow> sessions, List<SetRow> sets, List<SendRow> sends)
    {
        var records = new List<PersonalRecord>();
        var setsBySession = sets.ToLookup(set => set.SessionId);
        var sendsBySession = sends.ToLookup(send => send.SessionId);

        // Your best set of each exercise so far, by exercise id, and your hardest send in each grade system
        var bestSets = new Dictionary<int, BestSet>();
        var hardestSends = new Dictionary<GradeSystem, string>();

        // Sessions that started at the same moment can't beat each other (as on a session's own page),
        // so the bests only change once all the sessions of a moment are done
        foreach (var moment in sessions.GroupBy(s => s.StartedAt).OrderBy(group => group.Key))
        {
            var newBestSets = new List<(int ExerciseId, BestSet Best)>();
            var newHardestSends = new List<(GradeSystem System, string Grade)>();

            foreach (var session in moment.OrderBy(s => s.Id))
            {
                // Each exercise's best set in the session: the heaviest, then the most reps (the first
                // one if two tie), against your best before it
                var exercises = setsBySession[session.Id]
                    .GroupBy(set => set.ExerciseId)
                    .OrderBy(exercise => exercise.First().ExercisePosition);
                foreach (var exercise in exercises)
                {
                    var best = exercise.OrderBy(set => set.Position).MaxBy(set => (set.WeightKg, set.Reps))!;
                    var earlierBest = bestSets.GetValueOrDefault(exercise.Key);
                    if (GymHistory.IsRecord(best.WeightKg, best.Reps, earlierBest))
                    {
                        records.Add(new GymRecord(
                            session.Id,
                            session.StartedAt,
                            exercise.Key,
                            best.Name,
                            best.WeightKg,
                            best.Reps,
                            earlierBest!.WeightKg,
                            earlierBest.Reps));
                    }
                    newBestSets.Add((exercise.Key, new BestSet(best.WeightKg, best.Reps, session.StartedAt)));
                }

                // The session's hardest send (the first one logged if two tie), against your hardest
                // before it in the same grade system
                var sessionSends = sendsBySession[session.Id].OrderBy(send => send.Position).ToList();
                if (sessionSends.Count > 0)
                {
                    var system = sessionSends[0].System;
                    var hardest = sessionSends.MaxBy(send => Grading.Rank(system, send.Grade))!;
                    if (hardestSends.TryGetValue(system, out var earlierHardest)
                        && Grading.Rank(system, hardest.Grade) > Grading.Rank(system, earlierHardest))
                    {
                        records.Add(new BoulderingRecord(session.Id, session.StartedAt, system, hardest.Grade, earlierHardest));
                    }
                    newHardestSends.Add((system, hardest.Grade));
                }
            }

            foreach (var (exerciseId, best) in newBestSets)
            {
                if (!bestSets.TryGetValue(exerciseId, out var current) || GymHistory.IsRecord(best.WeightKg, best.Reps, current))
                {
                    bestSets[exerciseId] = best;
                }
            }
            foreach (var (system, grade) in newHardestSends)
            {
                if (!hardestSends.TryGetValue(system, out var current) || Grading.Rank(system, grade) > Grading.Rank(system, current))
                {
                    hardestSends[system] = grade;
                }
            }
        }

        // Newest first. Records from the same session stay in the order you logged the exercises.
        return records.OrderByDescending(r => r.StartedAt).ThenByDescending(r => r.SessionId);
    }

    // Every run and hike record in the sessions given, newest first, the same way as Records above:
    // through the sessions from the first, keeping the best of each kind so far. Sessions of other kinds
    // are skipped.
    internal static IEnumerable<OnFootRecord> OnFootRecords(List<SessionRow> sessions)
    {
        var records = new List<OnFootRecord>();
        var bests = new Dictionary<OnFootRecordKind, int>();

        foreach (var moment in sessions.Where(s => TrackerRules.HasDistance(s.Type)).GroupBy(s => s.StartedAt).OrderBy(group => group.Key))
        {
            var newBests = new List<(OnFootRecordKind Kind, int Value)>();
            foreach (var session in moment.OrderBy(s => s.Id))
            {
                foreach (var (kind, value) in Marks(session))
                {
                    if (bests.TryGetValue(kind, out var earlier) && Beats(kind, value, earlier))
                    {
                        records.Add(new OnFootRecord(session.Id, session.StartedAt, kind, value, earlier));
                    }
                    newBests.Add((kind, value));
                }
            }
            foreach (var (kind, value) in newBests)
            {
                if (!bests.TryGetValue(kind, out var current) || Beats(kind, value, current))
                {
                    bests[kind] = value;
                }
            }
        }

        return records.OrderByDescending(r => r.StartedAt).ThenByDescending(r => r.SessionId).ThenBy(r => r.Kind);
    }

    // Every swim and ride record in the sessions given, newest first: each one longer than all of the same
    // sport before it. The first sets none, and sessions that started at the same moment can't beat each
    // other, as everywhere.
    internal static IEnumerable<ActivityRecord> ActivityRecords(List<SessionRow> sessions)
    {
        var records = new List<ActivityRecord>();
        foreach (var sport in sessions.Where(s => ActivityRules.HasRecords(s.Sport) && s.DistanceM > 0).GroupBy(s => s.Sport))
        {
            var kind = sport.Key == Sport.Swimming ? ActivityRecordKind.LongestSwim : ActivityRecordKind.LongestRide;
            int? longest = null;
            foreach (var moment in sport.GroupBy(s => s.StartedAt).OrderBy(group => group.Key))
            {
                records.AddRange(moment
                    .Where(s => s.DistanceM > longest)
                    .Select(s => new ActivityRecord(s.Id, s.StartedAt, kind, s.DistanceM!.Value, longest!.Value)));
                longest = Math.Max(longest ?? 0, moment.Max(s => s.DistanceM!.Value));
            }
        }
        return records.OrderByDescending(r => r.StartedAt).ThenByDescending(r => r.SessionId);
    }

    // What a run or hike put up for each kind of record, in the order they're listed
    private static IEnumerable<(OnFootRecordKind Kind, int Value)> Marks(SessionRow session)
    {
        if (session.Type == SessionType.Run)
        {
            OnFootRecordKind[] kinds = [OnFootRecordKind.Fastest1k, OnFootRecordKind.Fastest5k, OnFootRecordKind.Fastest10k];
            for (var i = 0; i < kinds.Length; i++)
            {
                if (FastestSeconds(session, i) is int seconds)
                {
                    yield return (kinds[i], seconds);
                }
            }
        }
        if (session.DistanceM is int distance && distance > 0)
        {
            yield return (session.Type == SessionType.Run ? OnFootRecordKind.LongestRun : OnFootRecordKind.LongestHike, distance);
        }
        // Only hikes: a road run's 20 m shouldn't be the bar a 400 m hike beats
        if (session.Type == SessionType.Hike && session.ElevationGainM is int climb && climb > 0)
        {
            yield return (OnFootRecordKind.BiggestClimb, climb);
        }
    }

    // A run's quickest time over SessionRoutes.EffortDistancesM[i]: from its route when the route has
    // times, otherwise the whole run's time when the run is about that long (see WholeRunSlack). Null
    // when it didn't cover the distance.
    private static int? FastestSeconds(SessionRow session, int i)
    {
        if (session.Efforts is { Length: > 0 } efforts)
        {
            return i < efforts.Length && efforts[i] > 0 ? efforts[i] : null;
        }
        var target = SessionRoutes.EffortDistancesM[i];
        if (session.DistanceM is int distance
            && distance >= target
            && distance <= target * WholeRunSlack
            && session.EndedAt is DateTime ended)
        {
            var seconds = (int)Math.Round((ended - session.StartedAt).TotalSeconds);
            return seconds > 0 ? seconds : null;
        }
        return null;
    }

    // Lower is better for a time, higher for a distance or a climb. A tie isn't a record.
    private static bool Beats(OnFootRecordKind kind, int value, int earlier) => kind switch
    {
        OnFootRecordKind.Fastest1k or OnFootRecordKind.Fastest5k or OnFootRecordKind.Fastest10k => value < earlier,
        _ => value > earlier,
    };
}
