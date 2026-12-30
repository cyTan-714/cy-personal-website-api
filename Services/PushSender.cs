using System.Net;
using System.Text.Json;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;
using WebPush;
using WebPush.Model;

namespace CyPersonalWebsite.Api.Services;

// Sends one notification to a member's phones through their push services (Apple's or Google's), with
// ClosureOSS.WebPush doing the encryption and the VAPID signature. Like a Laravel notification channel's
// send(). A phone whose address the push service no longer knows (404 or 410: notifications turned off
// in the phone's settings, the app deleted) is forgotten. Without keys (PushOptions.IsSetUp) it only
// writes to the log, like LogMailer.
public class PushSender(HttpClient http, PushOptions options, AppDbContext db, ILogger<PushSender> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // How long the push service keeps trying a phone that's switched off: a stale kudos isn't worth
    // showing days later, a waiting sign-up still is
    public static readonly TimeSpan KudosLifetime = TimeSpan.FromDays(1);
    public static readonly TimeSpan NoteLifetime = TimeSpan.FromDays(3);
    public static readonly TimeSpan SignUpLifetime = TimeSpan.FromDays(3);
    public static readonly TimeSpan TestLifetime = TimeSpan.FromMinutes(10);

    public async Task SendAsync(IReadOnlyCollection<PushDevice> devices, PushMessage message, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        if (devices.Count == 0)
        {
            return;
        }
        if (!options.IsSetUp)
        {
            logger.LogInformation("Push isn't set up (no VAPID keys), so this wasn't sent to {Count} phone(s): {Title} / {Body}",
                devices.Count, message.Title, message.Body);
            return;
        }

        var client = new WebPushClient(http);
        var payload = JsonSerializer.Serialize(message, Json);
        var pushOptions = new WebPushOptions
        {
            VapidDetails = options.ToVapidDetails(),
            ContentEncoding = ContentEncoding.Aes128gcm,
            Urgency = Urgency.Normal,
            TTL = (int)lifetime.TotalSeconds,
            // A newer message with the same topic replaces one the phone hasn't received yet
            Topic = message.Tag,
        };

        var gone = new List<int>();
        foreach (var device in devices)
        {
            try
            {
                await client.SendNotificationAsync(new PushSubscription(device.Endpoint, device.P256dh, device.Auth), payload, pushOptions, cancellationToken);
            }
            catch (WebPushException exception) when (exception.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                gone.Add(device.Id);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Another phone may still work, and the member's request was answered long ago. Only the
                // host is logged: the full address is the phone's private one.
                logger.LogWarning(exception, "A notification to a phone at {Host} failed", HostOf(device.Endpoint));
            }
        }

        if (gone.Count > 0)
        {
            await db.PushDevices.Where(d => gone.Contains(d.Id)).ExecuteDeleteAsync(cancellationToken);
        }
    }

    private static string HostOf(string endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ? uri.Host : "?";
}
