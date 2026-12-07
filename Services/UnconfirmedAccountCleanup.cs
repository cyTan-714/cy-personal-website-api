using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Services;

// Deletes accounts that never confirmed their email, a week after they were made: sign-ups with a fake
// or mistyped address, or someone else's. Such an account has nothing in it yet, and its email can sign
// up again. Like VisitorIpCleanup, it runs when the API starts, then every 6 hours while it's running.
public class UnconfirmedAccountCleanup(IServiceScopeFactory scopes, ILogger<UnconfirmedAccountCleanup> logger) : BackgroundService
{
    public const int KeepDays = 7;

    private static readonly TimeSpan Every = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every);
        do
        {
            await DeleteOldUnconfirmedAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task DeleteOldUnconfirmedAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cutoff = DateTime.UtcNow.AddDays(-KeepDays);

            // One DELETE in the database, like ->where(...)->delete(). The database deletes the
            // account's roles and logins with it (their foreign keys cascade).
            var deleted = await db.Users
                .Where(u => !u.EmailConfirmed && u.CreatedAt < cutoff)
                .ExecuteDeleteAsync(stoppingToken);
            if (deleted > 0)
            {
                logger.LogInformation("Deleted {Count} accounts that didn't confirm their email within {Days} days.", deleted, KeepDays);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A failed run mustn't stop the API: the next one tries again
            logger.LogWarning(exception, "Couldn't delete unconfirmed accounts.");
        }
    }
}
