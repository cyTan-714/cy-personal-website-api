namespace CyPersonalWebsite.Api.Data;

// The workouts every account starts with, by exercise name (the names must match
// StarterExercises.cs). Each account gets its own copy (see TrackerSetup.cs), so
// renaming or changing yours doesn't touch anyone else's.
public static class StarterWorkouts
{
    public record Template(string Name, string[] Exercises);

    public static Template[] All { get; } =
    [
        new("Push day", ["Bench press", "Incline dumbbell press", "Overhead press", "Lateral raise", "Triceps pushdown"]),
        new("Pull day", ["Deadlift", "Lat pulldown", "Barbell row", "Seated cable row", "Face pull"]),
        new("Leg day", ["Squat", "Romanian deadlift", "Leg press", "Calf raise"]),
    ];
}
