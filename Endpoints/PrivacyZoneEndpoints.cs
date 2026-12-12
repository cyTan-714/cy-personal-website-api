using System.Security.Claims;
using System.Security.Cryptography;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// One of your privacy zones, as you see it: where you put it, never the moved middle others' gaps use
public record PrivacyZoneResponse(int Id, string Name, double Lat, double Lon, int RadiusM);

// GET /api/privacy-zones: your zones, and whether the ends of your routes are hidden from others
public record PrivacyZonesResponse(bool HideRouteEnds, List<PrivacyZoneResponse> Zones);

public record AddPrivacyZoneRequest(string? Name, double? Lat, double? Lon, int? RadiusM);

public record RouteEndsRequest(bool HideRouteEnds);

// The places you hide from your routes, like home or work. Everyone else sees a gap where a route
// passes through one (see Data/RoutePrivacy.cs). Only for you: nobody else can list them.
public static class PrivacyZoneEndpoints
{
    public const int MaxZones = 10;
    private static readonly int[] Radii = [200, 500, 1000];

    public static IEndpointRouteBuilder MapPrivacyZoneEndpoints(this IEndpointRouteBuilder app)
    {
        var zoneRoutes = app.MapGroup("/api/privacy-zones").RequireAuthorization();

        zoneRoutes.MapGet("/", async (ClaimsPrincipal user, AppDbContext db) =>
            Results.Ok(await LoadAsync(db, user.GetUserId())));

        // Add a zone. Its gap's middle is moved at random now, once, and kept, so the same zone always
        // cuts routes in the same place.
        zoneRoutes.MapPost("/", async (AddPrivacyZoneRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var name = request.Name?.Trim() ?? "";
            var errors = new Dictionary<string, string[]>();
            if (name.Length is < 1 or > 40)
            {
                errors["name"] = ["Give the zone a name of up to 40 characters."];
            }
            if (request.Lat is not (>= -90 and <= 90) || request.Lon is not (>= -180 and <= 180))
            {
                errors["lat"] = ["Pick a place on the map."];
            }
            if (request.RadiusM is not int radius || !Radii.Contains(radius))
            {
                errors["radiusM"] = ["A zone is 200, 500 or 1,000 m across the middle to the edge."];
            }
            if (await db.PrivacyZones.CountAsync(z => z.UserId == userId) >= MaxZones)
            {
                errors["name"] = [$"You can have up to {MaxZones} zones. Delete one to add another."];
            }
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var lat = request.Lat!.Value;
            var lon = request.Lon!.Value;
            var (hiddenLat, hiddenLon) = MovedMiddle(lat, lon, request.RadiusM!.Value);
            var zone = new PrivacyZone
            {
                UserId = userId,
                Name = name,
                LatE6 = ToE6(lat),
                LonE6 = ToE6(lon),
                HiddenLatE6 = ToE6(hiddenLat),
                HiddenLonE6 = ToE6(hiddenLon),
                RadiusM = request.RadiusM.Value,
                CreatedAt = DateTime.UtcNow,
            };
            db.PrivacyZones.Add(zone);
            await db.SaveChangesAsync();

            return Results.Created($"/api/privacy-zones/{zone.Id}", ToResponse(zone));
        });

        // Delete one of your zones. Routes it cut show that stretch again, from the next time they're sent.
        zoneRoutes.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            // One DELETE query, like ->where(...)->delete(): 0 rows means it isn't yours or doesn't exist
            var deleted = await db.PrivacyZones.Where(z => z.Id == id && z.UserId == userId).ExecuteDeleteAsync();
            return deleted == 0 ? Results.NotFound() : Results.NoContent();
        });

        // Hide or show the first and last 200 m of your routes to others
        zoneRoutes.MapPut("/settings", async (RouteEndsRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var settings = await TrackerSetup.EnsureAsync(db, userId);
            settings.ShowRouteEnds = !request.HideRouteEnds;
            settings.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(await LoadAsync(db, userId));
        });

        return app;
    }

    private static async Task<PrivacyZonesResponse> LoadAsync(AppDbContext db, string userId)
    {
        var settings = await TrackerSetup.EnsureAsync(db, userId);
        var zones = await db.PrivacyZones
            .AsNoTracking()
            .Where(z => z.UserId == userId)
            .OrderBy(z => z.CreatedAt)
            .ToListAsync();
        return new PrivacyZonesResponse(!settings.ShowRouteEnds, zones.Select(ToResponse).ToList());
    }

    // The spot moved a random distance, up to half the radius, in a random direction. Spread evenly
    // over that smaller circle (the square root keeps it from bunching in the middle). The random numbers
    // come from RandomNumberGenerator, the kind made for secrets, not Random, whose next numbers can be
    // guessed from earlier ones (like random_int() rather than rand() in PHP).
    private static (double Lat, double Lon) MovedMiddle(double lat, double lon, int radiusM)
    {
        const int steps = 1_000_000;
        var distance = radiusM / 2.0 * Math.Sqrt(RandomNumberGenerator.GetInt32(steps + 1) / (double)steps);
        var angle = 2 * Math.PI * RandomNumberGenerator.GetInt32(steps) / steps;
        return new Geo.Flat(lat, lon).ToDegrees(distance * Math.Cos(angle), distance * Math.Sin(angle));
    }

    private static int ToE6(double degrees) => (int)Math.Round(degrees * 1_000_000);

    private static PrivacyZoneResponse ToResponse(PrivacyZone zone) =>
        new(zone.Id, zone.Name, zone.LatE6 / 1e6, zone.LonE6 / 1e6, zone.RadiusM);
}
