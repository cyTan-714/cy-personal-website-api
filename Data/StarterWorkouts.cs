namespace CyPersonalWebsite.Api.Data;

// Templates for a new workout, by exercise name (the names must match StarterExercises.cs).
// GET /api/workouts/starters sends them, and the workout editor can start from one; saving makes
// a workout of your own, so changing it doesn't touch anyone else's. Accounts set up before new
// accounts started empty were given a copy of each (IsStarter on Workout). Each comes with its
// cover (Data/WorkoutCovers.cs), so a workout started from one gets it too.
public static class StarterWorkouts
{
    public record Template(string Name, string Cover, string[] Exercises);

    public static Template[] All { get; } =
    [
        new("Push day", "chest", ["Bench press", "Incline dumbbell press", "Overhead press", "Lateral raise", "Triceps pushdown"]),
        new("Pull day", "back", ["Deadlift", "Lat pulldown", "Barbell row", "Seated cable row", "Face pull"]),
        new("Leg day", "legs", ["Squat", "Romanian deadlift", "Leg press", "Calf raise"]),
    ];
}
