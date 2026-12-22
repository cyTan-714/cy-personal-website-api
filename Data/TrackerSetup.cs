using CyPersonalWebsite.Api.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Data;

// Gets an account ready the first time it uses the tracker: its default settings. It runs on
// first use rather than at sign-up, so accounts made before the tracker existed (like yours) are
// set up too. A new account starts with no workouts, so Home doesn't guess what you'll do; the
// Push, Pull and Leg days are templates to start one from (StarterWorkouts, GET
// /api/workouts/starters). Accounts set up before that keep the copies they were given.
public static class TrackerSetup
{
    // Your settings, after setting the account up if this is its first visit
    public static async Task<TrackerSettings> EnsureAsync(AppDbContext db, string userId)
    {
        var settings = await db.TrackerSettings.FindAsync(userId);
        if (settings is not null)
        {
            return settings;
        }

        settings = new TrackerSettings
        {
            UserId = userId,
            UpdatedAt = DateTime.UtcNow,
            // Everything on the site is new to a new member, so "What's new" starts from today
            WhatsNewSeenOn = MalaysiaTime.Today(),
        };
        db.TrackerSettings.Add(settings);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Another request set this account up at the same moment, so a settings row
            // is already there. Forget what this request added and use that one.
            db.ChangeTracker.Clear();
            settings = await db.TrackerSettings.SingleAsync(s => s.UserId == userId);
        }

        return settings;
    }
}
