using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using CyPersonalWebsite.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// Where a member's coach's note stands, for the site to know what to show on Home:
// notAsked: never chose, so the site offers the note; off: said no, show nothing;
// ready: here's the note; restWeek: nothing logged last week, the site says something kind itself;
// unavailable: no note this time (the model failed or the day's limit was reached), show nothing.
public enum CoachNoteStatus
{
    NotAsked,
    Off,
    Ready,
    RestWeek,
    Unavailable,
}

// The note for the last finished week (WeekStart is its Monday, WeekEnd its Sunday). Note and Tip are
// only there when it's ready, and Language is the language they're in. RewritesLeft is for the site's owner, who can have it written again a few
// times a day; it's 0 for everyone else.
public record CoachNoteResponse(
    CoachNoteStatus Status,
    DateOnly WeekStart,
    DateOnly WeekEnd,
    string? Note,
    string? Tip,
    string? Language,
    int RewritesLeft);

// Turning the note on or off: PUT /api/settings/coach-note with { "on": true }
public record CoachNoteSetting(bool On);

public static class CoachNoteEndpoints
{
    // How many times a day the owner can have the note written again
    public const int RewritesPerDay = 3;

    public static IEndpointRouteBuilder MapCoachNoteEndpoints(this IEndpointRouteBuilder app)
    {
        // Your note for last week. The first time you ask in a week, it's written then (a few seconds);
        // after that it comes from the database. Always 200: the status says what to show.
        // ?language=en or zh asks for it in the language the site is in; without it, it's your account's.
        // A note saved in the other language is translated the first time (a few seconds again), then kept.
        app.MapGet("/api/coach-note", async (string? language, ClaimsPrincipal user, AppDbContext db, CoachNoteWriter writer) =>
        {
            var userId = user.GetUserId();
            var settings = await TrackerSetup.EnsureAsync(db, userId);
            var monday = LastWeek();
            var owner = user.IsInRole(SiteOwner.Role);

            if (!settings.CoachNoteOn)
            {
                var status = settings.CoachNoteAnsweredAt is null ? CoachNoteStatus.NotAsked : CoachNoteStatus.Off;
                return Results.Ok(Empty(status, monday));
            }

            var wanted = await LanguageAsync(db, userId, language);
            var note = await db.CoachNotes.FirstOrDefaultAsync(n => n.UserId == userId && n.WeekStart == monday);
            if (note is not null)
            {
                if (note.Language != wanted && note.TranslatedLanguage != wanted)
                {
                    await writer.TranslateAsync(note, wanted);
                }
                return Results.Ok(Ready(note, wanted, owner));
            }

            var (result, written) = await writer.WriteAsync(userId, monday, Math.Clamp(settings.WeeklyTarget, 1, 14), wanted);
            return Results.Ok(result == CoachWriteResult.Written ? Ready(written!, wanted, owner) : Empty(Status(result), monday));
        }).RequireAuthorization().RequireRateLimiting("coach");

        // The owner only: write last week's note again, for showing the feature (3 times a day)
        app.MapPost("/api/coach-note/rewrite", async (string? language, ClaimsPrincipal user, AppDbContext db, CoachNoteWriter writer) =>
        {
            var userId = user.GetUserId();
            var settings = await TrackerSetup.EnsureAsync(db, userId);
            if (!settings.CoachNoteOn)
            {
                return Results.Problem("Turn on the coach's note first.", statusCode: StatusCodes.Status400BadRequest);
            }

            var monday = LastWeek();
            var note = await db.CoachNotes.FirstOrDefaultAsync(n => n.UserId == userId && n.WeekStart == monday);
            if (note is not null && RewritesLeft(note) == 0)
            {
                return Results.Problem(
                    $"You can write it again {RewritesPerDay} times a day. Try again tomorrow.",
                    statusCode: StatusCodes.Status429TooManyRequests);
            }

            var wanted = await LanguageAsync(db, userId, language);
            var (result, written) = await writer.WriteAsync(userId, monday, Math.Clamp(settings.WeeklyTarget, 1, 14), wanted, note);
            if (result == CoachWriteResult.RestWeek)
            {
                return Results.Ok(Empty(CoachNoteStatus.RestWeek, monday));
            }
            if (result != CoachWriteResult.Written)
            {
                return Results.Problem("Couldn't write a new note just now. Try again later.", statusCode: StatusCodes.Status502BadGateway);
            }

            // Only a rewrite that worked counts towards the day's three
            if (note is not null)
            {
                var today = MalaysiaTime.Today();
                written!.RewritesThatDay = written.RewrittenOn == today ? written.RewritesThatDay + 1 : 1;
                written.RewrittenOn = today;
                await db.SaveChangesAsync();
            }
            return Results.Ok(Ready(written!, wanted, owner: true));
        }).RequireAuthorization(SiteOwner.Policy).RequireRateLimiting("coach");

        // Turn the note on or off. Either answer hides the offer on Home; off also deletes your saved notes.
        app.MapPut("/api/settings/coach-note", async (CoachNoteSetting request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var settings = await TrackerSetup.EnsureAsync(db, userId);
            settings.CoachNoteOn = request.On;
            settings.CoachNoteAnsweredAt = DateTime.UtcNow;
            settings.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            if (!request.On)
            {
                // DELETE ... WHERE user_id = ..., in one statement, like ->where(...)->delete() in Laravel
                await db.CoachNotes.Where(n => n.UserId == userId).ExecuteDeleteAsync();
            }
            return Results.Ok(new CoachNoteSetting(settings.CoachNoteOn));
        }).RequireAuthorization();

        return app;
    }

    // The Monday of last week: the last week that's finished
    private static DateOnly LastWeek() => MalaysiaTime.WeekOf(MalaysiaTime.Today()).AddDays(-7);

    // The language to answer in: the one asked for, or the account's when nothing (or nonsense) was asked
    private static async Task<string> LanguageAsync(AppDbContext db, string userId, string? asked) =>
        Languages.Clean(asked) ?? await db.Users.Where(u => u.Id == userId).Select(u => u.Language).FirstAsync();

    private static int RewritesLeft(CoachNote note) =>
        Math.Max(0, RewritesPerDay - (note.RewrittenOn == MalaysiaTime.Today() ? note.RewritesThatDay : 0));

    // The note in the language asked for when there is one, else as it was written
    private static CoachNoteResponse Ready(CoachNote note, string language, bool owner)
    {
        var translated = note.Language != language && note.TranslatedLanguage == language;
        return new(
            CoachNoteStatus.Ready,
            note.WeekStart,
            note.WeekStart.AddDays(6),
            translated ? note.TranslatedText : note.Text,
            translated ? note.TranslatedTip : note.Tip,
            translated ? language : note.Language,
            owner ? RewritesLeft(note) : 0);
    }

    private static CoachNoteResponse Empty(CoachNoteStatus status, DateOnly monday) =>
        new(status, monday, monday.AddDays(6), null, null, null, 0);

    private static CoachNoteStatus Status(CoachWriteResult result) =>
        result == CoachWriteResult.RestWeek ? CoachNoteStatus.RestWeek : CoachNoteStatus.Unavailable;
}
