using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// A gym session, as the phone sends it: when you tap Finish after logging it live, or when you
// save one you're adding afterwards with a past date and time. Both are saved the same way.
// The times can be in any time zone (the phone sends UTC); they're saved in UTC.
// EndedAt can be left out for a session added afterwards, when you don't remember how long it took.
public record SaveSessionRequest(
    Guid ClientId,
    int? WorkoutId,
    string Title,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    Visibility Visibility,
    string? Note,
    List<SessionExerciseRequest> Exercises);

public record SessionExerciseRequest(int ExerciseId, string? Note, List<SessionSetRequest> Sets);

// For dumbbells, WeightKg is the weight of one dumbbell
public record SessionSetRequest(decimal WeightKg, int Reps, bool Done);

public record VisibilityRequest(Visibility Visibility);

// A session in a list: its totals, without the sets. VolumeKg is weight × reps over the
// done sets, with dumbbells counted twice.
public record SessionListItem(
    int Id,
    SessionType Type,
    string Title,
    DateTime StartedAt,
    DateTime? EndedAt,
    Visibility Visibility,
    int ExerciseCount,
    int SetsDone,
    decimal VolumeKg);

// A session with everything in it. Records lists the exercises where you beat your best set
// from earlier sessions, and IsRecord marks the set that did it.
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
    List<RecordResponse> Records);

public record SessionExerciseResponse(int ExerciseId, string Name, Equipment Equipment, string? Note, List<SessionSetResponse> Sets);

public record SessionSetResponse(decimal WeightKg, int Reps, bool Done, bool IsRecord);

public record RecordResponse(int ExerciseId, string Name, decimal WeightKg, int Reps, decimal PreviousWeightKg, int PreviousReps);

public static class SessionEndpoints
{
    public static IEndpointRouteBuilder MapSessionEndpoints(this IEndpointRouteBuilder app)
    {
        var sessionRoutes = app.MapGroup("/api/sessions").RequireAuthorization();

        // Your sessions, newest first, 20 at a time. For the next page, pass the
        // startedAt of the last one as ?before=
        sessionRoutes.MapGet("/", async (ClaimsPrincipal user, AppDbContext db, DateTimeOffset? before, int? limit) =>
        {
            var userId = user.GetUserId();
            var take = Math.Clamp(limit ?? 20, 1, 50);
            var beforeUtc = before?.UtcDateTime;

            var sessions = await LoadFull(db)
                .Where(s => s.UserId == userId && (beforeUtc == null || s.StartedAt < beforeUtc))
                .OrderByDescending(s => s.StartedAt)
                .ThenByDescending(s => s.Id)
                .Take(take)
                .ToListAsync();

            return Results.Ok(sessions.Select(s => new SessionListItem(
                s.Id,
                s.Type,
                s.Title,
                s.StartedAt,
                s.EndedAt,
                s.Visibility,
                s.Exercises.Count,
                SetsDone(s),
                VolumeKg(s))).ToList());
        });

        sessionRoutes.MapGet("/{id:int}", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var session = await LoadResponseAsync(db, user.GetUserId(), id);
            return session is null ? Results.NotFound() : Results.Ok(session);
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

            var errors = await ValidateAsync(db, userId, request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            // If the workout was deleted while you were training, the session is saved anyway,
            // just without the link. Losing a session would be worse.
            var workoutExists = request.WorkoutId is int workoutId
                && await db.Workouts.AnyAsync(w => w.Id == workoutId && w.UserId == userId);

            var now = DateTime.UtcNow;
            var session = new TrainingSession
            {
                UserId = userId,
                ClientId = request.ClientId,
                Type = SessionType.Gym,
                WorkoutId = workoutExists ? request.WorkoutId : null,
                Title = TrackerRules.CleanName(request.Title),
                StartedAt = request.StartedAt.UtcDateTime,
                EndedAt = request.EndedAt?.UtcDateTime,
                Visibility = request.Visibility,
                Note = TrackerRules.CleanNote(request.Note),
                CreatedAt = now,
                UpdatedAt = now,
                Exercises = request.Exercises.Select((exercise, position) => new SessionExercise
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
                }).ToList(),
            };
            db.TrainingSessions.Add(session);
            // The session, then its exercises, then their sets, in one transaction:
            // like wrapping three Eloquent creates in DB::transaction()
            await db.SaveChangesAsync();

            return Results.Created($"/api/sessions/{session.Id}", await LoadResponseAsync(db, userId, session.Id));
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

        // Delete a session. The database removes its exercises and sets with it.
        sessionRoutes.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var deleted = await db.TrainingSessions
                .Where(s => s.Id == id && s.UserId == userId)
                .ExecuteDeleteAsync();
            return deleted == 0 ? Results.NotFound() : Results.NoContent();
        });

