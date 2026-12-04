using CyPersonalWebsite.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// GET /api/public/tracker: the public tracker page in one answer. Anyone can call it, signed in or
// not, and everyone gets the same answer. It shows one account, the one whose email is in the
// Tracker:OwnerEmail setting (see the README), and only the sessions it has shared: the summary and
// public ones. Private sessions are left out of everything here, as if they didn't exist.
//
// Streak, Activity and Pyramid are worked out the way the dashboard does (see DashboardEndpoints.cs),
// but from the shared sessions alone, and WeeklyTarget is the target the streak counts against.
// Activity.Sessions is how many sessions were shared in the last 52 weeks. HardestSend and Lifts are
// the personal records, and Feed is the newest shared sessions.
public record PublicTrackerResponse(
    DateOnly Today,
    int WeeklyTarget,
    StreakSummary Streak,
    ActivitySummary Activity,
    PublicSend? HardestSend,
    List<PublicLift> Lifts,
    GradePyramid? Pyramid,
    PublicFeed Feed);

// The hardest grade ever sent, in the grade system with the most sends, and when it was first sent.
// For BUMP's dots it comes with Gear Loop's rough V and Font estimates; for the other systems they're null.
public record PublicSend(GradeSystem System, string Grade, string? ApproxV, string? ApproxFont, DateTime FirstSentAt);

// The best set of one of the record lifts: the heaviest, then the most reps. DoneAt is when the
// session it was first done in started.
public record PublicLift(int ExerciseId, string Name, decimal WeightKg, int Reps, DateTime DoneAt);

// Shared sessions, newest first, a page at a time. HasMore says there are older ones: to get them,
// pass the last session's startedAt and id to GET /api/public/tracker/sessions as ?before= and &beforeId=.
public record PublicFeed(List<PublicSession> Sessions, bool HasMore);

// A shared session as the public page shows it. Each one has its totals, worked out the same way as
// in your own sessions list, except that ExerciseCount only counts the exercises with a ticked-off
// set. A public session also has what's in it: its exercises with their done sets, or its problems,
// and the records it set (Records for the gym, ClimbRecord for bouldering). A summary session stops
// at the totals, so for one of those they're empty and null. Notes and comments are never sent: this
// record has no field for them, so one can't slip out by accident.
public record PublicSession(
    int Id,
    SessionType Type,
    string Title,
    DateTime StartedAt,
    DateTime? EndedAt,
    Visibility Visibility,
    int ExerciseCount,
    int SetsDone,
    decimal VolumeKg,
    PlaceSummary? Place,
    GradeSystem? GradeSystem,
    int ClimbCount,
    int Sends,
    int Flashes,
    string? HardestSend,
    List<PublicExercise> Exercises,
    List<RecordResponse> Records,
    List<PublicClimb> Climbs,
    ClimbRecordResponse? ClimbRecord);

// An exercise in a public session, with its done sets in order. For dumbbells, the weight of one.
public record PublicExercise(int ExerciseId, string Name, Equipment Equipment, List<SetValues> Sets);

// A problem in a public session. A flash is a send on the first go.
public record PublicClimb(string Grade, int Attempts, bool Sent, bool IsFlash, HoldColour? HoldColour);

public static class PublicTrackerEndpoints
{
    // Sessions per page of the feed, unless ?limit= asks for another number, up to MaxPageSize
    private const int PageSize = 10;
    private const int MaxPageSize = 30;

    // The lifts the public page shows records for, in this order: bench press, squat and deadlift.
    // The ids are the built-in exercises' (Data/StarterExercises.cs), which never change.
    private static readonly int[] RecordLifts = [1, 25, 12];

