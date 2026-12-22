using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// What the "I trained today" button sends. Date is the Malaysian day, for a day you forgot; left out,
// it's today. ClientId works as for any session: sent twice, it's saved once.
public record TrainedRequest(Guid ClientId, DateOnly? Date = null);

// "I trained today": one tap says you exercised that day, with nothing else about it. It's a session of
// type Trained with no end time, so it counts towards the weekly target, the streak and the activity
// grid like any other, and has nothing that could set a record. Only you see it unless you change that.
//
// The weekly target counts sessions, not days, so two rules keep it right: a day gets one only while it
// has no session at all, and logging a real session on that day takes its place (ReplaceAsync).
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

            var taken = await OnDay(db.TrainingSessions, userId, day)
                .OrderBy(s => s.Id)
                .Select(s => (int?)s.Id)
                .FirstOrDefaultAsync();
            if (taken is int sessionId)
            {
                return Results.Problem(
                    "That day already has a session.",
                    statusCode: StatusCodes.Status409Conflict,
                    extensions: new Dictionary<string, object?> { ["sessionId"] = sessionId });
            }

            var now = DateTime.UtcNow;
            var session = new TrainingSession
            {
                UserId = userId,
                ClientId = request.ClientId,
                Type = SessionType.Trained,
                Title = Title,
                // Now for today; noon for another day, as nobody said when
                StartedAt = day == today ? now : MalaysiaTime.StartOf(day).AddHours(12),
                Visibility = Visibility.Private,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.TrainingSessions.Add(session);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();

            return Results.Created($"/api/sessions/{session.Id}", await SessionEndpoints.LoadResponseAsync(db, userId, session.Id));
        }).RequireAuthorization();

        return app;
    }

    // Takes away the day's "I trained today" once a real session is saved on it, so the day counts once.
    // Any comments you wrote on it move to the session. Call it in the transaction that saves the session.
    internal static async Task ReplaceAsync(AppDbContext db, TrainingSession session)
    {
        var trainedId = await OnDay(db.TrainingSessions, session.UserId, MalaysiaTime.DateOf(session.StartedAt))
            .Where(s => s.Type == SessionType.Trained)
            .Select(s => (int?)s.Id)
            .FirstOrDefaultAsync();
        if (trainedId is null)
        {
            return;
        }
        await db.SessionComments
            .Where(c => c.SessionId == trainedId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.SessionId, session.Id));
        await db.TrainingSessions.Where(s => s.Id == trainedId).ExecuteDeleteAsync();
    }

    // One member's sessions that started on a Malaysian day
    private static IQueryable<TrainingSession> OnDay(IQueryable<TrainingSession> sessions, string userId, DateOnly day)
    {
        var start = MalaysiaTime.StartOf(day);
        var end = MalaysiaTime.StartOf(day.AddDays(1));
        return sessions.Where(s => s.UserId == userId && s.StartedAt >= start && s.StartedAt < end);
    }
}
