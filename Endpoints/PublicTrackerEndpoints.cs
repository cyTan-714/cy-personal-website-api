using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// GET /api/public/tracker: the site owner's tracker page in one answer (the account in the
// Site:OwnerEmail setting, see Data/SiteOwner.cs). Anyone can call it, signed in or not, and each
// viewer gets the sessions they may see, by the one rule in SessionAccess.cs: visitors get the summary
// and public sessions, and members (signed in) the community ones too, all of them in full. Private
// sessions are left out for everyone, as if they didn't exist. "Public" in these names means the
// pages other people see, as opposed to your own dashboard.
//
// Viewer says which of the two views this is. Streak, Activity and Pyramid are worked out the way the
// dashboard does (see DashboardEndpoints.cs), but only from the sessions this viewer can see, and
// WeeklyTarget is the target the streak counts against. Activity.Sessions is how many of those
// sessions were in the last 52 weeks. HardestSend and Lifts are the personal records, and Feed is the
// newest sessions. All of it works for any account's log, not just the owner's, so profile pages for
// other members can use it later.
public record PublicTrackerResponse(
    DateOnly Today,
    Viewer Viewer,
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

// The sessions this viewer can see, newest first, a page at a time. HasMore says there are older ones:
// to get them, pass the last session's startedAt and id to GET /api/public/tracker/sessions as
// ?before= and &beforeId=.
public record PublicFeed(List<PublicSession> Sessions, bool HasMore);

// A session as the page shows it to this viewer. Each one has its totals, worked out the same way as
// in your own sessions list, except that ExerciseCount only counts the exercises with a ticked-off
// set. When the viewer may see it in full (a public session for anyone, a community or summary one for
// members), it also has what's in it: its exercises with their done sets, or its problems, and the
// records it set (Records for the gym, ClimbRecord for bouldering). A summary session shown to a
// visitor stops at the totals, so those are empty and null. The author's own notes and comments are never sent: this
// record has no field for them, so one can't slip out by accident. A run's or hike's DistanceM and
// ElevationGainM are totals too, so a summary shows them; they're null for the gym and bouldering.
// Shown in full, a run or hike also has its OnFootRecords, and its RouteOutline: the route with its
// author's privacy zones and hidden ends cut out, in pieces of [latitude, longitude], thinned to about
// 120 points (see RouteOutlines.cs). Null when there's no route, nothing is left to show, or the page
// doesn't load outlines (a place's page, which has no runs).
// An activity's Sport and OwnActivity (its name and icon) say what kind it is, so a summary has them too,
// and so does TrainedAs, what an "I trained today" says it was.
// NotesCount is how many notes other members left on it. Null when this viewer can't read them: a visitor,
// or anyone when its author switched notes off.
// Its Effort, Details and ActivityRecords only come with a session shown in full.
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
    ClimbRecordResponse? ClimbRecord,
    int KudosCount,
    bool GaveKudos,
    int? DistanceM,
    int? ElevationGainM,
    List<OnFootRecordResponse> OnFootRecords,
    List<List<double[]>>? RouteOutline,
    Sport? Sport,
    OwnActivityResponse? OwnActivity,
    Effort? Effort,
    ActivityDetails? Details,
    List<ActivityRecordResponse> ActivityRecords,
    SessionType? TrainedAs,
    int? NotesCount);

// An exercise in a session shown in full, with its done sets in order. For dumbbells, the weight of one.
public record PublicExercise(int ExerciseId, string Name, Equipment Equipment, List<SetValues> Sets);