    public static IEndpointRouteBuilder MapPublicTrackerEndpoints(this IEndpointRouteBuilder app)
    {
        // No RequireAuthorization(): these answer everyone
        var publicRoutes = app.MapGroup("/api/public/tracker");

        publicRoutes.MapGet("/", async (AppDbContext db, UserManager<AppUser> users, IConfiguration config) =>
        {
            var ownerId = await FindOwnerIdAsync(users, config);
            if (ownerId is null)
            {
                return Results.NotFound();
            }

            var today = MalaysiaTime.Today();
            var target = await WeeklyTargetAsync(db, ownerId);
            var history = await DashboardEndpoints.LoadRowsAsync(db, SharedBy(db.TrainingSessions, ownerId));
            var records = RecordsBySession(history);

            return Results.Ok(new PublicTrackerResponse(
                today,
                target,
                DashboardEndpoints.Streak(history.Sessions, today, target),
                DashboardEndpoints.Activity(history.Sessions, today),
                HardestSendEver(history.Sends),
                BestLifts(history.Sets),
                DashboardEndpoints.Pyramid(history.Sends, today),
                await LoadFeedAsync(db, ownerId, records, before: null, beforeId: null, take: PageSize)));
        });

        // Older shared sessions for the feed, newest first: the ones before the session with this
        // startedAt (?before=) and id (&beforeId=), 10 at a time unless ?limit= says otherwise
        publicRoutes.MapGet("/sessions", async (
            AppDbContext db, UserManager<AppUser> users, IConfiguration config, DateTimeOffset? before, int? beforeId, int? limit) =>
        {
            var ownerId = await FindOwnerIdAsync(users, config);
            if (ownerId is null)
            {
                return Results.NotFound();
            }

            var history = await DashboardEndpoints.LoadRowsAsync(db, SharedBy(db.TrainingSessions, ownerId));
            var take = Math.Clamp(limit ?? PageSize, 1, MaxPageSize);
            return Results.Ok(await LoadFeedAsync(db, ownerId, RecordsBySession(history), before?.UtcDateTime, beforeId, take));
        });

        return app;
    }

    // The account the public page shows: the one with the email in the Tracker:OwnerEmail setting,
    // read like config('tracker.owner_email') in Laravel. Null when the setting is empty or no account
    // has that email, and the page then answers 404.
    internal static async Task<string?> FindOwnerIdAsync(UserManager<AppUser> users, IConfiguration config)
    {
        var email = config["Tracker:OwnerEmail"];
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        var owner = await users.FindByEmailAsync(email.Trim());
        return owner?.Id;
    }

    // The owner's sessions the public page may use: summary and public ones, never private. Every
    // query for the public page starts from here, like a Laravel query scope. Both choices are named,
    // rather than "anything but private", so a kind of visibility added later stays off the page
    // until it's added here on purpose.
    internal static IQueryable<TrainingSession> SharedBy(IQueryable<TrainingSession> sessions, string ownerId) =>
        sessions.Where(s => s.UserId == ownerId
            && (s.Visibility == Visibility.Summary || s.Visibility == Visibility.Public));

    // The owner's weekly target. An account that has never opened the tracker has no settings yet,
    // and a visitor shouldn't create them, so it's then the target a new account starts with. As on
    // the dashboard, it's kept between 1 and 14, so the streak's count always stops.
    private static async Task<int> WeeklyTargetAsync(AppDbContext db, string ownerId)
    {
        var target = await db.TrackerSettings
            .Where(s => s.UserId == ownerId)
            .Select(s => (int?)s.WeeklyTarget)
            .FirstOrDefaultAsync();
        return Math.Clamp(target ?? new TrackerSettings().WeeklyTarget, 1, 14);
    }

    // The records each shared session set, by session id: a gym session's best sets that beat every
    // earlier shared session, and a bouldering session's first send of a grade. The dashboard's rules,
    // but private sessions don't count, so a "PR" on the public page never hints at what's in one.
    private static ILookup<int, PersonalRecord> RecordsBySession(DashboardEndpoints.HistoryRows history) =>
        DashboardEndpoints.Records(history.Sessions, history.Sets, history.Sends).ToLookup(record => record.SessionId);

    // The hardest grade ever sent in the shared sessions, in the grade system with the most sends (the
    // dashboard's choice), with its estimates and the first time it was sent
    private static PublicSend? HardestSendEver(List<DashboardEndpoints.SendRow> sends)
    {
        if (DashboardEndpoints.HardestOf(sends) is not GradeValue hardest)
        {
            return null;
        }

        var estimate = Grading.EstimateOf(hardest.System, hardest.Grade);
        var firstSentAt = sends
            .Where(s => s.System == hardest.System && s.Grade == hardest.Grade)
            .Min(s => s.StartedAt);
        return new PublicSend(hardest.System, hardest.Grade, estimate?.V, estimate?.Font, firstSentAt);
    }

