using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// What the site sends to add an activity of your own, or to change one. Without an icon, it's a star.
public record SaveActivityRequest(string Name, ActivityIcon? Icon);

// An activity of your own, in your list and on the sessions you log with it
public record OwnActivityResponse(int Id, string Name, ActivityIcon Icon)
{
    public static OwnActivityResponse? From(OwnActivity? activity) =>
        activity is null ? null : new OwnActivityResponse(activity.Id, activity.Name, activity.Icon);
}

// The activities you added because the five sports (Data/Activities.cs) don't have them, such as
// "Pickleball". The list is yours alone. A session is logged with one through POST /api/sessions, with
// "type": "activity", "sport": "other" and its id as "ownActivityId".
public static class ActivityEndpoints
{
    private const int MaxOwn = 50;

    public static IEndpointRouteBuilder MapActivityEndpoints(this IEndpointRouteBuilder app)
    {
        var activityRoutes = app.MapGroup("/api/activities").RequireAuthorization();

        // Your own activities, A to Z
        activityRoutes.MapGet("/", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var activities = await db.OwnActivities
                .Where(a => a.UserId == userId && a.RemovedAt == null)
                .OrderBy(a => a.Name)
                .ToListAsync();
            return Results.Ok(activities.Select(OwnActivityResponse.From).ToList());
        });

        // Add one. If you had one with this name and took it off your list, that one comes back, so its
        // old sessions belong to it again.
        activityRoutes.MapPost("/", async (SaveActivityRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var name = TrackerRules.CleanName(request.Name);
            if (name.Length is 0 or > 40)
            {
                return Results.ValidationProblem(NameError());
            }

            var existing = await FindByNameAsync(db, userId, name);
            if (existing is { RemovedAt: null })
            {
                return NameTaken(existing);
            }
            if (await db.OwnActivities.CountAsync(a => a.UserId == userId && a.RemovedAt == null) >= MaxOwn)
            {
                return Results.Problem(
                    $"You can have up to {MaxOwn} activities of your own. Take one off your list to add another.",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var activity = existing;
            if (activity is null)
            {
                activity = new OwnActivity { UserId = userId, CreatedAt = DateTime.UtcNow };
                db.OwnActivities.Add(activity);
            }
            activity.Name = name;
            activity.Icon = request.Icon ?? ActivityIcon.Star;
            activity.RemovedAt = null;
            await db.SaveChangesAsync();
            return Results.Created($"/api/activities/{activity.Id}", OwnActivityResponse.From(activity));
        });

        // Rename one or change its icon. Sessions logged with it follow, as they point at it.
        activityRoutes.MapPut("/{id:int}", async (int id, SaveActivityRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var activity = await db.OwnActivities.FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId && a.RemovedAt == null);
            if (activity is null)
            {
                return Results.NotFound();
            }
            var name = TrackerRules.CleanName(request.Name);
            if (name.Length is 0 or > 40)
            {
                return Results.ValidationProblem(NameError());
            }
            var existing = await FindByNameAsync(db, userId, name);
            if (existing is not null && existing.Id != id)
            {
                return NameTaken(existing);
            }

            activity.Name = name;
            activity.Icon = request.Icon ?? activity.Icon;
            await db.SaveChangesAsync();
            return Results.Ok(OwnActivityResponse.From(activity));
        });

        // Take one off your list. Its sessions stay and keep its name.
        activityRoutes.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var removed = await db.OwnActivities
                .Where(a => a.Id == id && a.UserId == userId && a.RemovedAt == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(a => a.RemovedAt, DateTime.UtcNow));
            return removed == 0 ? Results.NotFound() : Results.NoContent();
        });

        return app;
    }

    // One of yours with this name, whatever the upper and lower case, on your list or taken off it
    // (the one on the list first)
    private static Task<OwnActivity?> FindByNameAsync(AppDbContext db, string userId, string name)
    {
        var lowerName = name.ToLowerInvariant();
        return db.OwnActivities
            .Where(a => a.UserId == userId && a.Name.ToLower() == lowerName)
            .OrderBy(a => a.RemovedAt != null)
            .FirstOrDefaultAsync();
    }

    private static Dictionary<string, string[]> NameError() => new()
    {
        ["name"] = ["Give the activity a name of up to 40 characters."],
    };

    // 409 Conflict with its id, so the site can simply pick that one, as for exercises
    private static IResult NameTaken(OwnActivity existing) => Results.Problem(
        $"There's already an activity called {existing.Name}.",
        statusCode: StatusCodes.Status409Conflict,
        extensions: new Dictionary<string, object?> { ["activityId"] = existing.Id });
}
