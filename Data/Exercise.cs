using System.ComponentModel.DataAnnotations;

namespace CyPersonalWebsite.Api.Data;

// The muscle group an exercise mainly works, for the filter chips in the exercise picker
public enum Muscle
{
    Chest,
    Back,
    Legs,
    Shoulders,
    Biceps,
    Triceps,
    Forearms,
    Core,
}

// What an exercise is done with. It decides the default weight step (see TrackerSettings),
// and a dumbbell weight counts twice in the volume, one dumbbell in each hand.
public enum Equipment
{
    Barbell,
    Dumbbell,
    Machine,
    Cable,
    Bodyweight,
    Other,
}

// One row in the "exercises" table. The built-in starter list (StarterExercises.cs)
// has no owner, and everyone sees it. An exercise you type in yourself belongs to you.
public class Exercise
{
    public int Id { get; set; }

    // Who it belongs to. Null for the built-in list.
    public string? OwnerId { get; set; }

    [MaxLength(60)]
    public string Name { get; set; } = "";

    // Null when you added your own exercise without picking a group
    public Muscle? Muscle { get; set; }

    public Equipment Equipment { get; set; }

    // Always stored in UTC
    public DateTime CreatedAt { get; set; }
}
