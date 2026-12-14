using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// What the site sends to create a workout or save changes to one: the name, the exercises in
// order, by id, and its cover (Data/WorkoutCovers.cs). Cover left out keeps the one it has, so a
// site from before covers can't wipe them; "" takes it away.
public record SaveWorkoutRequest(string Name, List<int> ExerciseIds, string? Cover = null);

// Your workouts in the order you want them, by id
public record WorkoutOrderRequest(List<int> WorkoutIds);

// A workout in your list: enough for its card
public record WorkoutListItem(int Id, string Name, bool IsStarter, List<string> ExerciseNames, DateTime? LastDoneAt, string? Cover);

// A workout with its exercises, for the edit screen
public record WorkoutResponse(int Id, string Name, bool IsStarter, List<WorkoutExerciseResponse> Exercises, string? Cover);

public record WorkoutExerciseResponse(int ExerciseId, string Name, Muscle? Muscle, Equipment Equipment);

// A starter workout to begin a new one from: its name and exercises, the way the edit screen shows them,
// and its cover
public record StarterTemplate(string Name, List<WorkoutExerciseResponse> Exercises, string Cover);

// The starting point for a new session, filled in from last time. RestSeconds is null
// when the rest timer is off. Visibility is your default, until you choose at the end.
public record SessionDraft(int WorkoutId, string Title, Visibility Visibility, int? RestSeconds, List<DraftExercise> Exercises);

// One exercise in the draft: last time's sets to start from (empty the first time),
// your best set so far, and what the + kg button adds
public record DraftExercise(
    int ExerciseId,
    string Name,
    Muscle? Muscle,
    Equipment Equipment,
    decimal WeightStep,
    List<SetValues> LastTime,
    DateTime? LastDoneAt,
    BestSet? Best);

public static class WorkoutEndpoints
{
    public static IEndpointRouteBuilder MapWorkoutEndpoints(this IEndpointRouteBuilder app)
    {
        var workoutRoutes = app.MapGroup("/api/workouts").RequireAuthorization();

        // Your workouts, in your order. The first visit also sets up your account (its default
        // settings). A new account has none until it makes one.
        workoutRoutes.MapGet("/", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            await TrackerSetup.EnsureAsync(db, userId);

            var workouts = await db.Workouts
                .Where(w => w.UserId == userId)
                .OrderBy(w => w.Position)
                .ThenBy(w => w.Id)
                .Select(w => new
                {
                    w.Id,
                    w.Name,
                    w.IsStarter,
                    w.Cover,
                    ExerciseNames = w.Exercises.OrderBy(we => we.Position).Select(we => we.Exercise.Name).ToList(),
                    // The latest session started from this workout, worked out by the database
                    LastDoneAt = db.TrainingSessions.Where(s => s.WorkoutId == w.Id).Max(s => (DateTime?)s.StartedAt),
                })
                .ToListAsync();

            return Results.Ok(workouts
                .Select(w => new WorkoutListItem(w.Id, w.Name, w.IsStarter, w.ExerciseNames, w.LastDoneAt, w.Cover))
                .ToList());
        });

        // Push, Pull and Leg day as templates, for "Start from" on a new workout. They're the same for
        // everyone and nothing is saved here: the workout is yours once you save it (POST above).
        workoutRoutes.MapGet("/starters", async (AppDbContext db) =>
        {
            // The templates name built-in exercises; this finds them, like Eloquent's whereIn()->get()->keyBy('name')
            var names = StarterWorkouts.All.SelectMany(template => template.Exercises).Distinct().ToList();
            var exercises = await db.Exercises
                .Where(e => e.OwnerId == null && names.Contains(e.Name))
                .ToDictionaryAsync(e => e.Name);

            return Results.Ok(StarterWorkouts.All
                .Select(template => new StarterTemplate(
                    template.Name,
                    template.Exercises
                        .Select(name => exercises[name])
                        .Select(e => new WorkoutExerciseResponse(e.Id, e.Name, e.Muscle, e.Equipment))
                        .ToList(),
                    template.Cover))
                .ToList());
        });

