using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// What the site sends to log your weight for a day: PUT /api/weight/2026-12-03 with { "weightKg": 61.4 }
public record WeighInRequest(decimal WeightKg);

// What the site sends to set your goal, e.g. { "direction": "gain", "targetKg": 65, "targetDate": "2027-06-30" }.
// TargetDate can be left out. The API never suggests a target: it only checks that yours fits the direction.
public record GoalRequest(GoalDirection? Direction, decimal TargetKg, DateOnly? TargetDate);

public record WeighInResponse(DateOnly Date, decimal WeightKg);

// A weigh-in on the chart. AverageKg is the average of your weigh-ins over the 7 days up to and
// including it, which the chart draws as a line.
public record WeightPoint(DateOnly Date, decimal WeightKg, decimal AverageKg);

// Your goal. StartKg and StartDate are the weigh-in it started from.
public record GoalResponse(GoalDirection Direction, decimal TargetKg, decimal StartKg, DateOnly StartDate, DateOnly? TargetDate);

// The body-weight page: your latest weigh-in and the one before it (for "+0.3 kg since Tuesday"),
// your goal, and your weigh-ins from From to To, oldest first, for the chart and the list
public record WeightResponse(
    int Days,
    DateOnly From,
    DateOnly To,
    WeighInResponse? Latest,
    WeighInResponse? Previous,
    GoalResponse? Goal,
    List<WeightPoint> Entries);

// Body weight: one weigh-in a day, and a goal. Days are Malaysian days (see MalaysiaTime.cs).
public static class WeightEndpoints
{
    // The chart covers the last 12 weeks, unless the page asks for another number of days
    private const int ChartDays = 84;

