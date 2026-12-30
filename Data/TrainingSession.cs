using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Data;

// The kind of session. Saved as a word ("Run"), so new kinds can join at the end.
public enum SessionType
{
    // Exercises and sets, usually started from a workout
    Gym,
    // Boulder problems at a place, each with its grade, attempts and whether you sent it
    Bouldering,
    // A run: a distance and a time, and how much it climbed if you know
    Run,
    // A hike: the same as a run, with a slower pace and usually more climbing
    Hike,
    // Another sport, such as badminton or yoga: its Sport says which, with that sport's own details
    Activity,
    // "I trained today": only that the member exercised that day and, if they said, what they did
    // (TrainedAs), with nothing else about it, so the weekly target is right. See
    // Endpoints/TrainedEndpoints.cs for its rules.
    Trained,
}

// Who can see a session, from the most private to the most open. Members are people signed in to
// the site; visitors are everyone else. Every page that shows sessions to other people follows the
// same rule (see Endpoints/SessionAccess.cs).
//
// Private comes first on purpose: it's the value an enum gets when nothing is set, so a session sent
// without a choice stays hidden. The levels are saved and sent as words ("summary"), not numbers, so
// their order here can change without touching saved sessions.
public enum Visibility
{
    // Only you
    Private,
    // Members see everything; visitors don't see it at all
    Community,
    // "Public summary": visitors see the date, time and totals, and members see everything
    Summary,
    // Everyone sees everything: every exercise and set, or every problem
    Public,
}

// One training session, such as Thursday's push day or Wednesday's bouldering. One row in
// "training_sessions". A gym session has its exercises in "session_exercises" and their sets in
// "session_sets"; a bouldering session has its problems in "session_climbs". Comments on either
// kind are in "session_comments". Another sport keeps its details in one JSON column (see Details).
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

    // Bouldering only: where it was. Null for gym sessions.
    public int? PlaceId { get; set; }
    public Place? Place { get; set; }

    // Bouldering only: the grade system the problems are graded in. Usually the place's own,
    // but you can pick another. Null for gym sessions.
    public GradeSystem? GradeSystem { get; set; }

    // Runs and hikes: how far, in whole metres (6.21 km is 6210). A swim, a ride or an activity of your
    // own can have one too. Null for everything else, and when you didn't say.
    public int? DistanceM { get; set; }

    // Runs, hikes and rides: how many metres it went up in all, when known. Null when you didn't say,
    // which isn't the same as 0 (a flat run).
    public int? ElevationGainM { get; set; }

    // "I trained today" only: what kind of session it was, such as Gym or Run. For Activity, Sport and
    // OwnActivity below say which one. Null when you didn't say, and for every other type.
    public SessionType? TrainedAs { get; set; }

    // Activities only, from here to Details (see Data/Activities.cs): which sport it was
    public Sport? Sport { get; set; }

    // Which of your own activities it was, when Sport is Other
    public int? OwnActivityId { get; set; }
    public OwnActivity? OwnActivity { get; set; }

    // How hard it felt, if you said
    public Effort? Effort { get; set; }

    // The sport's own details, such as badminton's games. Never null for an activity, always for the others.
    public ActivityDetails? Details { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    // Gym sessions
    public List<SessionExercise> Exercises { get; set; } = [];

    // Bouldering sessions
    public List<SessionClimb> Climbs { get; set; } = [];

    public List<SessionComment> Comments { get; set; } = [];

    // Runs and hikes from a GPX file: the route (see SessionRoute.cs). Null for everything else, and for a
    // run or hike added by hand. Lists never load it; only GET /api/sessions/{id}/route does.
    public SessionRoute? Route { get; set; }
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

// The colour of a problem's holds. Each grade comes in several colours, so the colour tells
// problems of the same grade apart.
public enum HoldColour
{
    Red,
    Orange,
    Yellow,
    Green,
    Blue,
    Purple,
    Pink,
    Black,
    White,
}

// One boulder problem tried in a session: its grade, how many goes it took, and whether you sent
// it (climbed it from start to top). A send on the first go is a flash.
public class SessionClimb
{
    public int Id { get; set; }

    public int SessionId { get; set; }
    public TrainingSession Session { get; set; } = null!;

    // Its place in the session, from 0, in the order you logged them
    public int Position { get; set; }

    // A grade from the session's grade system, such as "6" (dots), "V4" or "6A+" (see Grading.cs)
    [MaxLength(10)]
    public string Grade { get; set; } = "";

    public int Attempts { get; set; }

    public bool Sent { get; set; }

    // Optional: you may not remember, or the holds may be a colour that isn't in the list
    public HoldColour? HoldColour { get; set; }

    // Beta, the crux, how it felt
    [MaxLength(500)]
    public string? Note { get; set; }
}

// A comment on a session, added after it's saved: how it felt the next day, what to try next time.
// The owner's own diary: only they write these and only they see them. What other members write is a
// SessionNote (Data/SessionNote.cs), in a table of its own.
public class SessionComment
{
    public int Id { get; set; }

    public int SessionId { get; set; }

    // Who wrote it
    public string UserId { get; set; } = "";

    [MaxLength(1000)]
    public string Text { get; set; } = "";

    // Always stored in UTC
    public DateTime CreatedAt { get; set; }
}
