using System.Globalization;
using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// A session, as the phone sends it: when you tap Finish after logging it live, or when you
// save one you're adding afterwards with a past date and time. Both are saved the same way.
// The times can be in any time zone (the phone sends UTC); they're saved in UTC.
// EndedAt can be left out for a session added afterwards, when you don't remember how long it took.
//
// Type says which kind it is, and is "gym" when left out. A gym session has Exercises. A bouldering
// session has a PlaceId, Climbs, and the GradeSystem the climbs are graded in (left out, it's the
// place's own). A run or a hike has DistanceM (in metres), an EndedAt (how long it took), and
// ElevationGainM if you know how much it climbed. A run or hike imported from a GPX file also has its
// Route: every point as [latitude, longitude, height in metres, seconds since the start], with height
// and seconds null when the file has none. Then the API works out the distance and climb from the route
// itself, and those replace the ones sent.
// An activity (another sport) has its Sport, an EndedAt, that sport's Details and, if you said, an Effort.
// A swim, a ride or an activity of your own can have a DistanceM, and a ride an ElevationGainM. When Sport
// is "other", OwnActivityId says which of your own activities it is (see ActivityRules.cs). The new fields come last and can be left out, so the site's
// older code, which never sends them, keeps working.
public record SaveSessionRequest(
    Guid ClientId,
    int? WorkoutId,
    string Title,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    Visibility Visibility,
    string? Note,
    List<SessionExerciseRequest>? Exercises,
    SessionType Type,
    int? PlaceId,
    GradeSystem? GradeSystem,
    List<SessionClimbRequest>? Climbs,
    int? DistanceM = null,
    int? ElevationGainM = null,
    List<double?[]>? Route = null,
    Sport? Sport = null,
    int? OwnActivityId = null,
    Effort? Effort = null,
    ActivityDetails? Details = null);

public record SessionExerciseRequest(int ExerciseId, string? Note, List<SessionSetRequest> Sets);

// For dumbbells, WeightKg is the weight of one dumbbell
public record SessionSetRequest(decimal WeightKg, int Reps, bool Done);

// One boulder problem: its grade in the session's grade system ("6", "V4", "6A+"), how many goes
// it took, whether you sent it, and the colour of its holds (optional)
public record SessionClimbRequest(string Grade, int Attempts, bool Sent, HoldColour? HoldColour, string? Note);

// What the site sends to change a saved session: the same as saving it, without the clientId, the
// workout, the type and the sport, which can't change. The exercises and sets, or the climbs, replace the
// old ones, and so do a run's or hike's distance and climb, and an activity's effort and details.
public record EditSessionRequest(
    string Title,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    Visibility Visibility,
    string? Note,
    List<SessionExerciseRequest>? Exercises,
    int? PlaceId,
    GradeSystem? GradeSystem,
    List<SessionClimbRequest>? Climbs,
    int? DistanceM = null,
    int? ElevationGainM = null,
    int? OwnActivityId = null,
    Effort? Effort = null,
    ActivityDetails? Details = null);

// A kind of session you've logged and how many of it, for History's filter: one for each type, and for
// activities one for each sport (your own activities together, as "other"). An "I trained today" counts as
// what it says it was; "trained" is only the ones that don't say.
public record SessionKind(SessionType Type, Sport? Sport, int Count);

public record VisibilityRequest(Visibility Visibility);

// What the site sends to comment on one of your sessions
public record CommentRequest(string Text);

// Where a bouldering session was, enough for a list or a link to the place
public record PlaceSummary(int Id, string Slug, string Name, string? Branch);

// A session in a list: its totals, without the sets or problems. For the gym, VolumeKg is
// weight × reps over the done sets, with dumbbells counted twice. For bouldering, Sends counts the
// problems you sent, Flashes the ones sent on the first go, and HardestSend is the hardest grade
// you sent (null if none). RecordCount is how many personal records the session set, by the same rules
// as its own page: one for each exercise whose best set beat your best from earlier sessions, or one
// for a bouldering session's first send of a new hardest grade. It's last, and new: the site's older
// code just doesn't read it. DistanceM and ElevationGainM are a run's or hike's, and null for the others.
// RouteOutline is a run's or hike's whole route as one piece of [latitude, longitude], thinned to about
// 60 points for the small picture in your lists (null without a route, and on other people's pages,
// which send PublicSession.RouteOutline, cut by your privacy zones, instead).
// Sport, OwnActivity (its name and icon, when Sport is "other"), Effort and Details are an activity's, and
// null for the others. A swim or ride with a distance has its DistanceM, like a run. TrainedAs is what an
// "I trained today" says it was (null when it doesn't); for "activity", Sport and OwnActivity say which.
// Match is only there when you searched (see SessionSearch.cs): why this session was found, or null when
// its title already says so.
public record SessionListItem(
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
    int RecordCount,
    int? DistanceM,
    int? ElevationGainM,
    List<List<double[]>>? RouteOutline = null,
    Sport? Sport = null,
    OwnActivityResponse? OwnActivity = null,
    Effort? Effort = null,
    ActivityDetails? Details = null,
    SessionType? TrainedAs = null,
    SessionMatch? Match = null);

// A session with everything in it. Records lists the exercises where you beat your best set
// from earlier sessions, and IsRecord marks the set that did it. For bouldering, ClimbRecord is
// set when the hardest problem you sent beats every send from your earlier sessions in the same
// grade system ("First 7 dots"). Comments are oldest first. Kudos lists who gave this session kudos,
// oldest first, by display name and handle (see KudosEndpoints.cs). DistanceM and ElevationGainM are a
// run's or hike's, and null for the others. HasRoute says a run or hike has a route to show on a map
// (GET /api/sessions/{id}/route). OnFootRecords are the run and hike records it set, compared with the
// sessions before it (see DashboardEndpoints.OnFootRecords), and empty for the others. Sport to Details
// are an activity's and TrainedAs an "I trained today"'s, as in SessionListItem, and ActivityRecords are the
// records a swim or ride set.
public record SessionResponse(
    int Id,
    Guid ClientId,
    SessionType Type,
    int? WorkoutId,
    string Title,
    DateTime StartedAt,
    DateTime? EndedAt,
    Visibility Visibility,
    string? Note,
    int SetsDone,
    decimal VolumeKg,
    List<SessionExerciseResponse> Exercises,
    List<RecordResponse> Records,
    PlaceSummary? Place,
    GradeSystem? GradeSystem,
    List<SessionClimbResponse> Climbs,
    int Sends,
    int Flashes,
    string? HardestSend,
    ClimbRecordResponse? ClimbRecord,
    List<CommentResponse> Comments,
    List<KudosGiver> Kudos,
    int? DistanceM,
    int? ElevationGainM,
    bool HasRoute,
    List<OnFootRecordResponse> OnFootRecords,
    Sport? Sport,
    OwnActivityResponse? OwnActivity,
    Effort? Effort,
    ActivityDetails? Details,
    List<ActivityRecordResponse> ActivityRecords,
    SessionType? TrainedAs);