        workoutRoutes.MapGet("/{id:int}", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var workout = await LoadAsync(db, user.GetUserId(), id);
            return workout is null ? Results.NotFound() : Results.Ok(ToResponse(workout));
        });

        // Create a workout, such as "Chest + Biceps day". It goes at the end of your list.
        workoutRoutes.MapPost("/", async (SaveWorkoutRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var name = TrackerRules.CleanName(request.Name);
            var exerciseIds = request.ExerciseIds ?? [];
            var (cover, coverError) = WorkoutCovers.Clean(request.Cover);
            var errors = await ValidateAsync(db, userId, name, exerciseIds, coverError);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var lastPosition = await db.Workouts.Where(w => w.UserId == userId).MaxAsync(w => (int?)w.Position) ?? -1;
            var now = DateTime.UtcNow;
            var workout = new Workout
            {
                UserId = userId,
                Name = name,
                Position = lastPosition + 1,
                Cover = cover,
                CreatedAt = now,
                UpdatedAt = now,
                Exercises = exerciseIds
                    .Select((exerciseId, position) => new WorkoutExercise { ExerciseId = exerciseId, Position = position })
                    .ToList(),
            };
            db.Workouts.Add(workout);
            await db.SaveChangesAsync();

            var saved = await LoadAsync(db, userId, workout.Id);
            return Results.Created($"/api/workouts/{workout.Id}", ToResponse(saved!));
        });

        // Save changes from the edit screen: a new name, exercises added, removed or moved
        workoutRoutes.MapPut("/{id:int}", async (int id, SaveWorkoutRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var workout = await LoadAsync(db, userId, id);
            if (workout is null)
            {
                return Results.NotFound();
            }

            var name = TrackerRules.CleanName(request.Name);
            var exerciseIds = request.ExerciseIds ?? [];
            var (cover, coverError) = WorkoutCovers.Clean(request.Cover);
            var errors = await ValidateAsync(db, userId, name, exerciseIds, coverError);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            workout.Name = name;
            // Only when the site sent one: an older site leaves it out, and that keeps the cover
            if (request.Cover is not null)
            {
                workout.Cover = cover;
            }
            workout.UpdatedAt = DateTime.UtcNow;
            // Exercises that stay keep their row and get their new place, the rest are removed,
            // and new ones are added. SaveChanges works out the INSERT, UPDATE and DELETE statements.
            workout.Exercises.RemoveAll(item => !exerciseIds.Contains(item.ExerciseId));
            for (var position = 0; position < exerciseIds.Count; position++)
            {
                var exerciseId = exerciseIds[position];
                var item = workout.Exercises.Find(we => we.ExerciseId == exerciseId);
                if (item is null)
                {
                    workout.Exercises.Add(new WorkoutExercise { ExerciseId = exerciseId, Position = position });
                }
                else
                {
                    item.Position = position;
                }
            }
            await db.SaveChangesAsync();

            var saved = await LoadAsync(db, userId, id);
            return Results.Ok(ToResponse(saved!));
        });

        // Put your workouts in a new order. The list has to name each of them once.
        workoutRoutes.MapPut("/order", async (WorkoutOrderRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var order = request.WorkoutIds ?? [];
            var workouts = await db.Workouts.Where(w => w.UserId == userId).ToListAsync();

            var namesEachOnce = order.Count == workouts.Count
                && order.Distinct().Count() == order.Count
                && workouts.All(w => order.Contains(w.Id));
            if (!namesEachOnce)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["workoutIds"] = ["List each of your workouts exactly once."],
                });
            }

            foreach (var workout in workouts)
            {
                workout.Position = order.IndexOf(workout.Id);
            }
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Delete a workout. Sessions started from it stay in your history.
        workoutRoutes.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            // One DELETE statement without loading the row first, like Workout::where(...)->delete().
            // The database removes its workout_exercises rows (ON DELETE CASCADE).
            var deleted = await db.Workouts
                .Where(w => w.Id == id && w.UserId == userId)
                .ExecuteDeleteAsync();
            return deleted == 0 ? Results.NotFound() : Results.NoContent();
        });

        // Everything the phone needs for a session from this workout: each exercise with last
        // time's sets, your best set and its weight step. For a session you're adding afterwards,
        // pass its start time as ?before=, so "last time" means the last session before that.
        workoutRoutes.MapGet("/{id:int}/draft", async (int id, DateTimeOffset? before, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var workout = await LoadAsync(db, userId, id);
            if (workout is null)
            {
                return Results.NotFound();
            }

            var settings = await TrackerSetup.EnsureAsync(db, userId);
            var steps = await ExerciseEndpoints.LoadStepsAsync(db, userId);
            var exercises = workout.Exercises.OrderBy(we => we.Position).Select(we => we.Exercise).ToList();
            var history = await GymHistory.LoadAsync(db, userId, exercises.Select(e => e.Id).ToList(), before?.UtcDateTime);

            var draftExercises = exercises.Select(exercise =>
            {
                var past = history.For(exercise.Id);
                return new DraftExercise(
                    exercise.Id,
                    exercise.Name,
                    exercise.Muscle,
                    exercise.Equipment,
                    ExerciseEndpoints.OwnStep(steps, exercise.Id) ?? settings.StepFor(exercise.Equipment),
                    past.LastTime,
                    past.LastDoneAt,
                    past.Best);
            }).ToList();

            return Results.Ok(new SessionDraft(
                workout.Id,
                workout.Name,
                settings.DefaultVisibility,
                settings.RestTimerOn ? settings.RestSeconds : null,
                draftExercises));
        });

        return app;
    }

    // One of your workouts with its exercises, or null if you have no such workout.
    // Include() is like Eloquent's with(): it loads the related rows along with it.
    private static Task<Workout?> LoadAsync(AppDbContext db, string userId, int id) =>
        db.Workouts
            .Include(w => w.Exercises)
            .ThenInclude(we => we.Exercise)
            .FirstOrDefaultAsync(w => w.Id == id && w.UserId == userId);

    private static WorkoutResponse ToResponse(Workout workout) => new(
        workout.Id,
        workout.Name,
        workout.IsStarter,
        workout.Exercises
            .OrderBy(we => we.Position)
            .Select(we => new WorkoutExerciseResponse(we.ExerciseId, we.Exercise.Name, we.Exercise.Muscle, we.Exercise.Equipment))
            .ToList(),
        workout.Cover);

    // The checks for a workout's name, exercises and cover. Each exercise must be built-in or yours.
    private static async Task<Dictionary<string, string[]>> ValidateAsync(
        AppDbContext db, string userId, string name, List<int> exerciseIds, string? coverError)
    {
        var errors = new Dictionary<string, string[]>();
        if (coverError is not null)
        {
            errors["cover"] = [coverError];
        }
        if (name.Length is 0 or > 60)
        {
            errors["name"] = ["Give the workout a name of up to 60 characters."];
        }

        if (exerciseIds.Count is 0 or > 30)
        {
            errors["exerciseIds"] = ["Add between 1 and 30 exercises."];
        }
        else if (exerciseIds.Distinct().Count() != exerciseIds.Count)
        {
            errors["exerciseIds"] = ["Each exercise can only be in a workout once."];
        }
        else
        {
            var found = await db.Exercises.CountAsync(e =>
                exerciseIds.Contains(e.Id) && (e.OwnerId == null || e.OwnerId == userId));
            if (found != exerciseIds.Count)
            {
                errors["exerciseIds"] = ["One of the exercises doesn't exist."];
            }
        }

        return errors;
    }
}