    public static IEndpointRouteBuilder MapWeightEndpoints(this IEndpointRouteBuilder app)
    {
        var weightRoutes = app.MapGroup("/api/weight").RequireAuthorization();

        // Your weigh-ins and goal, for the last `days` days (84 if not given)
        weightRoutes.MapGet("/", async (ClaimsPrincipal user, AppDbContext db, int? days) =>
            Results.Ok(await LoadAsync(db, user.GetUserId(), Math.Clamp(days ?? ChartDays, 7, 730))));

        // Your weight on a day, such as PUT /api/weight/2026-12-03. ASP.NET reads the date in the address
        // into a DateOnly, and anything that isn't a date gets 400. One weigh-in a day: sending another
        // for the same day replaces it, like Eloquent's updateOrCreate. The answer is the body-weight
        // page again, updated, so the site doesn't have to ask for it.
        weightRoutes.MapPut("/{date}", async (DateOnly date, WeighInRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var errors = new Dictionary<string, string[]>();
            if (!IsValidWeight(request.WeightKg))
            {
                errors["weightKg"] = ["Use a weight from 20 to 300 kg, with up to 1 decimal place."];
            }
            // Up to today in Malaysia, plus a day for a phone in a time zone ahead of it
            if (date.Year < 2020 || date > MalaysiaTime.Today().AddDays(1))
            {
                errors["date"] = ["Pick a day from 2020 up to today."];
            }
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var userId = user.GetUserId();
            var now = DateTime.UtcNow;
            var weighIn = await db.WeighIns.FirstOrDefaultAsync(w => w.UserId == userId && w.Date == date);
            if (weighIn is null)
            {
                db.WeighIns.Add(new WeighIn
                {
                    UserId = userId,
                    Date = date,
                    WeightKg = request.WeightKg,
                    CreatedAt = now,
                    UpdatedAt = now,
                });
            }
            else
            {
                weighIn.WeightKg = request.WeightKg;
                weighIn.UpdatedAt = now;
            }

            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException) when (weighIn is null)
            {
                // Another request saved this day a moment earlier (Save tapped twice), so the database's
                // one-a-day rule turned this one away. Update the weigh-in it kept instead.
                db.ChangeTracker.Clear();
                await db.WeighIns
                    .Where(w => w.UserId == userId && w.Date == date)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(w => w.WeightKg, request.WeightKg)
                        .SetProperty(w => w.UpdatedAt, now));
            }

            return Results.Ok(await LoadAsync(db, userId, ChartDays));
        });

        // Delete a day's weigh-in. Your goal keeps its start, even if it started from this one.
        weightRoutes.MapDelete("/{date}", async (DateOnly date, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var deleted = await db.WeighIns
                .Where(w => w.UserId == userId && w.Date == date)
                .ExecuteDeleteAsync();
            return deleted == 0 ? Results.NotFound() : Results.Ok(await LoadAsync(db, userId, ChartDays));
        });

        // Set your goal, or change it. A new goal starts from your latest weigh-in, and so does a switch
        // between gain, lose and keep. Changing just the target or the date keeps the start, so the
        // progress you've made still counts. (/{date} above never gets this address: in a route,
        // a fixed word like goal wins over a {placeholder}.)
        weightRoutes.MapPut("/goal", async (GoalRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var latest = await db.WeighIns
                .Where(w => w.UserId == userId)
                .OrderByDescending(w => w.Date)
                .FirstOrDefaultAsync();
            if (latest is null)
            {
                return Results.Problem(
                    "Log your weight first, so the goal has a starting point.",
                    statusCode: StatusCodes.Status409Conflict);
            }

            var errors = new Dictionary<string, string[]>();
            // Keeps the first message for each field
            void Fail(string field, string message) => errors.TryAdd(field, [message]);

            if (request.Direction is null)
            {
                Fail("direction", "Pick gain, lose or keep.");
            }
            if (!IsValidWeight(request.TargetKg))
            {
                Fail("targetKg", "Use a target from 20 to 300 kg, with up to 1 decimal place.");
            }
            // The target has to fit the direction. Which target you pick is up to you.
            if (request.Direction == GoalDirection.Gain && request.TargetKg <= latest.WeightKg)
            {
                Fail("targetKg", "To gain, pick a target above your current weight.");
            }
            if (request.Direction == GoalDirection.Lose && request.TargetKg >= latest.WeightKg)
            {
                Fail("targetKg", "To lose, pick a target below your current weight.");
            }
            var today = MalaysiaTime.Today();
            if (request.TargetDate is DateOnly targetDate && (targetDate <= today || targetDate > today.AddYears(10)))
            {
                Fail("targetDate", "Pick a date after today, within the next 10 years.");
            }
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var direction = request.Direction!.Value;
            var now = DateTime.UtcNow;
            var goal = await db.BodyGoals.FindAsync(userId);
            var startsAfresh = goal is null || goal.Direction != direction;
            if (goal is null)
            {
                goal = new BodyGoal { UserId = userId, CreatedAt = now };
                db.BodyGoals.Add(goal);
            }
            if (startsAfresh)
            {
                goal.StartKg = latest.WeightKg;
                goal.StartDate = latest.Date;
            }
            goal.Direction = direction;
            goal.TargetKg = request.TargetKg;
            goal.TargetDate = request.TargetDate;
            goal.UpdatedAt = now;
            await db.SaveChangesAsync();

            return Results.Ok(await LoadAsync(db, userId, ChartDays));
        });

        // Remove your goal. Your weigh-ins stay.
        weightRoutes.MapDelete("/goal", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var deleted = await db.BodyGoals
                .Where(g => g.UserId == userId)
                .ExecuteDeleteAsync();
            return deleted == 0 ? Results.NotFound() : Results.Ok(await LoadAsync(db, userId, ChartDays));
        });

        return app;
    }

    // Your latest weigh-in and your goal, for the dashboard's body-weight tile
    public static async Task<BodyWeightSummary> LoadSummaryAsync(AppDbContext db, string userId)
    {
        var latest = await db.WeighIns
            .Where(w => w.UserId == userId)
            .OrderByDescending(w => w.Date)
            .Select(w => new WeighInResponse(w.Date, w.WeightKg))
            .FirstOrDefaultAsync();
        return new BodyWeightSummary(latest, await LoadGoalAsync(db, userId));
    }

    // The body-weight page, for the `days` days up to today
    private static async Task<WeightResponse> LoadAsync(AppDbContext db, string userId, int days)
    {
        var today = MalaysiaTime.Today();
        var from = today.AddDays(1 - days);

        // The weigh-ins on the chart, plus the 6 days before it, so the first ones get their
        // averages too. A few hundred rows at most.
        var since = from.AddDays(-6);
        var weighIns = await db.WeighIns
            .Where(w => w.UserId == userId && w.Date >= since)
            .OrderBy(w => w.Date)
            .Select(w => new WeighInResponse(w.Date, w.WeightKg))
            .ToListAsync();

        var entries = weighIns
            .Where(w => w.Date >= from)
            .Select(w =>
            {
                var lastSevenDays = weighIns.Where(other => other.Date > w.Date.AddDays(-7) && other.Date <= w.Date);
                var average = Math.Round(lastSevenDays.Average(other => other.WeightKg), 2, MidpointRounding.AwayFromZero);
                return new WeightPoint(w.Date, w.WeightKg, average);
            })
            .ToList();

        // Your latest two weigh-ins can be older than the chart, so they're found on their own
        var lastTwo = await db.WeighIns
            .Where(w => w.UserId == userId)
            .OrderByDescending(w => w.Date)
            .Take(2)
            .Select(w => new WeighInResponse(w.Date, w.WeightKg))
            .ToListAsync();

        return new WeightResponse(
            days,
            from,
            today,
            Latest: lastTwo.ElementAtOrDefault(0),
            Previous: lastTwo.ElementAtOrDefault(1),
            Goal: await LoadGoalAsync(db, userId),
            Entries: entries);
    }

    private static Task<GoalResponse?> LoadGoalAsync(AppDbContext db, string userId) =>
        db.BodyGoals
            .Where(g => g.UserId == userId)
            .Select(g => new GoalResponse(g.Direction, g.TargetKg, g.StartKg, g.StartDate, g.TargetDate))
            .FirstOrDefaultAsync();

    // From 20 to 300 kg, to one decimal place, like a bathroom scale shows it
    private static bool IsValidWeight(decimal kg) =>
        kg is >= 20m and <= 300m && decimal.Round(kg, 1) == kg;
}
