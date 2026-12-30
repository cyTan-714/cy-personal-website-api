using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using CyPersonalWebsite.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// A phone's push subscription, as the browser's PushSubscription.toJSON() gives it:
// { "endpoint": "https://web.push.apple.com/...", "keys": { "p256dh": "...", "auth": "..." } }
public record PushKeys(string? P256dh, string? Auth);
public record PushSubscriptionRequest(string? Endpoint, PushKeys? Keys);
public record PushEndpointRequest(string? Endpoint);

// Which notifications this account gets, on every phone where they're on. NewSignUps is only for the
// site's owner: null for everyone else. PUT can leave any of them out, and then it stays as it is.
public record PushSettingsData(bool? Kudos, bool? NewSignUps, bool? Notes = null);

// Notifications on members' phones (Part 81). The site only turns them on in the installed app, after the
// member taps the switch in Settings > Notifications (Part 82). Approved members only, like the tracker.
public static class PushEndpoints
{
    private const string EndpointInvalid = "That isn't a notification address this site can use.";
    private const string KeysInvalid = "The phone's notification keys are missing or not valid.";

    public static IEndpointRouteBuilder MapPushEndpoints(this IEndpointRouteBuilder app)
    {
        var push = app.MapGroup("/api/push").RequireAuthorization();

        // The public half of the key pair, which the phone needs to subscribe. Null while push isn't set
        // up, and then the site keeps the notifications switch hidden.
        push.MapGet("/public-key", (PushOptions options) =>
            Results.Ok(new { publicKey = options.IsSetUp ? options.VapidPublicKey.Trim() : null }));

        // This phone gets your notifications from now on. Sending the same address again only updates
        // its keys; an address that was another account's moves to yours (someone else signed in on
        // that phone). Like updateOrCreate in Laravel.
        push.MapPut("/subscription", async (PushSubscriptionRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (!PushDevices.IsAllowedEndpoint(request.Endpoint))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["endpoint"] = [EndpointInvalid] });
            }
            if (!PushDevices.IsValidKey(request.Keys?.P256dh) || !PushDevices.IsValidKey(request.Keys?.Auth))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["keys"] = [KeysInvalid] });
            }

            var userId = user.GetUserId();
            var endpoint = request.Endpoint!;
            var device = await db.PushDevices.FirstOrDefaultAsync(d => d.Endpoint == endpoint);
            if (device is null)
            {
                device = new PushDevice { Endpoint = endpoint, CreatedAt = DateTime.UtcNow };
                db.PushDevices.Add(device);
            }
            else if (device.UserId != userId)
            {
                // Counts as a new phone for this account
                device.CreatedAt = DateTime.UtcNow;
            }
            device.UserId = userId;
            device.P256dh = request.Keys!.P256dh!;
            device.Auth = request.Keys.Auth!;
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // The same phone sent it twice at once, and the other request saved it
                return Results.NoContent();
            }

            // At most 10 phones an account: the oldest beyond that are forgotten
            var extra = await db.PushDevices
                .Where(d => d.UserId == userId)
                .OrderByDescending(d => d.CreatedAt).ThenByDescending(d => d.Id)
                .Skip(PushDevices.MaxPerMember)
                .Select(d => d.Id)
                .ToListAsync();
            if (extra.Count > 0)
            {
                await db.PushDevices.Where(d => extra.Contains(d.Id)).ExecuteDeleteAsync();
            }
            return Results.NoContent();
        });

        // This phone stops getting your notifications: turning them off, or signing out. POST with the
        // address in the body rather than DELETE with it in the URL, which servers write in their logs.
        // An address that isn't yours, or isn't there, changes nothing: still 204.
        push.MapPost("/subscription/remove", async (PushEndpointRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            if (!string.IsNullOrEmpty(request.Endpoint))
            {
                await db.PushDevices.Where(d => d.UserId == userId && d.Endpoint == request.Endpoint).ExecuteDeleteAsync();
            }
            return Results.NoContent();
        });

        // "Send a test" in Settings: a notification to this phone in a moment. 404 when the address isn't
        // one of your phones (turn notifications on first).
        push.MapPost("/test", async (PushEndpointRequest request, ClaimsPrincipal user, AppDbContext db, PushQueue queue) =>
        {
            var userId = user.GetUserId();
            var yours = !string.IsNullOrEmpty(request.Endpoint)
                && await db.PushDevices.AnyAsync(d => d.UserId == userId && d.Endpoint == request.Endpoint);
            if (!yours)
            {
                return Results.NotFound();
            }
            queue.Add(new PushJob.Test(userId, request.Endpoint!));
            return Results.Accepted();
        }).RequireRateLimiting("push-test");

        // Which notifications you get
        push.MapGet("/settings", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var account = await db.Users.FirstAsync(u => u.Id == user.GetUserId());
            return Results.Ok(ToData(account, user));
        });

        push.MapPut("/settings", async (PushSettingsData request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var account = await db.Users.FirstAsync(u => u.Id == user.GetUserId());
            if (request.Kudos is bool kudos)
            {
                account.KudosPushOff = !kudos;
            }
            if (request.Notes is bool notes)
            {
                account.NotePushOff = !notes;
            }
            // Only the owner has this one; anyone else sending it changes nothing
            if (request.NewSignUps is bool signUps && user.IsInRole(SiteOwner.Role))
            {
                account.SignUpPushOff = !signUps;
            }
            await db.SaveChangesAsync();
            return Results.Ok(ToData(account, user));
        });

        return app;
    }

    private static PushSettingsData ToData(AppUser account, ClaimsPrincipal user) =>
        new(!account.KudosPushOff, user.IsInRole(SiteOwner.Role) ? !account.SignUpPushOff : null, !account.NotePushOff);
}
