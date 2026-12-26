using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// What an activity session is saved with, picked out of the request: only the lines that belong to its
// sport. Every other session type gets None, with everything null.
public record ActivityContent(
    Sport? Sport, int? OwnActivityId, Effort? Effort, ActivityDetails? Details, int? DistanceM, int? ElevationGainM)
{
    public static readonly ActivityContent None = new(null, null, null, null, null, null);
}

// The rules for each sport: what it needs, what's optional, and which lines it keeps. To add a sport,
// add it to the Sport enum and its details to ActivityDetails (Data/Activities.cs), then give it a case
// in Clean and one in ValidateAsync. No migration: the details are JSON in one column.
public static class ActivityRules
{
    // The sports with a distance to set a record with ("Longest swim", "Longest ride")
    public static bool HasRecords(Sport? sport) => sport is Sport.Swimming or Sport.Cycling;

    // Only this sport's own lines, like $request->only([...]) in Laravel. Anything else sent along, such
    // as laps with a yoga session, is left out.
    public static ActivityContent Clean(SaveSessionRequest request)
    {
        if (request.Type != SessionType.Activity || request.Sport is not Sport sport)
        {
            return ActivityContent.None;
        }

        var sent = request.Details ?? new ActivityDetails();
        var content = new ActivityContent(sport, null, request.Effort, new ActivityDetails(), null, null);
        return sport switch
        {
            Sport.Badminton => content with
            {
                Details = new ActivityDetails(Format: sent.Format, Games: EmptyToNull(sent.Games)),
            },
            Sport.Swimming => content with
            {
                Details = new ActivityDetails(
                    Pool: sent.Pool, Laps: sent.Pool == SwimPlace.OpenWater ? null : sent.Laps, Stroke: sent.Stroke),
                DistanceM = SwimDistanceM(sent, request.DistanceM),
            },
            Sport.MuayThai => content with
            {
                Details = new ActivityDetails(
                    Work: EmptyToNull(InOrder(sent.Work)), Rounds: sent.Rounds, RoundMinutes: sent.Rounds is null ? null : sent.RoundMinutes),
            },
            Sport.Cycling => content with
            {
                Details = new ActivityDetails(Ride: sent.Ride),
                DistanceM = request.DistanceM,
                // A stationary bike doesn't go up
                ElevationGainM = sent.Ride == RidePlace.Indoor ? null : request.ElevationGainM,
            },
            Sport.Yoga => content with
            {
                Details = new ActivityDetails(Style: sent.Style, Focus: EmptyToNull(InOrder(sent.Focus))),
            },
            _ => content with { OwnActivityId = request.OwnActivityId, DistanceM = request.DistanceM },
        };
    }

