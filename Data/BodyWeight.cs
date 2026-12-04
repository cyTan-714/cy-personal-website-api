using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Data;

// Which way you want your body weight to go
public enum GoalDirection
{
    Gain,
    Lose,
    // Stay around a weight
    Keep,
}

// What you weighed on one day. One row in "weigh_ins". There's at most one per person and day,
// so weighing in again on the same day replaces it.
public class WeighIn
{
    public int Id { get; set; }

    public string UserId { get; set; } = "";

    // The day it's for: a date without a time, a Postgres "date" column
    public DateOnly Date { get; set; }

    // numeric(4, 1): up to 999.9, to one decimal place, like a bathroom scale shows it
    [Precision(4, 1)]
    public decimal WeightKg { get; set; }

    // Always stored in UTC
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

// Your body-weight goal: one row per account in "body_goals", keyed by your user id.
// The target is always the one you chose. The tracker never suggests an amount.
public class BodyGoal
{
    public string UserId { get; set; } = "";

    public GoalDirection Direction { get; set; }

    // The weight to reach, or to stay around when the direction is Keep
    [Precision(4, 1)]
    public decimal TargetKg { get; set; }

    // Where the goal started: your latest weigh-in when you set it, and its day
    [Precision(4, 1)]
    public decimal StartKg { get; set; }
    public DateOnly StartDate { get; set; }

    // Optional: the day you'd like to get there by
    public DateOnly? TargetDate { get; set; }

    // Always stored in UTC
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
