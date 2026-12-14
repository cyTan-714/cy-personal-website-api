using System.ComponentModel.DataAnnotations;

namespace CyPersonalWebsite.Api.Data;

// A workout you start sessions from, such as "Push day": a name and an ordered list
// of exercises. One row in "workouts", with its exercises in "workout_exercises".
public class Workout
{
    public int Id { get; set; }

    public string UserId { get; set; } = "";

    [MaxLength(60)]
    public string Name { get; set; } = "";

    // Its place in your list of workouts, from 0
    public int Position { get; set; }

    // True for the Push, Pull and Leg days every account starts with
    public bool IsStarter { get; set; }

    // The picture on its card, a key from Data/WorkoutCovers.cs such as "chest", or null for a plain card
    [MaxLength(WorkoutCovers.MaxLength)]
    public string? Cover { get; set; }

    // Always stored in UTC
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    // The exercises, in the order you do them. A navigation property: like a hasMany
    // relationship in Eloquent, EF fills it in when a query asks for it with Include().
    public List<WorkoutExercise> Exercises { get; set; } = [];
}

// One exercise in a workout
public class WorkoutExercise
{
    public int Id { get; set; }

    public int WorkoutId { get; set; }

    public int ExerciseId { get; set; }
    public Exercise Exercise { get; set; } = null!;

    // Its place in the workout, from 0
    public int Position { get; set; }
}