// One run or hike record, on the session that set it: what kind, the new best and the one it beat (in
// seconds for a fastest 1K, 5K or 10K, metres for the others)
public record OnFootRecordResponse(OnFootRecordKind Kind, int Value, int Previous);

// One swim or ride record, on the session that set it: the new longest and the one it beat, in metres
public record ActivityRecordResponse(ActivityRecordKind Kind, int Value, int Previous);

// A run's or hike's route, for its map. Points are the thinned line, each [latitude, longitude, height
// in metres, seconds since the start], with height and seconds null when the file had none. Splits are
// worked out from every point the site sent (SentPoints of them), before thinning.
public record RouteResponse(List<double?[]> Points, List<SplitResponse> Splits, int SentPoints);

// One kilometre of a route: 1000 m, or less for the part after the last whole kilometre. Seconds is how
// long it took (null when the route has no times) and ClimbM how far it went up.
public record SplitResponse(int DistanceM, int? Seconds, int ClimbM);

// A route as other people see it: what's left after your privacy zones and hidden ends are cut out, in
// pieces of [latitude, longitude] (see Data/RoutePrivacy.cs). No pieces means nothing is shown.
public record RouteForOthersResponse(List<List<double[]>> Pieces);

public record SessionExerciseResponse(int ExerciseId, string Name, Equipment Equipment, string? Note, List<SessionSetResponse> Sets);

public record SessionSetResponse(decimal WeightKg, int Reps, bool Done, bool IsRecord);

public record RecordResponse(int ExerciseId, string Name, decimal WeightKg, int Reps, decimal PreviousWeightKg, int PreviousReps);

// A problem as the API sends it. A flash is a send on the first go.
public record SessionClimbResponse(string Grade, int Attempts, bool Sent, bool IsFlash, HoldColour? HoldColour, string? Note);

// The grade you sent for the first time, and your hardest send before it
public record ClimbRecordResponse(string Grade, string PreviousBest);

public record CommentResponse(int Id, string Text, DateTime CreatedAt);

public static class SessionEndpoints
{
    public static IEndpointRouteBuilder MapSessionEndpoints(this IEndpointRouteBuilder app)
    {
        var sessionRoutes = app.MapGroup("/api/sessions").RequireAuthorization();

        // Your sessions, newest first, 20 at a time: every kind, or only one with ?type=gym,
        // ?type=bouldering, ?type=run, ?type=hike, ?type=activity or ?type=trained, or only one sport with
        // ?sport=badminton and so on. For the next page, pass the last one's startedAt and id as ?before= and
        // &beforeId=, so sessions that started at the same moment are never skipped. ?before= on its
        // own still works the way it did, so the site keeps working while it moves to beforeId. ?before= with
        // the first moment of January also jumps to December.
        // ?q=bench only gives the sessions with that word (see SessionSearch.cs), each with why it matched.
        sessionRoutes.MapGet("/", async (
            ClaimsPrincipal user, AppDbContext db, string? type, string? sport, string? q, string[]? name,
            DateTimeOffset? before, int? beforeId, int? limit) =>
        {
            var errors = ReadFilter(type, sport, q, name, out var sessionType, out var onlySport, out var search);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var userId = user.GetUserId();
            var take = Math.Clamp(limit ?? 20, 1, 50);
            var sessions = await LoadFull(db)
                .Where(s => s.UserId == userId)
                .OfKind(sessionType, onlySport)
                .Matching(search)
                .NewestBefore(before?.UtcDateTime, beforeId)
                .Take(take)
                .ToListAsync();

            // The records each one set. The list is newest first, so the first session is the newest on
            // this page: only your history up to it counts, as later sessions can't change an earlier
            // one's records.
            var recordCounts = await RecordCountsAsync(db, userId, sessions.FirstOrDefault()?.StartedAt);
            var outlines = await RouteOutlines.LoadOwnAsync(db, sessions);
            var items = sessions.Select(s => ToListItem(s, recordCounts.GetValueOrDefault(s.Id), outlines.GetValueOrDefault(s.Id)));
            if (search is null)
            {
                return Results.Ok(items.ToList());
            }

            // Your comments on this page's sessions, as the word may only be in one of those
            var ids = sessions.Select(s => s.Id).ToList();
            var comments = (await db.SessionComments
                    .Where(c => ids.Contains(c.SessionId) && c.UserId == userId)
                    .OrderBy(c => c.Id)
                    .Select(c => new { c.SessionId, c.Text })
                    .ToListAsync())
                .ToLookup(c => c.SessionId, c => c.Text);
            return Results.Ok(items
                .Zip(sessions, (item, session) => item with { Match = search.MatchOf(session, comments[session.Id]) })
                .ToList());
        });

        // How many sessions each month has, newest month first, for "Go to a month": [{ "month": "2026-12",
        // "count": 11 }]. It takes the same filters and search as the list, so their sum is how many sessions
        // a search found. Months are Malaysian ones, or where you are with ?zone=Asia/Tokyo, like the
        // headings in History.
        sessionRoutes.MapGet("/months", async (
            ClaimsPrincipal user, AppDbContext db, string? type, string? sport, string? q, string[]? name, string? zone) =>
        {
            var errors = ReadFilter(type, sport, q, name, out var sessionType, out var onlySport, out var search);
            var timeZone = MalaysiaTime.Zone;
            if (!string.IsNullOrWhiteSpace(zone) && !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out timeZone))
            {
                errors["zone"] = ["Use a time zone's name, such as Asia/Kuala_Lumpur, or leave zone out."];
            }
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var userId = user.GetUserId();
            var started = await db.TrainingSessions
                .Where(s => s.UserId == userId)
                .OfKind(sessionType, onlySport)
                .Matching(search)
                .Select(s => s.StartedAt)
                .ToListAsync();
            // Grouped here rather than in SQL, so the time zones are the same ones the rest of the API uses
            return Results.Ok(started
                .GroupBy(utc => TimeZoneInfo.ConvertTimeFromUtc(utc, timeZone!).ToString("yyyy-MM", CultureInfo.InvariantCulture))
                .OrderByDescending(month => month.Key, StringComparer.Ordinal)
                .Select(month => new MonthCount(month.Key, month.Count()))
                .ToList());
        });

