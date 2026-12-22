using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CyPersonalWebsite.Api.Data;

// The sports a session of type Activity can be. Saved as a word ("MuayThai"), so a new one can join
// at any place without a migration: give it a line here, its details below, and its checks in
// Endpoints/ActivityRules.cs.
public enum Sport
{
    Badminton,
    Swimming,
    MuayThai,
    Cycling,
    Yoga,
    // One of the member's own activities (OwnActivity, below)
    Other,
}

// How hard it felt. Optional.
public enum Effort
{
    Easy,
    Moderate,
    Hard,
}

public enum BadmintonFormat
{
    Singles,
    Doubles,
    Mixed,
}

// Where a swim was. In a pool the distance is worked out from the laps; open water has no laps.
public enum SwimPlace
{
    Pool25,
    Pool50,
    OpenWater,
}

public enum SwimStroke
{
    Freestyle,
    Breaststroke,
    Backstroke,
    Butterfly,
    Mixed,
}

public enum MuayThaiWork
{
    Pads,
    HeavyBag,
    Drills,
    Clinch,
    Sparring,
    Conditioning,
}

public enum RidePlace
{
    Outdoors,
    // A stationary bike or a spin class
    Indoor,
}

public enum YogaStyle
{
    Hatha,
    Vinyasa,
    Yin,
    Power,
    Restorative,
}

public enum YogaFocus
{
    Hips,
    Hamstrings,
    Back,
    Shoulders,
    Core,
    Balance,
}

// The pictures an activity of your own can have. The site draws them.
public enum ActivityIcon
{
    Ball,
    Racket,
    Person,
    Water,
    Timer,
    Star,
}

// One badminton game's score, such as 21-17
public record GameScore(int You, int Them);

// What each sport records besides the time, length and effort. One class for every sport, where each
// one fills in only its own lines and the rest stay null. It's kept as JSON in one jsonb column
// (training_sessions.details), like a Laravel model with protected $casts = ['details' => 'array'],
// so a new sport's details need no new columns. Endpoints/ActivityRules.cs decides which lines belong
// to which sport. A swim's or ride's distance and a ride's climb aren't here: they use the same
// distance_m and elevation_gain_m columns as runs and hikes, so SQL and the records can use them.
public record ActivityDetails(
    // Badminton. Won and lost are worked out from the games, never sent.
    BadmintonFormat? Format = null,
    List<GameScore>? Games = null,
    // Swimming. A lap is one length of the pool.
    SwimPlace? Pool = null,
    int? Laps = null,
    SwimStroke? Stroke = null,
    // Muay Thai
    List<MuayThaiWork>? Work = null,
    int? Rounds = null,
    int? RoundMinutes = null,
    // Cycling
    RidePlace? Ride = null,
    // Yoga
    YogaStyle? Style = null,
    List<YogaFocus>? Focus = null)
{
    // How the column's JSON is written: words for the choices, and nothing for the lines that are null
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static ActivityDetails FromJson(string json) => JsonSerializer.Deserialize<ActivityDetails>(json, Json) ?? new();
}

// An activity a member added because the list doesn't have it, such as "Pickleball". One row in
// "own_activities". Only they see it in their list; a session they share shows its name.
public class OwnActivity
{
    public int Id { get; set; }

    public string UserId { get; set; } = "";

    [MaxLength(40)]
    public string Name { get; set; } = "";

    public ActivityIcon Icon { get; set; }

    // Always stored in UTC
    public DateTime CreatedAt { get; set; }

    // When the member took it off their list, or null while it's on it. The row stays, so old sessions
    // keep their name, like Laravel's SoftDeletes with deleted_at. Adding the same name puts it back.
    public DateTime? RemovedAt { get; set; }
}
