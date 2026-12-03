using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// What the site sends to add an exercise of your own, or to change one.
// Without equipment, it's saved as "other".
public record SaveExerciseRequest(string Name, Muscle? Muscle, Equipment? Equipment);

// What the site sends to give an exercise its own weight step. Null goes back to the default.
public record ExerciseStepRequest(decimal? WeightStep);

// An exercise as the API sends it. WeightStep is what the + kg button adds: the exercise's
// own step if you set one (HasOwnStep), otherwise the default for its equipment.
public record ExerciseResponse(
    int Id,
    string Name,
    Muscle? Muscle,
    Equipment Equipment,
    bool IsOwn,
    decimal WeightStep,
    bool HasOwnStep);

public static class ExerciseEndpoints
{
    public static IEndpointRouteBuilder MapExerciseEndpoints(this IEndpointRouteBuilder app)
    {
        // RequireAuthorization() on the group covers every endpoint in it,
        // like Route::middleware('auth')->prefix('api/exercises')->group(...)
        var exerciseRoutes = app.MapGroup("/api/exercises").RequireAuthorization();

        // The built-in list plus your own: yours first (A to Z), then the list in its usual order
        exerciseRoutes.MapGet("/", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var settings = await TrackerSetup.EnsureAsync(db, userId);
            var steps = await LoadStepsAsync(db, userId);

            var exercises = await db.Exercises
                .Where(e => e.OwnerId == null || e.OwnerId == userId)
                .OrderBy(e => e.OwnerId == null)
                .ThenBy(e => e.OwnerId == null ? e.Id : 0)
                .ThenBy(e => e.Name)
                .ToListAsync();

            return Results.Ok(exercises.Select(e => ToResponse(e, settings, OwnStep(steps, e.Id))).ToList());
        });

        // Add an exercise of your own, such as "Cable crossover"
        exerciseRoutes.MapPost("/", async (SaveExerciseRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var name = TrackerRules.CleanName(request.Name);
            if (name.Length is 0 or > 60)
            {
                return Results.ValidationProblem(NameError());
            }

            // Already in the list, or already yours? Then the answer says which exercise it is
            // (409 Conflict, with its id), so the site can simply pick that one.
            var existing = await FindByNameAsync(db, userId, name);
            if (existing is not null)
            {
                return NameTaken(existing);
            }

            var exercise = new Exercise
            {
                OwnerId = userId,
                Name = name,
                Muscle = request.Muscle,
                Equipment = request.Equipment ?? Equipment.Other,
                CreatedAt = DateTime.UtcNow,
            };
            db.Exercises.Add(exercise);
            await db.SaveChangesAsync();

            var settings = await TrackerSetup.EnsureAsync(db, userId);
            // 201 Created, with the new exercise's address in the Location header
            return Results.Created($"/api/exercises/{exercise.Id}", ToResponse(exercise, settings, null));
        });

        // Rename one of your own exercises, or change its group or equipment
        exerciseRoutes.MapPut("/{id:int}", async (int id, SaveExerciseRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var exercise = await FindVisibleAsync(db, userId, id);
            if (exercise is null)
            {
                return Results.NotFound();
            }
            if (exercise.OwnerId is null)
            {
                return Results.Problem(
                    "Built-in exercises can't be changed, but you can give one its own weight step.",
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var name = TrackerRules.CleanName(request.Name);
            if (name.Length is 0 or > 60)
            {
                return Results.ValidationProblem(NameError());
            }

            var existing = await FindByNameAsync(db, userId, name);
            if (existing is not null && existing.Id != exercise.Id)
            {
                return NameTaken(existing);
            }

            exercise.Name = name;
            exercise.Muscle = request.Muscle;
            exercise.Equipment = request.Equipment ?? Equipment.Other;
            await db.SaveChangesAsync();

            var settings = await TrackerSetup.EnsureAsync(db, userId);
            var steps = await LoadStepsAsync(db, userId);
            return Results.Ok(ToResponse(exercise, settings, OwnStep(steps, exercise.Id)));
        });

        // Give an exercise its own weight step, or { "weightStep": null } to go back to the
        // default. Works on built-in exercises too: the step is yours, the exercise stays shared.
        exerciseRoutes.MapPut("/{id:int}/step", async (int id, ExerciseStepRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var exercise = await FindVisibleAsync(db, userId, id);
            if (exercise is null)
            {
                return Results.NotFound();
            }
            if (request.WeightStep is decimal wanted && !TrackerRules.IsValidStep(wanted))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["weightStep"] = [TrackerRules.StepMessage],
                });
            }

            // Like Eloquent's updateOrCreate, or a delete when the step is cleared
            var step = await db.ExerciseSteps.FindAsync(userId, id);
            if (request.WeightStep is null)
            {
                if (step is not null)
                {
                    db.ExerciseSteps.Remove(step);
                }
            }
            else if (step is null)
            {
                db.ExerciseSteps.Add(new ExerciseStep { UserId = userId, ExerciseId = id, WeightStep = request.WeightStep.Value });
            }
            else
            {
                step.WeightStep = request.WeightStep.Value;
            }
            await db.SaveChangesAsync();

            var settings = await TrackerSetup.EnsureAsync(db, userId);
            return Results.Ok(ToResponse(exercise, settings, request.WeightStep));
        });

        return app;
    }

    // Your own weight steps, by exercise id
    public static Task<Dictionary<int, decimal>> LoadStepsAsync(AppDbContext db, string userId) =>
        db.ExerciseSteps
            .Where(s => s.UserId == userId)
            .ToDictionaryAsync(s => s.ExerciseId, s => s.WeightStep);

    // An exercise's own step, or null if it uses the default for its equipment
    public static decimal? OwnStep(Dictionary<int, decimal> steps, int exerciseId) =>
        steps.TryGetValue(exerciseId, out var step) ? step : null;

    private static ExerciseResponse ToResponse(Exercise exercise, TrackerSettings settings, decimal? ownStep) => new(
        exercise.Id,
        exercise.Name,
        exercise.Muscle,
        exercise.Equipment,
        IsOwn: exercise.OwnerId is not null,
        WeightStep: ownStep ?? settings.StepFor(exercise.Equipment),
        HasOwnStep: ownStep is not null);

    // A built-in exercise or one of yours. Someone else's exercise counts as not found.
    private static Task<Exercise?> FindVisibleAsync(AppDbContext db, string userId, int id) =>
        db.Exercises.FirstOrDefaultAsync(e => e.Id == id && (e.OwnerId == null || e.OwnerId == userId));

    // A built-in exercise or one of yours with this name, whatever the upper and lower case
    private static Task<Exercise?> FindByNameAsync(AppDbContext db, string userId, string name)
    {
        var lowerName = name.ToLowerInvariant();
        return db.Exercises.FirstOrDefaultAsync(e =>
            (e.OwnerId == null || e.OwnerId == userId) && e.Name.ToLower() == lowerName);
    }

    private static Dictionary<string, string[]> NameError() => new()
    {
        ["name"] = ["Give the exercise a name of up to 60 characters."],
    };

    private static IResult NameTaken(Exercise existing) => Results.Problem(
        $"There's already an exercise called {existing.Name}.",
        statusCode: StatusCodes.Status409Conflict,
        extensions: new Dictionary<string, object?> { ["exerciseId"] = existing.Id });
}
