using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// What the "I trained today" button sends. Date is the Malaysian day, for a day you forgot; left out,
// it's today. ClientId works as for any session: sent twice, it's saved once. Activity is what you did;
// left out, it only says that you trained.
public record TrainedRequest(Guid ClientId, DateOnly? Date = null, TrainedActivity? Activity = null);

// What you did: { "type": "gym" }, { "type": "activity", "sport": "badminton" }, or one of your own,
// { "type": "activity", "sport": "other", "ownActivityId": 3 }
public record TrainedActivity(SessionType? Type, Sport? Sport = null, int? OwnActivityId = null);

// "I trained today": says you exercised that day and what you did, with nothing else about it. It's a
// session of type Trained with no end time, so it counts towards the weekly target, the streak and the
// activity grid like any other, and has nothing that could set a record. Only you see it unless you
// change that.
//
// The weekly target counts sessions, so the same training must not count twice. Two rules keep it right:
// - You can't add one for something the day already has, such as Badminton on a day with a badminton
//   session. Badminton and then the gym are two sessions, as when you log them in full. One that doesn't
//   say what you did needs a day with nothing on it.
// - A later session for the same thing takes its place (ReplaceAsync), and any session takes the place of
//   one that doesn't say.
// Undo is DELETE /api/sessions/{id}.
public static class TrainedEndpoints
{
    // The site shows its own words for this type, in the member's language
    private const string Title = "Trained";

    public static IEndpointRouteBuilder MapTrainedEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/sessions/trained", async (TrainedRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var today = MalaysiaTime.Today();
            var day = request.Date ?? today;
            var errors = new Dictionary<string, string[]>();
            if (request.ClientId == Guid.Empty)
            {
                errors["clientId"] = ["The session needs the id the phone gave it."];
            }
            if (day.Year < 2020 || day > today)
            {
                errors["date"] = ["Pick a day from 2020 up to today."];
            }
            var activity = request.Activity;
            if (activity is not null && !await IsValidAsync(db, userId, activity))
            {
                errors["activity"] = ["Choose the activity."];
            }
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            await TrackerSetup.EnsureAsync(db, userId);
            await using var transaction = await db.Database.BeginTransactionAsync();
            // Two taps at once, say on a phone and a computer, take turns here, so the second one sees the
            // first one's session. Like ->lockForUpdate() in Laravel: it holds this member's settings row
            // until the transaction ends.
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM tracker_settings WHERE user_id = {userId} FOR UPDATE");

            var savedId = await db.TrainingSessions
                .Where(s => s.UserId == userId && s.ClientId == request.ClientId)
                .Select(s => (int?)s.Id)
                .FirstOrDefaultAsync();
            if (savedId is int existingId)
            {
                return Results.Ok(await SessionEndpoints.LoadResponseAsync(db, userId, existingId));
            }

            var now = DateTime.UtcNow;
            var session = new TrainingSession
            {
                UserId = userId,
                ClientId = request.ClientId,
                Type = SessionType.Trained,
                Title = Title,
                TrainedAs = activity?.Type,
                Sport = activity?.Type == SessionType.Activity ? activity.Sport : null,
                OwnActivityId = activity?.Type == SessionType.Activity && activity.Sport == Sport.Other ? activity.OwnActivityId : null,
                // Now for today; noon for another day, as nobody said when
                StartedAt = day == today ? now : MalaysiaTime.StartOf(day).AddHours(12),
                Visibility = Visibility.Private,
                CreatedAt = now,
                UpdatedAt = now,
            };

            var sameDay = await OnDay(db.TrainingSessions, userId, day).AsNoTracking().OrderBy(s => s.Id).ToListAsync();
            var taken = session.TrainedAs is null ? sameDay.FirstOrDefault() : sameDay.Find(s => IsSame(s, session));
            if (taken is not null)
            {
                return Results.Problem(
                    "That day already has a session.",
                    statusCode: StatusCodes.Status409Conflict,
                    extensions: new Dictionary<string, object?> { ["sessionId"] = taken.Id });
            }

            db.TrainingSessions.Add(session);
            await db.SaveChangesAsync();
            await ReplaceAsync(db, session);
            await transaction.CommitAsync();

            return Results.Created($"/api/sessions/{session.Id}", await SessionEndpoints.LoadResponseAsync(db, userId, session.Id));
        }).RequireAuthorization();

        return app;
    }

    // Takes away the day's "I trained today" once a session for the same thing is saved on it, or one that
    // doesn't say what it was, so the training counts once. Any comments you wrote on it move to the
    // session. Call it in the transaction that saves the session.
    internal static async Task ReplaceAsync(AppDbContext db, TrainingSession session)
    {
        var trained = await OnDay(db.TrainingSessions, session.UserId, MalaysiaTime.DateOf(session.StartedAt))
            .AsNoTracking()
            .Where(s => s.Type == SessionType.Trained && s.Id != session.Id)
            .ToListAsync();
        var replaced = trained.Where(s => s.TrainedAs is null || IsSame(s, session)).Select(s => s.Id).ToList();
        if (replaced.Count == 0)
        {
            return;
        }
        await db.SessionComments
            .Where(c => replaced.Contains(c.SessionId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.SessionId, session.Id));
        await db.TrainingSessions.Where(s => replaced.Contains(s.Id)).ExecuteDeleteAsync();
    }

    // Whether two sessions are the same thing: both gym, both badminton, or the same one of your own
    // activities, whether they were logged in full or not
    private static bool IsSame(TrainingSession a, TrainingSession b) =>
        (a.TrainedAs ?? a.Type) == (b.TrainedAs ?? b.Type) && a.Sport == b.Sport && a.OwnActivityId == b.OwnActivityId;

    // A kind of session, with its sport when it's another sport, and with which one when it's your own
    private static async Task<bool> IsValidAsync(AppDbContext db, string userId, TrainedActivity activity) => activity switch
    {
        { Type: null or SessionType.Trained } => false,
        { Type: SessionType.Activity, Sport: null } => false,
        // One you took off your list still works, as when saving a session (ActivityRules)
        { Type: SessionType.Activity, Sport: Sport.Other } =>
            await db.OwnActivities.AnyAsync(a => a.Id == activity.OwnActivityId && a.UserId == userId),
        _ => true,
    };

    // One member's sessions that started on a Malaysian day
    private static IQueryable<TrainingSession> OnDay(IQueryable<TrainingSession> sessions, string userId, DateOnly day)
    {
        var start = MalaysiaTime.StartOf(day);
        var end = MalaysiaTime.StartOf(day.AddDays(1));
        return sessions.Where(s => s.UserId == userId && s.StartedAt >= start && s.StartedAt < end);
    }
}
