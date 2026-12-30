using System.Threading.Channels;
using CyPersonalWebsite.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Services;

// Something worth a notification. The endpoints only drop one of these in the queue and answer at once;
// PushWorker sends it a moment later, like dispatching a queued notification in Laravel
// (ShouldQueue). The queue lives in memory: if the free server restarts in that moment, the
// notification is lost, which is fine for kudos and sign-ups (the email still goes for sign-ups).
public abstract record PushJob
{
    // Someone gave kudos to a session (a new kudos, not a repeat)
    public sealed record Kudos(int SessionId, string GiverId) : PushJob;

    // Someone left a note on another member's session
    public sealed record Note(int NoteId) : PushJob;

    // Someone confirmed their email and waits for the owner
    public sealed record NewSignUp : PushJob;

    // "Send a test" for one of this member's phones
    public sealed record Test(string UserId, string Endpoint) : PushJob;
}

public class PushQueue
{
    // At most 500 waiting; past that the oldest goes, so a flood can't use up the server's memory
    private readonly Channel<PushJob> channel = Channel.CreateBounded<PushJob>(
        new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public void Add(PushJob job) => channel.Writer.TryWrite(job);

    public IAsyncEnumerable<PushJob> ReadAllAsync(CancellationToken cancellationToken) => channel.Reader.ReadAllAsync(cancellationToken);
}

// Works through the queue in the background, one notification at a time: the queue:work of this API
public class PushWorker(PushQueue queue, IServiceScopeFactory scopes, ILogger<PushWorker> logger) : BackgroundService
{
    // Kudos in this window count as "and 2 others" in the newest notification for the same session
    private static readonly TimeSpan KudosGrouping = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                // A fresh scope per job, so each gets its own database connection, like a queued job in Laravel
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var sender = scope.ServiceProvider.GetRequiredService<PushSender>();
                switch (job)
                {
                    case PushJob.Kudos kudos:
                        await SendKudosAsync(db, sender, kudos, stoppingToken);
                        break;
                    case PushJob.Note note:
                        await SendNoteAsync(db, sender, note, stoppingToken);
                        break;
                    case PushJob.NewSignUp:
                        await SendNewSignUpAsync(db, scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(), sender, stoppingToken);
                        break;
                    case PushJob.Test test:
                        await SendTestAsync(db, sender, test, stoppingToken);
                        break;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "A notification couldn't be sent");
            }
        }
    }

    private static async Task SendKudosAsync(AppDbContext db, PushSender sender, PushJob.Kudos job, CancellationToken cancellationToken)
    {
        var session = await db.TrainingSessions
            .Where(s => s.Id == job.SessionId)
            .Select(s => new { s.Id, s.UserId, s.Title })
            .FirstOrDefaultAsync(cancellationToken);
        if (session is null || session.UserId == job.GiverId)
        {
            return;
        }
        var author = await db.Users.FirstOrDefaultAsync(u => u.Id == session.UserId, cancellationToken);
        if (author is null || author.KudosPushOff)
        {
            return;
        }
        var devices = await db.PushDevices.Where(d => d.UserId == author.Id).ToListAsync(cancellationToken);
        if (devices.Count == 0)
        {
            return;
        }

        // Still given? Taken back straight away, there's nothing to tell.
        var since = DateTime.UtcNow - KudosGrouping;
        var recent = await db.SessionKudos
            .Where(k => k.SessionId == session.Id && k.CreatedAt >= since)
            .Select(k => k.UserId)
            .ToListAsync(cancellationToken);
        if (!recent.Contains(job.GiverId))
        {
            return;
        }
        var giverName = await db.Users.Where(u => u.Id == job.GiverId).Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken);

        var message = PushTexts.Kudos(author, session.Id, session.Title, giverName, recent.Count - 1);
        await sender.SendAsync(devices, message, PushSender.KudosLifetime, cancellationToken);
    }

    private static async Task SendNoteAsync(AppDbContext db, PushSender sender, PushJob.Note job, CancellationToken cancellationToken)
    {
        // Still there? Deleted straight away, there's nothing to tell. The note's text isn't read: the
        // notification only says who left one.
        var note = await (
                from n in db.SessionNotes
                join s in db.TrainingSessions on n.SessionId equals s.Id
                join writer in db.Users on n.UserId equals writer.Id
                where n.Id == job.NoteId && n.UserId != s.UserId
                select new { SessionId = s.Id, s.Title, OwnerId = s.UserId, WriterName = writer.DisplayName })
            .FirstOrDefaultAsync(cancellationToken);
        if (note is null)
        {
            return;
        }
        var owner = await db.Users.FirstOrDefaultAsync(u => u.Id == note.OwnerId, cancellationToken);
        if (owner is null || owner.NotePushOff)
        {
            return;
        }
        var devices = await db.PushDevices.Where(d => d.UserId == owner.Id).ToListAsync(cancellationToken);
        var message = PushTexts.Note(owner, note.SessionId, note.Title, note.WriterName);
        await sender.SendAsync(devices, message, PushSender.NoteLifetime, cancellationToken);
    }

    private static async Task SendNewSignUpAsync(AppDbContext db, UserManager<AppUser> users, PushSender sender, CancellationToken cancellationToken)
    {
        foreach (var owner in await users.GetUsersInRoleAsync(SiteOwner.Role))
        {
            if (owner.SignUpPushOff)
            {
                continue;
            }
            var devices = await db.PushDevices.Where(d => d.UserId == owner.Id).ToListAsync(cancellationToken);
            await sender.SendAsync(devices, PushTexts.NewSignUp(owner), PushSender.SignUpLifetime, cancellationToken);
        }
    }

    private static async Task SendTestAsync(AppDbContext db, PushSender sender, PushJob.Test job, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == job.UserId, cancellationToken);
        var device = await db.PushDevices.FirstOrDefaultAsync(d => d.UserId == job.UserId && d.Endpoint == job.Endpoint, cancellationToken);
        if (user is null || device is null)
        {
            return;
        }
        await sender.SendAsync([device], PushTexts.Test(user), PushSender.TestLifetime, cancellationToken);
    }
}