    // The checks for an activity, called from the session's own (SessionEndpoints.ValidateAsync), which
    // has already done the title, times and note. What makes the sport what it is has to be there, such
    // as singles or doubles; the numbers you may not have counted, such as laps or rounds, don't.
    public static async Task ValidateAsync(AppDbContext db, string userId, SaveSessionRequest request, Action<string, string> fail)
    {
        if (request.WorkoutId is not null || request.Exercises is { Count: > 0 }
            || request.PlaceId is not null || request.Climbs is { Count: > 0 })
        {
            fail("type", "An activity has a sport and its details, not a workout, exercises, a place or climbs.");
        }
        if (request.EndedAt is null)
        {
            fail("endedAt", "Say how long it took.");
        }
        if (request.Sport is not Sport sport)
        {
            fail("sport", "Choose the activity.");
            return;
        }

        var content = Clean(request);
        var details = content.Details!;
        switch (sport)
        {
            case Sport.Badminton:
                if (details.Format is null)
                {
                    fail("details.format", "Choose singles, doubles or mixed.");
                }
                if (details.Games is { Count: > 20 })
                {
                    fail("details.games", "Add up to 20 games.");
                }
                // A null in the list of games would be a game with no score
                if (details.Games?.Any(game => game is null || game.You is < 0 or > 99 || game.Them is < 0 or > 99) == true)
                {
                    fail("details.games", "A score is from 0 to 99.");
                }
                break;

            case Sport.Swimming:
                if (details.Pool is null)
                {
                    fail("details.pool", "Choose the pool or open water.");
                }
                if (details.Laps is < 1 or > 1000)
                {
                    fail("details.laps", "Use 1 to 1,000 laps, or leave them out.");
                }
                else
                {
                    // The fastest swimmers in the world are under 9 km/h
                    CheckDistance(request, content.DistanceM, maxKm: 100, maxKmh: 10, fail);
                }
                break;

            case Sport.MuayThai:
                if (details.Work is null)
                {
                    fail("details.work", "Pick at least one thing you did.");
                }
                if (details.Rounds is < 1 or > 50)
                {
                    fail("details.rounds", "Use 1 to 50 rounds, or leave them out.");
                }
                if (details.RoundMinutes is < 1 or > 30)
                {
                    fail("details.roundMinutes", "A round is 1 to 30 minutes.");
                }
                break;

            case Sport.Cycling:
                if (details.Ride is null)
                {
                    fail("details.ride", "Choose outdoors or an indoor bike.");
                }
                CheckDistance(request, content.DistanceM, maxKm: 500, maxKmh: 80, fail);
                if (content.ElevationGainM is < 0 or > 10_000)
                {
                    fail("elevationGainM", "Use a climb from 0 to 10,000 m, or leave it out.");
                }
                break;

            case Sport.Yoga:
                if (details.Style is null)
                {
                    fail("details.style", "Choose the style of yoga.");
                }
                break;

            case Sport.Other:
                // One you took off your list still works: it may have been on this phone's form already,
                // and losing the session would be worse
                if (!await db.OwnActivities.AnyAsync(a => a.Id == request.OwnActivityId && a.UserId == userId))
                {
                    fail("ownActivityId", request.OwnActivityId is null ? "Choose the activity." : "That activity doesn't exist.");
                }
                // It could be anything, a kayak or a pair of skis, so there's no top speed
                CheckDistance(request, content.DistanceM, maxKm: 500, maxKmh: null, fail);
                break;
        }
    }

    // A pool swim's distance is its laps times the pool's length. Without laps, or in open water, it's
    // the distance you gave, if any.
    private static int? SwimDistanceM(ActivityDetails details, int? sentDistanceM) => (details.Pool, details.Laps) switch
    {
        // Outside the range, the laps get their own message, and a huge number can't overflow
        (not SwimPlace.OpenWater, < 1 or > 1000) => null,
        (SwimPlace.Pool25, int laps) => laps * 25,
        (SwimPlace.Pool50, int laps) => laps * 50,
        _ => sentDistanceM,
    };

    // An optional distance from 10 m to maxKm. A speed no one keeps up is a typo in the distance or the time.
    private static void CheckDistance(SaveSessionRequest request, int? distanceM, int maxKm, int? maxKmh, Action<string, string> fail)
    {
        if (distanceM is not int metres)
        {
            return;
        }
        if (metres < 10 || metres > maxKm * 1000)
        {
            fail("distanceM", $"Use a distance from 0.01 to {maxKm} km, or leave it out.");
            return;
        }
        if (maxKmh is int fastest && request.EndedAt is DateTimeOffset endedAt)
        {
            var hours = (endedAt - request.StartedAt).TotalHours;
            if (hours > 0 && metres / 1000.0 / hours > fastest)
            {
                fail("distanceM", $"That's faster than {fastest} km/h. Check the distance and the time.");
            }
        }
    }

    // Each choice once, in the order the list has them, however they were tapped
    private static List<T>? InOrder<T>(List<T>? choices) where T : struct, Enum => choices?.Distinct().Order().ToList();

    private static List<T>? EmptyToNull<T>(List<T>? items) => items is { Count: > 0 } ? items : null;
}