        // The kinds of session you've logged, the most logged first, so History's filter only offers those:
        // [{ "type": "gym", "sport": null, "count": 42 }, { "type": "activity", "sport": "yoga", "count": 6 }]
        sessionRoutes.MapGet("/kinds", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var kinds = await db.TrainingSessions
                .Where(s => s.UserId == userId)
                .GroupBy(s => new { Type = s.TrainedAs ?? s.Type, s.Sport })
                .Select(group => new { group.Key.Type, group.Key.Sport, Count = group.Count() })
                .ToListAsync();
            return Results.Ok(kinds
                .OrderByDescending(kind => kind.Count)
                .ThenBy(kind => kind.Type)
                .ThenBy(kind => kind.Sport)
                .Select(kind => new SessionKind(kind.Type, kind.Sport, kind.Count))
                .ToList());
        });

        sessionRoutes.MapGet("/{id:int}", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var session = await LoadResponseAsync(db, user.GetUserId(), id);
            return session is null ? Results.NotFound() : Results.Ok(session);
        });

        // One of your runs or hikes' route, for its map, with its km splits. 404 when it isn't yours or
        // has no route. Only for you: other people get it cut by your privacy zones (the endpoint below).
        sessionRoutes.MapGet("/{id:int}/route", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            // The route and the session's distance, in one query: EF joins the two tables because the
            // projection reaches through s.Route (like ->with('route') limited to these columns)
            var found = await db.TrainingSessions
                .AsNoTracking()
                .Where(s => s.Id == id && s.UserId == userId && s.Route != null)
                .Select(s => new { s.Route, s.DistanceM })
                .FirstOrDefaultAsync();
            return found?.Route is null
                ? Results.NotFound()
                : Results.Ok(ToRouteResponse(found.Route, found.DistanceM ?? 0));
        });

        // The same route as everyone else sees it, so you can check your zones before sharing. Worked
        // out now, from your zones as they are today, like every route sent to someone else.
        sessionRoutes.MapGet("/{id:int}/route/others", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var route = await db.TrainingSessions
                .AsNoTracking()
                .Where(s => s.Id == id && s.UserId == userId)
                .Select(s => s.Route)
                .FirstOrDefaultAsync();
            if (route is null)
            {
                return Results.NotFound();
            }
            var rules = await RoutePrivacy.LoadAsync(db, userId);
            return Results.Ok(new RouteForOthersResponse(RoutePrivacy.ForOthers(route, rules)));
        });

        // Save a session, live or added afterwards. The answer includes any records it set,
        // compared with the sessions before it, so a past session gets the right records too.
        sessionRoutes.MapPost("/", async (SaveSessionRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();

            // Saved already? The phone keeps sending until it gets an answer, so this can be a
            // repeat. Then the answer is 200 with the saved session, instead of saving it twice.
            var savedId = await db.TrainingSessions
                .Where(s => s.UserId == userId && s.ClientId == request.ClientId)
                .Select(s => (int?)s.Id)
                .FirstOrDefaultAsync();
            if (savedId is int existingId)
            {
                return Results.Ok(await LoadResponseAsync(db, userId, existingId));
            }

            // A run's or hike's route: checked, then added up. Its own distance and climb replace any sent
            // with it, so a run can't claim more than its route shows (see Data/SessionRoutes.cs).
            var (routeErrors, route) = ReadRoute(request);
            if (routeErrors is not null)
            {
                return Results.ValidationProblem(routeErrors);
            }
            if (route is not null)
            {
                // A copy of the request with those two changed, like array_merge($request, [...]) in PHP
                request = request with
                {
                    DistanceM = route.DistanceM,
                    ElevationGainM = route.ElevationGainM ?? request.ElevationGainM,
                };
            }

            var (errors, gradeSystem) = await ValidateAsync(db, userId, request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var isGym = request.Type == SessionType.Gym;

            // If the workout was deleted while you were training, the session is saved anyway,
            // just without the link. Losing a session would be worse.
            var workoutExists = isGym
                && request.WorkoutId is int workoutId
                && await db.Workouts.AnyAsync(w => w.Id == workoutId && w.UserId == userId);

            var (exercises, climbs) = BuildContent(request, gradeSystem);
            var activity = ActivityRules.Clean(request);
            var now = DateTime.UtcNow;
            var session = new TrainingSession
            {
                UserId = userId,
                ClientId = request.ClientId,
                Type = request.Type,
                WorkoutId = workoutExists ? request.WorkoutId : null,
                PlaceId = request.Type == SessionType.Bouldering ? request.PlaceId : null,
                GradeSystem = gradeSystem,
                DistanceM = TrackerRules.HasDistance(request.Type) ? request.DistanceM : activity.DistanceM,
                ElevationGainM = TrackerRules.HasDistance(request.Type) ? request.ElevationGainM : activity.ElevationGainM,
                Sport = activity.Sport,
                OwnActivityId = activity.OwnActivityId,
                Effort = activity.Effort,
                Details = activity.Details,
                Title = TrackerRules.CleanName(request.Title),
                StartedAt = request.StartedAt.UtcDateTime,
                EndedAt = request.EndedAt?.UtcDateTime,
                Visibility = request.Visibility,
                Note = TrackerRules.CleanNote(request.Note),
                CreatedAt = now,
                UpdatedAt = now,
                Exercises = exercises,
                Climbs = climbs,
                // Saved in the same INSERT batch as the session, which gives it the session's id
                Route = route?.Row,
            };
            db.TrainingSessions.Add(session);
            // The session with its exercises and sets, or its climbs, in one transaction:
            // like wrapping several Eloquent creates in DB::transaction(). If the day had an "I trained
            // today" for the same thing, this session takes its place in the same transaction.
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.SaveChangesAsync();
            await TrainedEndpoints.ReplaceAsync(db, session);
            await transaction.CommitAsync();

            return Results.Created($"/api/sessions/{session.Id}", await LoadResponseAsync(db, userId, session.Id));
        });

        // Change a saved session: its title, times, note and who can see it, and its exercises and
        // sets, or its place and climbs. Records aren't stored but worked out each time a session is
        // shown, so they follow the change by themselves.
        sessionRoutes.MapPut("/{id:int}", async (int id, EditSessionRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var session = await db.TrainingSessions.FirstOrDefaultAsync(s => s.Id == id && s.UserId == userId);
            if (session is null)
            {
                return Results.NotFound();
            }

            // "I trained today" has nothing to change: logging the session itself takes its place
            if (session.Type == SessionType.Trained)
            {
                return Results.Problem(
                    "There's nothing to change here. Log the session itself, and it takes this one's place.",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            // A route's distance and climb were worked out from it, and the route itself can't be changed
            // here, so they stay as they are whatever the request says
            var hasRoute = await db.SessionRoutes.AnyAsync(r => r.SessionId == id);

            // The same checks as a new session, with the parts that can't change taken from this one
            var asSaved = new SaveSessionRequest(
                session.ClientId,
                session.WorkoutId,
                request.Title,
                request.StartedAt,
                request.EndedAt,
                request.Visibility,
                request.Note,
                request.Exercises,
                session.Type,
                request.PlaceId,
                request.GradeSystem,
                request.Climbs,
                hasRoute ? session.DistanceM : request.DistanceM,
                hasRoute ? session.ElevationGainM : request.ElevationGainM,
                Route: null,
                session.Sport,
                request.OwnActivityId,
                request.Effort,
                request.Details);
            var (errors, gradeSystem) = await ValidateAsync(db, userId, asSaved);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var (exercises, climbs) = BuildContent(asSaved, gradeSystem);
            var activity = ActivityRules.Clean(asSaved);

            // Out with the old exercises and sets, or climbs, and in with the new ones, all or nothing:
            // like DB::transaction() around ->exercises()->delete() and ->createMany() in Laravel.
            // Deleting an exercise from a session deletes its sets too (cascade, in the database).
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.SessionExercises.Where(se => se.SessionId == id).ExecuteDeleteAsync();
            await db.SessionClimbs.Where(c => c.SessionId == id).ExecuteDeleteAsync();

            session.Title = TrackerRules.CleanName(request.Title);
            session.StartedAt = request.StartedAt.UtcDateTime;
            session.EndedAt = request.EndedAt?.UtcDateTime;
            session.Visibility = request.Visibility;
            session.Note = TrackerRules.CleanNote(request.Note);
            session.PlaceId = session.Type == SessionType.Bouldering ? request.PlaceId : null;
            session.GradeSystem = gradeSystem;
            session.DistanceM = TrackerRules.HasDistance(session.Type) ? asSaved.DistanceM : activity.DistanceM;
            session.ElevationGainM = TrackerRules.HasDistance(session.Type) ? asSaved.ElevationGainM : activity.ElevationGainM;
            session.OwnActivityId = activity.OwnActivityId;
            session.Effort = activity.Effort;
            session.Details = activity.Details;
            session.UpdatedAt = DateTime.UtcNow;
            session.Exercises.AddRange(exercises);
            session.Climbs.AddRange(climbs);
            await db.SaveChangesAsync();
            // Moved to a day that only had an "I trained today"? Then it takes its place there too.
            await TrainedEndpoints.ReplaceAsync(db, session);
            await transaction.CommitAsync();

            return Results.Ok(await LoadResponseAsync(db, userId, id));
        });

        // Change who can see a session, e.g. { "visibility": "public" }
        sessionRoutes.MapPut("/{id:int}/visibility", async (int id, VisibilityRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            // One UPDATE statement, like ->update([...]) on an Eloquent query
            var updated = await db.TrainingSessions
                .Where(s => s.Id == id && s.UserId == userId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.Visibility, request.Visibility)
                    .SetProperty(s => s.UpdatedAt, DateTime.UtcNow));
            return updated == 0 ? Results.NotFound() : Results.NoContent();
        });

        // Delete a session. The database removes its exercises and sets, or its climbs, and its
        // comments with it.
        sessionRoutes.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var deleted = await db.TrainingSessions
                .Where(s => s.Id == id && s.UserId == userId)
                .ExecuteDeleteAsync();
            return deleted == 0 ? Results.NotFound() : Results.NoContent();
        });

        // Comment on one of your sessions, such as how it felt the next day: { "text": "..." }
        sessionRoutes.MapPost("/{id:int}/comments", async (int id, CommentRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            // How many comments it has, or null when it isn't one of your sessions
            var commentCount = await db.TrainingSessions
                .Where(s => s.Id == id && s.UserId == userId)
                .Select(s => (int?)s.Comments.Count)
                .FirstOrDefaultAsync();
            if (commentCount is null)
            {
                return Results.NotFound();
            }

            var text = TrackerRules.CleanNote(request.Text);
            if (text is null || text.Length > 1000)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["text"] = ["Write a comment of up to 1,000 characters."],
                });
            }
            if (commentCount >= 100)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["text"] = ["A session can have up to 100 comments."],
                });
            }

            var comment = new SessionComment { SessionId = id, UserId = userId, Text = text, CreatedAt = DateTime.UtcNow };
            db.SessionComments.Add(comment);
            await db.SaveChangesAsync();

            return Results.Created(
                $"/api/sessions/{id}/comments/{comment.Id}",
                new CommentResponse(comment.Id, comment.Text, comment.CreatedAt));
        });

        // Delete one of your comments
        sessionRoutes.MapDelete("/{id:int}/comments/{commentId:int}", async (int id, int commentId, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var deleted = await db.SessionComments
                .Where(c => c.Id == commentId && c.SessionId == id && c.UserId == userId)
                .ExecuteDeleteAsync();
            return deleted == 0 ? Results.NotFound() : Results.NoContent();
        });

        return app;
    }

    // Sessions with everything a list needs: a gym session's exercises (each with its name and
    // equipment) and sets, a bouldering session's place and climbs, and which of your own activities it
    // was. AsSingleQuery fetches it all
    // in one SQL query with JOINs; EF wants that choice spelled out when a query loads more than
    // one list, and logs a warning otherwise. The dashboard uses it too, for its recent sessions.
    internal static IQueryable<TrainingSession> LoadFull(AppDbContext db) =>
        db.TrainingSessions
            .AsNoTracking()
            .Include(s => s.Exercises).ThenInclude(se => se.Exercise)
            .Include(s => s.Exercises).ThenInclude(se => se.Sets)
            .Include(s => s.Place)
            .Include(s => s.OwnActivity)
            .Include(s => s.Climbs)
            .AsSingleQuery();

    // A session as a list shows it: its totals, without the sets or problems
    internal static SessionListItem ToListItem(TrainingSession s, int recordCount, List<List<double[]>>? routeOutline = null) => new(
        s.Id,
        s.Type,
        s.Title,
        s.StartedAt,
        s.EndedAt,
        s.Visibility,
        s.Exercises.Count,
        SetsDone(s),
        VolumeKg(s),
        PlaceOf(s),
        s.GradeSystem,
        s.Climbs.Count,
        Sends(s),
        Flashes(s),
        HardestSend(s),
        recordCount,
        s.DistanceM,
        s.ElevationGainM,
        routeOutline,
        s.Sport,
        OwnActivityResponse.From(s.OwnActivity),
        s.Effort,
        s.Details,
        s.TrainedAs);

    // How many records each of your sessions set, by session id, among your sessions that started up to
    // `upTo` (nothing when there's no session to count). Records aren't stored, so they're worked out the
    // way the dashboard does: one trip through your history (DashboardEndpoints.Records), rather than the
    // session page's look-up once for every session in the list. Sessions without a record aren't in it.
    internal static async Task<Dictionary<int, int>> RecordCountsAsync(AppDbContext db, string userId, DateTime? upTo)
    {
        if (upTo is not DateTime last)
        {
            return new Dictionary<int, int>();
        }

        var history = await DashboardEndpoints.LoadRowsAsync(
            db, db.TrainingSessions.Where(s => s.UserId == userId && s.StartedAt <= last));
        return DashboardEndpoints.Records(history.Sessions, history.Sets, history.Sends)
            .Concat(DashboardEndpoints.OnFootRecords(history.Sessions))
            .Concat(DashboardEndpoints.ActivityRecords(history.Sessions))
            .GroupBy(record => record.SessionId)
            .ToDictionary(group => group.Key, group => group.Count());
    }

    // A gym session's exercises and sets, or a bouldering session's climbs, ready to save.
    // For a new session and for a change to a saved one.
    private static (List<SessionExercise> Exercises, List<SessionClimb> Climbs) BuildContent(
        SaveSessionRequest request, GradeSystem? gradeSystem)
    {
        var exercises = new List<SessionExercise>();
        if (request.Type == SessionType.Gym)
        {
            exercises = (request.Exercises ?? []).Select((exercise, position) => new SessionExercise
            {
                ExerciseId = exercise.ExerciseId,
                Position = position,
                Note = TrackerRules.CleanNote(exercise.Note),
                Sets = exercise.Sets.Select((set, setPosition) => new SessionSet
                {
                    Position = setPosition,
                    WeightKg = set.WeightKg,
                    Reps = set.Reps,
                    Done = set.Done,
                }).ToList(),
            }).ToList();
        }

        var climbs = new List<SessionClimb>();
        if (gradeSystem is GradeSystem system)
        {
            climbs = (request.Climbs ?? []).Select((climb, position) => new SessionClimb
            {
                Position = position,
                // Saved the way the grade list writes it, so "v4" is saved as "V4"
                Grade = Grading.Normalize(system, climb.Grade) ?? climb.Grade,
                Attempts = climb.Attempts,
                Sent = climb.Sent,
                HoldColour = climb.HoldColour,
                Note = TrackerRules.CleanNote(climb.Note),
            }).ToList();
        }

        return (exercises, climbs);
    }

    // What the list and the month counts can be narrowed by: a type, a sport and a search. Returns what's
    // wrong with them, by field, for a 400; empty when all is well.
    internal static Dictionary<string, string[]> ReadFilter(
        string? type, string? sport, string? q, string[]? names,
        out SessionType? sessionType, out Sport? onlySport, out SessionSearch? search)
    {
        var errors = new Dictionary<string, string[]>();
        if (!TryReadWord(type, out sessionType))
        {
            errors["type"] = ["Use gym, bouldering, run, hike, activity or trained, or leave type out for every session."];
        }
        if (!TryReadWord(sport, out onlySport))
        {
            errors["sport"] = ["Use badminton, swimming, muayThai, cycling, yoga or other, or leave sport out."];
        }
        search = SessionSearch.Read(q, names);
        if (q?.Trim().Length > SessionSearch.MaxLength)
        {
            errors["q"] = [$"Search with {SessionSearch.MaxLength} characters or fewer."];
        }
        if (names?.Length > SessionSearch.MaxNames)
        {
            errors["name"] = [$"Send {SessionSearch.MaxNames} exercise names or fewer."];
        }
        return errors;
    }

    // A filter's word as one of an enum's names, in any letter case: ?type=gym as a session type,
    // ?sport=yoga as a sport. Left out (or blank) means every one, so value is null. Anything else is
    // false, for a 400. Only the names count: Enum.TryParse alone would also take "1" or "gym,bouldering".
    // <T> works for any enum, like a generic function in TypeScript.
    private static bool TryReadWord<T>(string? text, out T? value) where T : struct, Enum
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }
        var wanted = text.Trim();
        value = Enum.GetValues<T>()
            .Where(name => string.Equals(name.ToString(), wanted, StringComparison.OrdinalIgnoreCase))
            .Select(name => (T?)name)
            .FirstOrDefault();
        return value is not null;
    }

    // One session, ready to send: its exercises and sets or its climbs, its totals, its records
    // and its comments
    internal static async Task<SessionResponse?> LoadResponseAsync(AppDbContext db, string userId, int id)
    {
        var session = await LoadFull(db).FirstOrDefaultAsync(s => s.Id == id && s.UserId == userId);
        if (session is null)
        {
            return null;
        }

        var (exercises, records) = await GymDetailsAsync(db, userId, session);
        var climbs = session.Climbs
            .OrderBy(c => c.Position)
            .Select(c => new SessionClimbResponse(c.Grade, c.Attempts, c.Sent, IsFlash: c.Sent && c.Attempts == 1, c.HoldColour, c.Note))
            .ToList();
        var climbRecord = await ClimbRecordAsync(db, userId, session);
        var comments = await db.SessionComments
            .Where(c => c.SessionId == session.Id)
            .OrderBy(c => c.CreatedAt)
            .ThenBy(c => c.Id)
            .Select(c => new CommentResponse(c.Id, c.Text, c.CreatedAt))
            .ToListAsync();
        var kudos = await KudosEndpoints.GiversAsync(db, [session.Id]);
        var hasRoute = await db.SessionRoutes.AnyAsync(r => r.SessionId == session.Id);
        var onFootRecords = await OnFootRecordsAsync(db, userId, session);
        var activityRecords = await ActivityRecordsAsync(db, userId, session);

        return new SessionResponse(
            session.Id,
            session.ClientId,
            session.Type,
            session.WorkoutId,
            session.Title,
            session.StartedAt,
            session.EndedAt,
            session.Visibility,
            session.Note,
            SetsDone(session),
            VolumeKg(session),
            exercises,
            records,
            PlaceOf(session),
            session.GradeSystem,
            climbs,
            Sends(session),
            Flashes(session),
            HardestSend(session),
            climbRecord,
            comments,
            kudos.GetValueOrDefault(session.Id) ?? [],
            session.DistanceM,
            session.ElevationGainM,
            hasRoute,
            onFootRecords,
            session.Sport,
            OwnActivityResponse.From(session.OwnActivity),
            session.Effort,
            session.Details,
            activityRecords,
            session.TrainedAs);
    }

    // The run and hike records a session set, against your runs and hikes up to it. Nothing to look up
    // for a gym or bouldering session.
    private static async Task<List<OnFootRecordResponse>> OnFootRecordsAsync(AppDbContext db, string userId, TrainingSession session)
    {
        if (!TrackerRules.HasDistance(session.Type))
        {
            return [];
        }
        var rows = await DashboardEndpoints.LoadSessionRowsAsync(db.TrainingSessions.Where(s =>
            s.UserId == userId
            && (s.Type == SessionType.Run || s.Type == SessionType.Hike)
            && s.StartedAt <= session.StartedAt));
        return DashboardEndpoints.OnFootRecords(rows)
            .Where(r => r.SessionId == session.Id)
            .Select(ToOnFootResponse)
            .ToList();
    }

    internal static OnFootRecordResponse ToOnFootResponse(OnFootRecord record) => new(record.Kind, record.Value, record.Previous);

    // The records a swim or ride set, against your earlier ones, the same way
    private static async Task<List<ActivityRecordResponse>> ActivityRecordsAsync(AppDbContext db, string userId, TrainingSession session)
    {
        if (!ActivityRules.HasRecords(session.Sport))
        {
            return [];
        }
        var rows = await DashboardEndpoints.LoadSessionRowsAsync(db.TrainingSessions.Where(s =>
            s.UserId == userId && s.Sport == session.Sport && s.StartedAt <= session.StartedAt));
        return DashboardEndpoints.ActivityRecords(rows)
            .Where(r => r.SessionId == session.Id)
            .Select(ToActivityRecordResponse)
            .ToList();
    }

    internal static ActivityRecordResponse ToActivityRecordResponse(ActivityRecord record) => new(record.Kind, record.Value, record.Previous);

    // A route as its map needs it: the saved whole numbers back to degrees, metres and seconds, and the
    // splits with their distances. Every split is 1000 m except the last, which is whatever is left of
    // the session's distance.
    private static RouteResponse ToRouteResponse(SessionRoute route, int distanceM)
    {
        var points = route.LatE6
            .Select((lat, i) => new double?[]
            {
                lat / 1_000_000.0,
                route.LonE6[i] / 1_000_000.0,
                route.EleDm?[i] / 10.0,
                route.Seconds?[i],
            })
            .ToList();
        var count = route.SplitClimbM.Length;
        var splits = route.SplitClimbM
            .Select((climb, k) => new SplitResponse(
                k < count - 1 ? 1000 : Math.Clamp(distanceM - 1000 * (count - 1), 1, 1000),
                k < route.SplitSeconds.Length ? route.SplitSeconds[k] : null,
                climb))
            .ToList();
        return new RouteResponse(points, splits, route.SentPoints);
    }

    // Checks a request's route and adds it up, or gives the errors to send back. No route, no work.
    private static (Dictionary<string, string[]>? Errors, SessionRoutes.Built? Route) ReadRoute(SaveSessionRequest request)
    {
        if (request.Route is null)
        {
            return (null, null);
        }

        var problem = TrackerRules.HasDistance(request.Type)
            ? SessionRoutes.Problem(request.Route)
            : "Only a run or a hike has a route.";
        if (problem is not null)
        {
            return (RouteError(problem), null);
        }

        var built = SessionRoutes.Build(request.Route);
        // The last point can't come after the session ends, give or take a minute for rounding
        if (built.LastSecond is int last
            && request.EndedAt is DateTimeOffset ended
            && last > (ended - request.StartedAt).TotalSeconds + 60)
        {
            return (RouteError("The route goes on after the session's end time."), null);
        }
        return (null, built);

        static Dictionary<string, string[]> RouteError(string message) => new() { ["route"] = [message] };
    }

    // A gym session's exercises with their sets in order, and the records it set compared with
    // the sessions before it. Both are empty for a bouldering session.
    private static async Task<(List<SessionExerciseResponse> Exercises, List<RecordResponse> Records)> GymDetailsAsync(
        AppDbContext db, string userId, TrainingSession session)
    {
        var exercises = new List<SessionExerciseResponse>();
        var records = new List<RecordResponse>();
        var items = session.Exercises.OrderBy(se => se.Position).ToList();
        if (items.Count == 0)
        {
            return (exercises, records);
        }

        // Your history from before this session, to see what it beat
        var history = await GymHistory.LoadAsync(
            db, userId, items.Select(se => se.ExerciseId).ToList(), before: session.StartedAt);

        foreach (var item in items)
        {
            var sets = item.Sets.OrderBy(set => set.Position).ToList();
            var earlierBest = history.For(item.ExerciseId).Best;
            // The session's best set of this exercise (the first one, if two tie),
            // and whether it beat your best from before
            var best = sets.Where(set => set.Done).MaxBy(set => (set.WeightKg, set.Reps));
            var record = best is not null && GymHistory.IsRecord(best.WeightKg, best.Reps, earlierBest) ? best : null;
            if (record is not null)
            {
                records.Add(new RecordResponse(
                    item.ExerciseId, item.Exercise.Name, record.WeightKg, record.Reps, earlierBest!.WeightKg, earlierBest.Reps));
            }

            exercises.Add(new SessionExerciseResponse(
                item.ExerciseId,
                item.Exercise.Name,
                item.Exercise.Equipment,
                item.Note,
                sets.Select(set => new SessionSetResponse(set.WeightKg, set.Reps, set.Done, IsRecord: set == record)).ToList()));
        }

        return (exercises, records);
    }

    // "First 7 dots": the session's hardest send, when it's harder than every problem you sent in
    // your earlier sessions in the same grade system. Like the gym, your first session in a grade
    // system has nothing to beat, so it sets no record.
    private static async Task<ClimbRecordResponse?> ClimbRecordAsync(AppDbContext db, string userId, TrainingSession session)
    {
        var hardest = HardestSend(session);
        if (session.GradeSystem is not GradeSystem system || hardest is null)
        {
            return null;
        }

        // Every grade you'd sent before this session started (a few dozen at most), then C#
        // finds the hardest, because only the grade lists know which grade is harder
        var earlierGrades = await db.SessionClimbs
            .Where(c => c.Sent
                && c.Session.UserId == userId
                && c.Session.GradeSystem == system
                && c.Session.StartedAt < session.StartedAt)
            .Select(c => c.Grade)
            .Distinct()
            .ToListAsync();
        var earlierBest = earlierGrades.MaxBy(grade => Grading.Rank(system, grade));

        return earlierBest is not null && Grading.Rank(system, hardest) > Grading.Rank(system, earlierBest)
            ? new ClimbRecordResponse(hardest, earlierBest)
            : null;
    }

    private static int SetsDone(TrainingSession session) =>
        session.Exercises.Sum(item => item.Sets.Count(set => set.Done));

    // Weight × reps over the done sets, with a dumbbell weight counted twice (see TrackerRules.Volume)
    private static decimal VolumeKg(TrainingSession session) =>
        session.Exercises.Sum(item => item.Sets
            .Where(set => set.Done)
            .Sum(set => TrackerRules.Volume(set.WeightKg, set.Reps, item.Exercise.Equipment)));

    private static PlaceSummary? PlaceOf(TrainingSession session) =>
        session.Place is null
            ? null
            : new PlaceSummary(session.Place.Id, session.Place.Slug, session.Place.Name, session.Place.Branch);

    private static int Sends(TrainingSession session) => session.Climbs.Count(c => c.Sent);

    private static int Flashes(TrainingSession session) => session.Climbs.Count(c => c.Sent && c.Attempts == 1);

    // The hardest grade sent in a bouldering session (the first one logged, if two tie), or null
    private static string? HardestSend(TrainingSession session) =>
        session.GradeSystem is GradeSystem system
            ? session.Climbs.Where(c => c.Sent).MaxBy(c => Grading.Rank(system, c.Grade))?.Grade
            : null;

    // The checks, like the rules() of a Laravel form request. The keys use the JSON names,
    // such as exercises[0].sets[1].reps, so the site can point at the right field.
    // For a bouldering session, it also works out the grade system its climbs are graded in.
    private static async Task<(Dictionary<string, string[]> Errors, GradeSystem? GradeSystem)> ValidateAsync(
        AppDbContext db, string userId, SaveSessionRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        // Keeps the first message for each field
        void Fail(string field, string message) => errors.TryAdd(field, [message]);

        if (request.ClientId == Guid.Empty)
        {
            Fail("clientId", "The session needs the id the phone gave it.");
        }

        var title = TrackerRules.CleanName(request.Title);
        if (title.Length is 0 or > 60)
        {
            Fail("title", "Give the session a title of up to 60 characters.");
        }

        var started = request.StartedAt.UtcDateTime;
        // Any time in the past is fine, so you can add a session hours or days later.
        // A few minutes of slack in the future, in case the phone's clock runs a little fast.
        if (started.Year < 2020 || started > DateTime.UtcNow.AddMinutes(5))
        {
            Fail("startedAt", "Check the start time.");
        }
        // No end time is fine for the gym and bouldering: a session added afterwards may not have one.
        // A run, a hike or an activity always has one (see ValidateDistance and ActivityRules). A long
        // hike or ride can take all day, so those get 24 hours.
        var longest = TrackerRules.HasDistance(request.Type) || request.Type == SessionType.Activity ? 24 : 12;
        if (request.EndedAt is DateTimeOffset endedAt)
        {
            var ended = endedAt.UtcDateTime;
            if (ended < started || ended - started > TimeSpan.FromHours(longest))
            {
                Fail("endedAt", $"A session ends after it starts, and lasts {longest} hours at most.");
            }
        }

        if (request.Note?.Length > 1000)
        {
            Fail("note", "Keep the note to 1,000 characters.");
        }

        if (request.Type == SessionType.Trained)
        {
            Fail("type", "Save this one with the I trained today button.");
            return (errors, null);
        }
        if (request.Type == SessionType.Activity)
        {
            await ActivityRules.ValidateAsync(db, userId, request, Fail);
            return (errors, null);
        }
        if (request.Sport is not null || request.OwnActivityId is not null || request.Effort is not null || request.Details is not null)
        {
            Fail("type", "Only an activity has a sport, an effort and details.");
        }

        if (TrackerRules.HasDistance(request.Type))
        {
            ValidateDistance(request, Fail);
            return (errors, null);
        }

        // Only runs and hikes have a distance or a climb
        if (request.DistanceM is not null || request.ElevationGainM is not null)
        {
            Fail("distanceM", "Only a run or a hike has a distance and a climb.");
        }

        if (request.Type == SessionType.Bouldering)
        {
            var gradeSystem = await ValidateBoulderingAsync(db, request, Fail);
            return (errors, gradeSystem);
        }

        await ValidateGymAsync(db, userId, request, Fail);
        return (errors, null);
    }

    // A run or a hike: a distance from 10 m to 200 km, how long it took, and the climb if you know it,
    // up to 10,000 m. Nothing on foot averages over 30 km/h, so a faster one is a typo in the distance
    // or the time (like 50 km instead of 5.0). No workout, exercises, place or climbs.
    private static void ValidateDistance(SaveSessionRequest request, Action<string, string> fail)
    {
        if (request.WorkoutId is not null || request.Exercises is { Count: > 0 }
            || request.PlaceId is not null || request.Climbs is { Count: > 0 })
        {
            fail("type", "A run or a hike has a distance, not a workout, exercises, a place or climbs.");
        }

        if (request.DistanceM is not int distance || distance is < 10 or > 200_000)
        {
            fail("distanceM", "Give the distance, from 0.01 to 200 km.");
        }
        if (request.EndedAt is null)
        {
            fail("endedAt", "Say how long it took.");
        }
        if (request.ElevationGainM is < 0 or > 10_000)
        {
            fail("elevationGainM", "Use a climb from 0 to 10,000 m, or leave it out.");
        }

        if (request.DistanceM is int metres && request.EndedAt is DateTimeOffset endedAt)
        {
            var seconds = (endedAt - request.StartedAt).TotalSeconds;
            // 30 km/h is 8.33 metres a second
            if (seconds > 0 && metres / seconds > 30_000 / 3600.0)
            {
                fail("distanceM", "That's faster than 30 km/h. Check the distance and the time.");
            }
        }
    }

    // A gym session: between 1 and 30 exercises, each with 1 to 30 sets, and at least one set done
    private static async Task ValidateGymAsync(AppDbContext db, string userId, SaveSessionRequest request, Action<string, string> fail)
    {
        if (request.PlaceId is not null || request.Climbs is { Count: > 0 })
        {
            fail("type", "Only a bouldering session has a place and climbs.");
        }

        var exercises = request.Exercises ?? [];
        if (exercises.Count is 0 or > 30)
        {
            fail("exercises", "A session has between 1 and 30 exercises.");
            return;
        }

        var exerciseIds = exercises.Select(e => e.ExerciseId).Distinct().ToList();
        if (exerciseIds.Count != exercises.Count)
        {
            fail("exercises", "Each exercise can only be in a session once.");
        }
        var found = await db.Exercises.CountAsync(e =>
            exerciseIds.Contains(e.Id) && (e.OwnerId == null || e.OwnerId == userId));
        if (found != exerciseIds.Count)
        {
            fail("exercises", "One of the exercises doesn't exist.");
        }

        var anyDone = false;
        for (var i = 0; i < exercises.Count; i++)
        {
            if (exercises[i].Note?.Length > 500)
            {
                fail($"exercises[{i}].note", "Keep the note to 500 characters.");
            }

            var sets = exercises[i].Sets ?? [];
            if (sets.Count is 0 or > 30)
            {
                fail($"exercises[{i}].sets", "An exercise has between 1 and 30 sets.");
                continue;
            }

            for (var j = 0; j < sets.Count; j++)
            {
                var set = sets[j];
                if (set.WeightKg is < 0m or > 1000m || decimal.Round(set.WeightKg, 2) != set.WeightKg)
                {
                    fail($"exercises[{i}].sets[{j}].weightKg", "Use a weight from 0 to 1,000 kg, with up to 2 decimal places.");
                }
                if (set.Reps is < 0 or > 500 || (set.Done && set.Reps == 0))
                {
                    fail($"exercises[{i}].sets[{j}].reps", "A done set needs 1 to 500 reps.");
                }
                anyDone |= set.Done;
            }
        }

        if (!anyDone)
        {
            fail("exercises", "Tick off at least one set before saving.");
        }
    }

    // A bouldering session: a place, and between 1 and 100 problems with grades from the session's
    // grade system. Sending nothing is fine: a session of attempts still counts. Returns that grade
    // system: the one sent, or the place's own. Null when there's no such place.
    private static async Task<GradeSystem?> ValidateBoulderingAsync(AppDbContext db, SaveSessionRequest request, Action<string, string> fail)
    {
        if (request.WorkoutId is not null || request.Exercises is { Count: > 0 })
        {
            fail("type", "A bouldering session has climbs, not a workout or exercises.");
        }

        var place = request.PlaceId is int placeId
            ? await db.Places.AsNoTracking().FirstOrDefaultAsync(p => p.Id == placeId)
            : null;
        if (place is null)
        {
            fail("placeId", request.PlaceId is null ? "Choose the place you climbed at." : "That place doesn't exist.");
            return null;
        }
        var gradeSystem = request.GradeSystem ?? place.GradeSystem;

        var climbs = request.Climbs ?? [];
        if (climbs.Count is 0 or > 100)
        {
            fail("climbs", "A session has between 1 and 100 problems.");
            return gradeSystem;
        }

        for (var i = 0; i < climbs.Count; i++)
        {
            var climb = climbs[i];
            if (Grading.Normalize(gradeSystem, climb.Grade) is null)
            {
                fail($"climbs[{i}].grade", "Pick a grade from the session's grade system.");
            }
            if (climb.Attempts is < 1 or > 100)
            {
                fail($"climbs[{i}].attempts", "A problem takes 1 to 100 attempts.");
            }
            if (climb.Note?.Length > 500)
            {
                fail($"climbs[{i}].note", "Keep the note to 500 characters.");
            }
        }

        return gradeSystem;
    }
}
