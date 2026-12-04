using CyPersonalWebsite.Api.Data;
using CyPersonalWebsite.Api.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Services;

// Clears visitors' shortened IP addresses once they're older than VisitorIp.KeepDays (60 days). The
// visits themselves stay, so the stats still count them. It runs when the API starts, then every
// 6 hours while it's running, like a task in Laravel's scheduler. Render's free server sleeps when
// nobody uses it and starts again with the next request, which runs it again too.
public class VisitorIpCleanup(IServiceScopeFactory scopes, ILogger<VisitorIpCleanup> logger) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every);
        do
        {
            await ClearOldIpsAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task ClearOldIpsAsync(CancellationToken stoppingToken)
    {
        try
        {
            // AppDbContext lives for one request, and this service for as long as the app, so each run
            // makes its own scope and gets a fresh AppDbContext from it, as a queued job would
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cutoff = DateTime.UtcNow.AddDays(-VisitorIp.KeepDays);

            // One UPDATE in the database, like ->where(...)->update(['shortened_ip' => null])
            var cleared = await db.VisitEvents
                .Where(e => e.ShortenedIp != null && e.CreatedAt < cutoff)
                .ExecuteUpdateAsync(setters => setters.SetProperty(e => e.ShortenedIp, (string?)null), stoppingToken);
            if (cleared > 0)
            {
                logger.LogInformation("Cleared the IP addresses of {Count} visits older than {Days} days.", cleared, VisitorIp.KeepDays);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A failed run mustn't stop the API: the next one tries again
            logger.LogWarning(exception, "Couldn't clear old visitor IP addresses.");
        }
    }
}
