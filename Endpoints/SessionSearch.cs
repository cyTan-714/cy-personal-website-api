using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// Where a searched word was found in a session. JSON sends it as a word: "exercise", "place" and so on.
public enum MatchKind
{
    Exercise,
    Place,
    // One of your own activities
    Activity,
    // A note or a comment you wrote
    Note,
}

// Why a session is in the search's answer, for the line under its title: the exercise with its heaviest done
// set, the place, your own activity's name, or the piece of a note around the word. An exercise's Text is its
// name as it's stored, which the site shows in your language, like everywhere else.
public record SessionMatch(MatchKind Kind, string Text, decimal? WeightKg = null, int? Reps = null);

// How many sessions a month has: { "month": "2026-12", "count": 11 }
public record MonthCount(string Month, int Count);

// What you typed in History's search box (Part 144). Every word has to be somewhere in the session, in any
// letter case: in its title, an exercise, the place, your own activity's name, or a note or comment you
// wrote. So "bench bangsar" finds a session with both, wherever they are.
//
// The built-in exercises are stored in English and translated on the site, so the site also sends the stored
// names whose translation fits what you typed: ?q=卧推&name=Bench press. One of those is a match by itself.
public record SessionSearch(string[] Words, string[] BuiltInNames)
{
    public const int MaxLength = 60;
    public const int MaxNames = 100;
    private const int SnippetLength = 80;

    // Null when nothing was typed, which means every session
    internal static SessionSearch? Read(string? text, string[]? names)
    {
        // PostgreSQL's text can't hold the character \0, and answers a query that has one with an error.
        // Without a separator, Split cuts at every kind of space, also the wide one from Chinese keyboards.
        var words = (text ?? "").Replace('\0', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? null : new SessionSearch(words, (names ?? []).Where(name => !name.Contains('\0')).ToArray());
    }

    // The search as part of the SQL query: one WHERE for each word, so all of them must match. ILike is
    // PostgreSQL's LIKE that ignores letter case.
    internal IQueryable<TrainingSession> Filter(IQueryable<TrainingSession> sessions)
    {
        foreach (var word in Words)
        {
            var pattern = Pattern(word);
            sessions = sessions.Where(s =>
                EF.Functions.ILike(s.Title, pattern, "\\")
                || s.Exercises.Any(se => EF.Functions.ILike(se.Exercise.Name, pattern, "\\")
                    || (se.Exercise.OwnerId == null && BuiltInNames.Contains(se.Exercise.Name))
                    || (se.Note != null && EF.Functions.ILike(se.Note, pattern, "\\")))
                || (s.Place != null && EF.Functions.ILike(s.Place.Name + " " + (s.Place.Branch ?? ""), pattern, "\\"))
                || (s.OwnActivity != null && EF.Functions.ILike(s.OwnActivity.Name, pattern, "\\"))
                || (s.Note != null && EF.Functions.ILike(s.Note, pattern, "\\"))
                || s.Climbs.Any(c => c.Note != null && EF.Functions.ILike(c.Note, pattern, "\\"))
                // Only the owner's own words, also once other people can comment
                || s.Comments.Any(c => c.UserId == s.UserId && EF.Functions.ILike(c.Text, pattern, "\\")));
        }
        return sessions;
    }

    // Why this session was found. Something with every word wins over something with only one of them. Null
    // when the title says it all, as the list already shows the title. Comments are your own, oldest first.
    internal SessionMatch? MatchOf(TrainingSession session, IEnumerable<string> comments)
    {
        var notes = session.Exercises.OrderBy(se => se.Position).Select(se => se.Note)
            .Concat(session.Climbs.OrderBy(c => c.Position).Select(c => c.Note))
            .Prepend(session.Note)
            .Concat(comments)
            .OfType<string>()
            .ToList();

        if (Words.All(word => Has(session.Title, word)))
        {
            return null;
        }
        return Find(session, notes, text => Words.All(word => Has(text, word)))
            ?? Find(session, notes, text => Words.Any(word => Has(text, word)));
    }

    // The first thing that fits, in the order a member would look for it
    private SessionMatch? Find(TrainingSession session, List<string> notes, Func<string, bool> fits)
    {
        var exercise = session.Exercises
            .OrderBy(se => se.Position)
            .FirstOrDefault(se => fits(se.Exercise.Name)
                || (se.Exercise.OwnerId == null && BuiltInNames.Contains(se.Exercise.Name)));
        if (exercise is not null)
        {
            var best = exercise.Sets.Where(set => set.Done).OrderByDescending(set => set.WeightKg).ThenByDescending(set => set.Reps).FirstOrDefault();
            return new SessionMatch(MatchKind.Exercise, exercise.Exercise.Name, best?.WeightKg, best?.Reps);
        }

        if (session.Place is { } place)
        {
            var name = place.Branch is null ? place.Name : $"{place.Name} {place.Branch}";
            if (fits(name))
            {
                return new SessionMatch(MatchKind.Place, name);
            }
        }

        if (session.OwnActivity is { } activity && fits(activity.Name))
        {
            return new SessionMatch(MatchKind.Activity, activity.Name);
        }

        return notes.FirstOrDefault(fits) is { } note ? new SessionMatch(MatchKind.Note, Snippet(note)) : null;
    }

    private static bool Has(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);

    // The word as a LIKE pattern: anywhere in the text. A typed % or _ means itself, not "anything".
    internal static string Pattern(string word) =>
        "%" + word.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    // A long note cut to the part around the first word found, with … where something is left out
    private string Snippet(string note)
    {
        var text = string.Join(' ', note.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length <= SnippetLength)
        {
            return text;
        }
        var found = Words.Select(word => text.IndexOf(word, StringComparison.OrdinalIgnoreCase)).Where(index => index >= 0).DefaultIfEmpty(0).Min();
        var start = Math.Clamp(found - 20, 0, text.Length - SnippetLength);
        var end = start + SnippetLength;
        // An emoji is two chars in C#, so never start or end in the middle of one
        if (char.IsLowSurrogate(text[start]))
        {
            start++;
        }
        if (end < text.Length && char.IsLowSurrogate(text[end]))
        {
            end--;
        }
        return (start > 0 ? "…" : "") + text[start..end].Trim() + (end < text.Length ? "…" : "");
    }
}
