using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Data;

// Gets an account ready the first time it uses the tracker: default settings, plus its
// own Push, Pull and Leg days. It runs on first use rather than at sign-up, so accounts
// made before the tracker existed (like yours) are set up too.
public static class TrackerSetup
{
    // Your settings, after setting the account up if this is its first visit
    public static async Task<TrackerSettings> EnsureAsync(AppDbContext db, string userId)
    {
        var settings = await db.TrackerSettings.FindAsync(userId);
        if (settings is not null)
        {
            return settings;
        }

        var now = DateTime.UtcNow;
        settings = new TrackerSettings { UserId = userId, UpdatedAt = now };
        db.TrackerSettings.Add(settings);

        // The starter workouts point at built-in exercises, found by name
        var names = StarterWorkouts.All.SelectMany(workout => workout.Exercises).Distinct().ToList();
        var exerciseIds = await db.Exercises
            .Where(e => e.OwnerId == null && names.Contains(e.Name))
            .ToDictionaryAsync(e => e.Name, e => e.Id);

        for (var i = 0; i < StarterWorkouts.All.Length; i++)
        {
            var starter = StarterWorkouts.All[i];
            db.Workouts.Add(new Workout
            {
                UserId = userId,
                Name = starter.Name,
                Position = i,
                IsStarter = true,
                CreatedAt = now,
                UpdatedAt = now,
                Exercises = starter.Exercises
                    .Select((name, position) => new WorkoutExercise { ExerciseId = exerciseIds[name], Position = position })
                    .ToList(),
            });
        }

        try
        {
            // The settings and the three workouts are saved together, in one transaction
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Another request set this account up at the same moment, so a settings row
            // is already there. Forget what this request added and use that one.
            db.ChangeTracker.Clear();
            settings = await db.TrackerSettings.SingleAsync(s => s.UserId == userId);
        }

        return settings;
    }
}