        return app;
    }

    // Sessions with their exercises (each with its name and equipment) and sets. AsSingleQuery
    // fetches it all in one SQL query with JOINs; EF wants that choice spelled out when a query
    // loads more than one list, and logs a warning otherwise.
    private static IQueryable<TrainingSession> LoadFull(AppDbContext db) =>
        db.TrainingSessions
            .AsNoTracking()
            .Include(s => s.Exercises).ThenInclude(se => se.Exercise)
            .Include(s => s.Exercises).ThenInclude(se => se.Sets)
            .AsSingleQuery();

    // One session, ready to send: its exercises and sets in order, its totals and its records
    private static async Task<SessionResponse?> LoadResponseAsync(AppDbContext db, string userId, int id)
    {
        var session = await LoadFull(db).FirstOrDefaultAsync(s => s.Id == id && s.UserId == userId);
        if (session is null)
        {
            return null;
        }

        var items = session.Exercises.OrderBy(se => se.Position).ToList();
        // Your history from before this session, to see what it beat
        var history = await GymHistory.LoadAsync(
            db, userId, items.Select(se => se.ExerciseId).ToList(), before: session.StartedAt);

        var exercises = new List<SessionExerciseResponse>();
        var records = new List<RecordResponse>();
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
            records);
    }

    private static int SetsDone(TrainingSession session) =>
        session.Exercises.Sum(item => item.Sets.Count(set => set.Done));

    // Weight × reps over the done sets. A dumbbell weight counts twice, one in each hand.
    private static decimal VolumeKg(TrainingSession session) =>
        session.Exercises.Sum(item =>
            item.Sets.Where(set => set.Done).Sum(set => set.WeightKg * set.Reps)
            * (item.Exercise.Equipment == Equipment.Dumbbell ? 2 : 1));

    // The checks, like the rules() of a Laravel form request. The keys use the JSON names,
    // such as exercises[0].sets[1].reps, so the site can point at the right field.
    private static async Task<Dictionary<string, string[]>> ValidateAsync(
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
        // No end time is fine: a session added afterwards may not have one
        if (request.EndedAt is DateTimeOffset endedAt)
        {
            var ended = endedAt.UtcDateTime;
            if (ended < started || ended - started > TimeSpan.FromHours(12))
            {
                Fail("endedAt", "A session ends after it starts, and lasts 12 hours at most.");
            }
        }

        if (request.Note?.Length > 1000)
        {
            Fail("note", "Keep the note to 1,000 characters.");
        }

        var exercises = request.Exercises ?? [];
        if (exercises.Count is 0 or > 30)
        {
            Fail("exercises", "A session has between 1 and 30 exercises.");
            return errors;
        }

        var exerciseIds = exercises.Select(e => e.ExerciseId).Distinct().ToList();
        if (exerciseIds.Count != exercises.Count)
        {
            Fail("exercises", "Each exercise can only be in a session once.");
        }
        var found = await db.Exercises.CountAsync(e =>
            exerciseIds.Contains(e.Id) && (e.OwnerId == null || e.OwnerId == userId));
        if (found != exerciseIds.Count)
        {
            Fail("exercises", "One of the exercises doesn't exist.");
        }

        var anyDone = false;
        for (var i = 0; i < exercises.Count; i++)
        {
            if (exercises[i].Note?.Length > 500)
            {
                Fail($"exercises[{i}].note", "Keep the note to 500 characters.");
            }

            var sets = exercises[i].Sets ?? [];
            if (sets.Count is 0 or > 30)
            {
                Fail($"exercises[{i}].sets", "An exercise has between 1 and 30 sets.");
                continue;
            }

            for (var j = 0; j < sets.Count; j++)
            {
                var set = sets[j];
                if (set.WeightKg is < 0m or > 1000m || decimal.Round(set.WeightKg, 2) != set.WeightKg)
                {
                    Fail($"exercises[{i}].sets[{j}].weightKg", "Use a weight from 0 to 1,000 kg, with up to 2 decimal places.");
                }
                if (set.Reps is < 0 or > 500 || (set.Done && set.Reps == 0))
                {
                    Fail($"exercises[{i}].sets[{j}].reps", "A done set needs 1 to 500 reps.");
                }
                anyDone |= set.Done;
            }
        }

        if (!anyDone)
        {
            Fail("exercises", "Tick off at least one set before saving.");
        }

        return errors;
    }
}
