using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// The ping endpoints, moved here from Program.cs. Like a Laravel routes file
// with the controller code written inline: each Map... line is one route.
public static class PingEndpoints
{
    // "this IEndpointRouteBuilder app" makes this an extension method, so
    // Program.cs can call app.MapPingEndpoints(). A bit like Route::macro in Laravel.
    public static IEndpointRouteBuilder MapPingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/hello", () => new
        {
            message = "Hello from the .NET API on Render!",
            serverTime = DateTime.UtcNow
        });

        // Saves a ping, then says how many there have been in total.
        // POST rather than GET because it changes data: GET requests should only read.
        app.MapPost("/api/pings", async (AppDbContext db) =>
        {
            db.Pings.Add(new Ping { CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
            var pingCount = await db.Pings.CountAsync();

            return new
            {
                message = "Hello from the .NET API on Render!",
                serverTime = DateTime.UtcNow,
                pingCount
            };
        }).RequireRateLimiting("pings");

        return app;
    }
}
