using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Data;

// The kind of session. Bouldering joins in Phase 2, runs and hikes later.
public enum SessionType
{
    Gym,
}

// Who can see a session. Private comes first on purpose: it's the value an enum gets
// when nothing is set, so a session sent without a choice stays hidden.
public enum Visibility
{
    // Only you
    Private,
    // Your public page shows the date, time and totals
    Summary,
    // Your public page shows every exercise and set
    Public,
}

// One training session, such as Thursday's push day. One row in "training_sessions",
// with its exercises in "session_exercises" and their sets in "session_sets".
public class TrainingSession
{
    public int Id { get; set; }

    public string UserId { get; set; } = "";

    // A random id the phone gives the session when you start it, or start adding a past one.
    // The phone keeps the session until the server has saved it, and if it sends it twice
    // (say the first answer never arrived), this id shows it's the same session, so it's saved once.
    public Guid ClientId { get; set; }

    public SessionType Type { get; set; }

    // The workout it was started from. Null if there wasn't one, or it was deleted since.
    public int? WorkoutId { get; set; }

    // The workout's name at the time, so the history still says "Push day" after a rename
    [MaxLength(60)]
    public string Title { get; set; } = "";

    // Always stored in UTC. For a session added afterwards, these are the times you entered.
    public DateTime StartedAt { get; set; }

    // Null when you added the session afterwards and didn't remember how long it took.
    // The site then shows it without a length.
    public DateTime? EndedAt { get; set; }

    public Visibility Visibility { get; set; }

    [MaxLength(1000)]
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public List<SessionExercise> Exercises { get; set; } = [];
}

// One exercise done in a session
public class SessionExercise
{
    public int Id { get; set; }

    public int SessionId { get; set; }
    public TrainingSession Session { get; set; } = null!;

    public int ExerciseId { get; set; }
    public Exercise Exercise { get; set; } = null!;

    // Its place in the session, from 0
    public int Position { get; set; }

    // How it felt, form cues and so on
    [MaxLength(500)]
    public string? Note { get; set; }

    public List<SessionSet> Sets { get; set; } = [];
}

// One set: a weight lifted for a number of reps
public class SessionSet
{
    public int Id { get; set; }

    public int SessionExerciseId { get; set; }
    public SessionExercise SessionExercise { get; set; } = null!;

    // Its place in the exercise, from 0
    public int Position { get; set; }

    // For dumbbells, the weight of one dumbbell. numeric(6, 2) holds up to 9999.99.
    [Precision(6, 2)]
    public decimal WeightKg { get; set; }

    public int Reps { get; set; }

    // Ticked off. Sets that weren't done don't count towards totals or records.
    public bool Done { get; set; }
}