// A problem in a session shown in full. A flash is a send on the first go.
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

        // The site owner's page. A signed-in member can add ?asVisitor=true to see it the way visitors
        // do, which is handy for checking what's public.
        publicRoutes.MapGet("/", async (
            ClaimsPrincipal user, AppDbContext db, UserManager<AppUser> users, IConfiguration config, bool? asVisitor) =>
        {
            // The site's owner. Null until Site:OwnerEmail is set, and the page answers 404.
            var ownerId = await SiteOwner.FindIdAsync(users, config);
            if (ownerId is null)
            {
                return Results.NotFound();
            }

            var viewer = SessionAccess.ViewerOf(user, asVisitor == true);
            return Results.Ok(await LoadPageAsync(db, ownerId, viewer, KudosEndpoints.GiverId(user, viewer)));
        });

        // Older sessions for the feed, newest first: the ones before the session with this startedAt
        // (?before=) and id (&beforeId=), 10 at a time unless ?limit= says otherwise. The same viewer,
        // and the same ?asVisitor=true, as the page itself.
        publicRoutes.MapGet("/sessions", async (
            ClaimsPrincipal user, AppDbContext db, UserManager<AppUser> users, IConfiguration config,
            DateTimeOffset? before, int? beforeId, int? limit, bool? asVisitor) =>
        {
            var ownerId = await SiteOwner.FindIdAsync(users, config);
            if (ownerId is null)
            {
                return Results.NotFound();
            }

            var viewer = SessionAccess.ViewerOf(user, asVisitor == true);
            return Results.Ok(await LoadOlderAsync(db, ownerId, viewer, KudosEndpoints.GiverId(user, viewer), before, beforeId, limit));
        });

        return app;
    }

    // One account's tracker page, as this viewer may see it: the owner's for now, any member's later
    internal static async Task<PublicTrackerResponse> LoadPageAsync(AppDbContext db, string userId, Viewer viewer, string? giverId)
    {
        var today = MalaysiaTime.Today();
        var target = await WeeklyTargetAsync(db, userId);
        var history = await DashboardEndpoints.LoadRowsAsync(db, VisibleSessions(db.TrainingSessions, userId, viewer));
        var records = RecordsBySession(history);

        return new PublicTrackerResponse(
            today,
            viewer,
            target,
            DashboardEndpoints.Streak(history.Sessions, today, target),
            DashboardEndpoints.Activity(history.Sessions, today),
            HardestSendEver(history.Sends),
            BestLifts(history.Sets),
            DashboardEndpoints.Pyramid(history.Sends, today),
            await LoadFeedAsync(db, userId, viewer, giverId, records, before: null, beforeId: null, take: PageSize));
    }

    // Older sessions for one account's page, as this viewer may see them: the ones before the cursor,
    // 10 at a time unless limit says otherwise. The owner's page and members' pages (MemberPageEndpoints)
    // both page this way, and a member's page can ask for only one kind of session.
    internal static async Task<PublicFeed> LoadOlderAsync(
        AppDbContext db, string userId, Viewer viewer, string? giverId, DateTimeOffset? before, int? beforeId, int? limit,
        SessionType? type = null, Sport? sport = null)
    {
        var take = Math.Clamp(limit ?? PageSize, 1, MaxPageSize);
        return await LoadFeedAsync(db, userId, viewer, giverId, await RecordsForAsync(db, userId, viewer), before?.UtcDateTime, beforeId, take, type, sport);
    }

    // The records each of one account's sessions set, by session id, worked out from only the sessions
    // this viewer can see (see RecordsBySession). The Community feed uses it for each author.
    internal static async Task<ILookup<int, PersonalRecord>> RecordsForAsync(AppDbContext db, string userId, Viewer viewer) =>
        RecordsBySession(await DashboardEndpoints.LoadRowsAsync(db, VisibleSessions(db.TrainingSessions, userId, viewer)));

    // One account's sessions this viewer may see (see SessionAccess.cs). Every query for the page
    // starts from here, so the numbers and the feed always agree on which sessions there are.
    private static IQueryable<TrainingSession> VisibleSessions(IQueryable<TrainingSession> sessions, string userId, Viewer viewer) =>
        sessions.Where(s => s.UserId == userId).VisibleTo(viewer);

    // The account's weekly target. An account that has never opened the tracker has no settings yet,
    // and a visitor shouldn't create them, so it's then the target a new account starts with. As on
    // the dashboard, it's kept between 1 and 14, so the streak's count always stops.
    private static async Task<int> WeeklyTargetAsync(AppDbContext db, string userId)
    {
        var target = await db.TrackerSettings
            .Where(s => s.UserId == userId)
            .Select(s => (int?)s.WeeklyTarget)
            .FirstOrDefaultAsync();
        return Math.Clamp(target ?? new TrackerSettings().WeeklyTarget, 1, 14);
    }

    // The records each session set, by session id, among the sessions this viewer can see: a gym
    // session's best sets that beat every earlier one, and a bouldering session's first send of a grade.
    // The dashboard's rules, but the sessions the viewer can't see don't count, so a "PR" never hints at
    // what's in one.
    private static ILookup<int, PersonalRecord> RecordsBySession(DashboardEndpoints.HistoryRows history) =>
        DashboardEndpoints.Records(history.Sessions, history.Sets, history.Sends)
            .Concat(DashboardEndpoints.OnFootRecords(history.Sessions))
            .Concat(DashboardEndpoints.ActivityRecords(history.Sessions))
            .ToLookup(record => record.SessionId);

    // The hardest grade ever sent in the sessions this viewer can see, in the grade system with the most
    // sends (the dashboard's choice), with its estimates and the first time it was sent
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

    // The best set of each record lift in the sessions this viewer can see: the heaviest, then the most
    // reps, the way GymHistory picks your best set. Oldest first, so when two tie, the first one (the
    // day the record was set) wins. A lift with no sets the viewer can see is left out.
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

    // A page of the feed: the sessions this viewer can see, newest first, older than the cursor when
    // there is one (see NewestBefore in SessionQueries.cs)
    private static async Task<PublicFeed> LoadFeedAsync(
        AppDbContext db, string userId, Viewer viewer, string? giverId, ILookup<int, PersonalRecord> records,
        DateTime? before, int? beforeId, int take, SessionType? type = null, Sport? sport = null)
    {
        var sessions = await VisibleSessions(SessionEndpoints.LoadFull(db), userId, viewer)
            .OfKind(type, sport)
            .NewestBefore(before, beforeId)
            // One more than a page, to find out whether there are older ones, as Laravel's
            // simplePaginate() does
            .Take(take + 1)
            .ToListAsync();

        var page = sessions.Take(take).ToList();
        var kudos = await KudosEndpoints.SummariesAsync(db, page.Select(s => s.Id), giverId);
        var outlines = await RouteOutlines.LoadAsync(db, page, viewer);
        var notes = await NoteEndpoints.CountsAsync(db, page, viewer);
        return new PublicFeed(
            page.Select(s => ToPublicSession(
                s, viewer, records[s.Id], kudos.GetValueOrDefault(s.Id, KudosSummary.None), outlines.GetValueOrDefault(s.Id),
                notes.TryGetValue(s.Id, out var count) ? count : null)).ToList(),
            HasMore: sessions.Count > take);
    }

    // One session as other people see it, for the tracker's feed and a place's page. Shown in full (see
    // SessionAccess.InFull), it has its exercises and done sets or its problems, and its records;
    // otherwise it stops at its totals. Nothing here reads a note or a comment. The outline comes from
    // RouteOutlines.LoadAsync, which only gives one for a session shown in full; it's checked again here.
    internal static PublicSession ToPublicSession(
        TrainingSession session, Viewer viewer, IEnumerable<PersonalRecord> records, KudosSummary kudos,
        List<List<double[]>>? outline = null, int? notesCount = null)
    {
        // The totals, the same as in your own sessions list
        var totals = SessionEndpoints.ToListItem(session, records.Count());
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
        var inFull = SessionAccess.InFull(session.Visibility, viewer);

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
                : null,
            KudosCount: kudos.Count,
            GaveKudos: kudos.Gave,
            totals.DistanceM,
            totals.ElevationGainM,
            OnFootRecords: inFull
                ? records.OfType<OnFootRecord>().OrderBy(r => r.Kind).Select(SessionEndpoints.ToOnFootResponse).ToList()
                : [],
            RouteOutline: inFull ? outline : null,
            totals.Sport,
            totals.OwnActivity,
            Effort: inFull ? totals.Effort : null,
            Details: inFull ? totals.Details : null,
            ActivityRecords: inFull
                ? records.OfType<ActivityRecord>().Select(SessionEndpoints.ToActivityRecordResponse).ToList()
                : [],
            totals.TrainedAs,
            NotesCount: viewer == Viewer.Member ? notesCount : null);
    }
}
