using System.ComponentModel.DataAnnotations;

namespace CyPersonalWebsite.Api.Data;

// A member's weekly coach's note (Part 109): a few sentences an AI model wrote about one finished week,
// and one suggestion for the next. One row in "coach_notes" per member and week, written the first time
// the member opens Home that week and then read from here, so the model is asked once a week at most.
// Like caching an expensive result in a table rather than in Laravel's Cache.
//
// Only the member it's about ever gets it, and it goes when they turn the note off or delete the account.
public class CoachNote
{
    public const int TextMaxLength = 600;
    public const int TipMaxLength = 300;

    public int Id { get; set; }

    public string UserId { get; set; } = "";

    // The Monday of the week it's about, in Malaysian days like the dashboard's weeks
    public DateOnly WeekStart { get; set; }

    // The language it was written in, the one the member read the site in (Data/Languages.cs)
    [MaxLength(Languages.MaxLength)]
    public string Language { get; set; } = Languages.English;

    [MaxLength(TextMaxLength)]
    public string Text { get; set; } = "";

    [MaxLength(TipMaxLength)]
    public string Tip { get; set; } = "";

    // Which model wrote it (Groq:Model), so an old note still says where it came from
    [MaxLength(60)]
    public string Model { get; set; } = "";

    // When the model wrote it, in UTC. A rewrite moves it, so the daily limit counts rewrites too.
    public DateTime CreatedAt { get; set; }

    // The site owner can have the note written again, a few times a day (for showing it off): the
    // Malaysian day of the last rewrite, and how many there were that day
    public DateOnly? RewrittenOn { get; set; }

    public int RewritesThatDay { get; set; }

    // The same note in the site's other language (Part 155), all null until the member first asks for it
    // there. It's translated once and kept beside the original, so switching back and forth is instant and
    // always says the same thing. A rewrite empties these. TranslatedAt counts towards the daily limit.
    [MaxLength(Languages.MaxLength)]
    public string? TranslatedLanguage { get; set; }

    [MaxLength(TextMaxLength)]
    public string? TranslatedText { get; set; }

    [MaxLength(TipMaxLength)]
    public string? TranslatedTip { get; set; }

    public DateTime? TranslatedAt { get; set; }
}