    // The best set of each record lift in the shared sessions: the heaviest, then the most reps, the
    // way GymHistory picks your best set. Oldest first, so when two tie, the first one (the day the
    // record was set) wins. A lift that was never shared is left out.
    private static List<PublicLift> BestLifts(List<DashboardEndpoints.SetRow> sets)
    {
        var lifts = new List<PublicLift>();
        foreach (var exerciseId in RecordLifts)
        {
            var best = sets
                .Where(set => set.ExerciseId == exerciseId)
                .OrderBy(set => set.StartedAt)
                .ThenBy(set => set.SessionId)
                .ThenBy(set => set.ExercisePosition)
                .ThenBy(set => set.Position)
                .MaxBy(set => (set.WeightKg, set.Reps));
            if (best is not null)
            {
                lifts.Add(new PublicLift(best.ExerciseId, best.Name, best.WeightKg, best.Reps, best.StartedAt));
            }
        }
        return lifts;
    }

    // A page of the feed: shared sessions, newest first, older than the cursor when there is one.
    // Like Laravel's cursorPaginate(), it pages by the columns the list is sorted by: the start time,
    // then the id. Unlike ?page=2, a session shared in the meantime doesn't shift the pages, so none
    // shows up twice, and the id tells apart sessions that started at the same moment, so none is skipped.
    private static async Task<PublicFeed> LoadFeedAsync(
        AppDbContext db, string ownerId, ILookup<int, PersonalRecord> records, DateTime? before, int? beforeId, int take)
    {
        var sessions = await SharedBy(SessionEndpoints.LoadFull(db), ownerId)
            .Where(s => before == null
                || s.StartedAt < before
                || (s.StartedAt == before && beforeId != null && s.Id < beforeId))
            .OrderByDescending(s => s.StartedAt)
            .ThenByDescending(s => s.Id)
            // One more than a page, to find out whether there are older ones, as Laravel's
            // simplePaginate() does
            .Take(take + 1)
            .ToListAsync();

        return new PublicFeed(
            sessions.Take(take).Select(s => ToPublicSession(s, records[s.Id])).ToList(),
            HasMore: sessions.Count > take);
    }

    // One shared session for the feed. A summary session stops at its totals; a public one adds its
    // exercises and done sets or its problems, and its records. Nothing here reads a note or a comment.
    private static PublicSession ToPublicSession(TrainingSession session, IEnumerable<PersonalRecord> records)
    {
        // The totals, the same as in your own sessions list
        var totals = SessionEndpoints.ToListItem(session);
        // The exercises you did: the ones with a ticked-off set, each with only those sets
        var exercises = session.Exercises
            .OrderBy(item => item.Position)
            .Select(item => new PublicExercise(
                item.ExerciseId,
                item.Exercise.Name,
                item.Exercise.Equipment,
                item.Sets
                    .Where(set => set.Done)
                    .OrderBy(set => set.Position)
                    .Select(set => new SetValues(set.WeightKg, set.Reps))
                    .ToList()))
            .Where(exercise => exercise.Sets.Count > 0)
            .ToList();
        var inFull = session.Visibility == Visibility.Public;

        return new PublicSession(
            totals.Id,
            totals.Type,
            totals.Title,
            totals.StartedAt,
            totals.EndedAt,
            totals.Visibility,
            ExerciseCount: exercises.Count,
            totals.SetsDone,
            totals.VolumeKg,
            totals.Place,
            totals.GradeSystem,
            totals.ClimbCount,
            totals.Sends,
            totals.Flashes,
            totals.HardestSend,
            Exercises: inFull ? exercises : [],
            Records: inFull
                ? records.OfType<GymRecord>()
                    .Select(r => new RecordResponse(r.ExerciseId, r.Name, r.WeightKg, r.Reps, r.PreviousWeightKg, r.PreviousReps))
                    .ToList()
                : [],
            Climbs: inFull
                ? session.Climbs
                    .OrderBy(c => c.Position)
                    .Select(c => new PublicClimb(c.Grade, c.Attempts, c.Sent, IsFlash: c.Sent && c.Attempts == 1, c.HoldColour))
                    .ToList()
                : [],
            ClimbRecord: inFull
                ? records.OfType<BoulderingRecord>().Select(r => new ClimbRecordResponse(r.Grade, r.PreviousBest)).FirstOrDefault()
                : null);
    }
}
