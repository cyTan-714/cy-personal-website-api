using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using CyPersonalWebsite.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CyPersonalWebsite.Api.Endpoints;

// What the site sends to leave a note
public record NoteRequest(string? Text);

// The notes on a session, oldest first. NotesOn is false when its owner switched notes off, and CanWrite
// says whether you can leave one: notes are on, and other members can see the session.
public record SessionNotesResponse(bool NotesOn, bool CanWrite, List<NoteResponse> Notes);

// A note with who wrote it: a display name, handle and picture, never an email. CanDelete is true for
// its writer, the session's owner and the site's owner.
public record NoteResponse(int Id, SessionAuthor Author, string Text, DateTime CreatedAt, bool IsYours, bool CanDelete);

// GET /api/notes: your mailbox, the newest notes other members left on your sessions. NewCount is how
// many came since you last looked, on any device.
public record MailboxResponse(int NewCount, List<MailboxNote> Notes);

public record MailboxNote(int Id, SessionAuthor Author, string Text, DateTime CreatedAt, bool IsNew, NotedSession Session);

public record NotedSession(int Id, string Title, SessionType Type, Sport? Sport);

// POST /api/notes/seen: the newest note your mailbox showed you
public record NotesSeenRequest(int NoteId);

// Notes from other members (Part 161). Approved members only, and only on a session members may see
// (SessionAccess.cs): anything else is 404, the same as a session that doesn't exist, so this never tells
// anyone an "Only me" session is there. When a session becomes "Only me", its notes are kept, but only
// its owner still sees them.
public static class NoteEndpoints
{
    // Notes on one session, and in one mailbox answer
    private const int MaxPerSession = 100;
    private const int MailboxSize = 20;

    public static IEndpointRouteBuilder MapNoteEndpoints(this IEndpointRouteBuilder app)
    {
        var notes = app.MapGroup("/api/sessions/{id:int}/notes").RequireAuthorization();

        notes.MapGet("/", async (
            int id, ClaimsPrincipal user, AppDbContext db, UserManager<AppUser> users, IConfiguration config) =>
        {
            var userId = user.GetUserId();
            var session = await FindSessionAsync(db, id, userId);
            if (session is null)
            {
                return Results.NotFound();
            }

            var isMine = session.OwnerId == userId;
            var notesOn = !(await OwnersWithNotesOffAsync(db, [session.OwnerId])).Contains(session.OwnerId);
            // Switched off, the notes already there are only for the session's owner, who can still clear them
            var rows = notesOn || isMine
                ? await db.SessionNotes.Where(n => n.SessionId == id).OrderBy(n => n.Id).ToListAsync()
                : [];
            var authors = await SessionAuthors.LoadAsync(db, rows.Select(n => n.UserId), await SiteOwner.FindIdAsync(users, config));
            var canDeleteAll = isMine || user.IsInRole(SiteOwner.Role);

            return Results.Ok(new SessionNotesResponse(
                notesOn,
                CanWrite: notesOn && session.Shared,
                rows.Select(n => ToResponse(n, authors, userId, canDeleteAll)).ToList()));
        });

        // Leave a note: { "text": "Nice pace!" }. You can write on your own session too, to answer one. The
        // limit is per member (Program.cs), so nobody can flood someone's session.
        notes.MapPost("/", async (
            int id, NoteRequest request, ClaimsPrincipal user, AppDbContext db, UserManager<AppUser> users,
            IConfiguration config, PushQueue push, IMemoryCache cache) =>
        {
            var userId = user.GetUserId();
            var session = await FindSessionAsync(db, id, userId);
            if (session is null)
            {
                return Results.NotFound();
            }
            // Only its owner gets this far with an "Only me" session
            if (!session.Shared)
            {
                return Results.Problem("Share this session first, so others can read your note.", statusCode: StatusCodes.Status400BadRequest);
            }
            if ((await OwnersWithNotesOffAsync(db, [session.OwnerId])).Count > 0)
            {
                return Results.Problem("Notes are switched off for this session.", statusCode: StatusCodes.Status400BadRequest);
            }

            var text = Clean(request.Text);
            if (text.Length is 0 or > SessionNote.MaxLength)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["text"] = [$"Write a note of up to {SessionNote.MaxLength} characters."],
                });
            }
            if (await db.SessionNotes.CountAsync(n => n.SessionId == id) >= MaxPerSession)
            {
                return Results.Problem($"A session can have up to {MaxPerSession} notes.", statusCode: StatusCodes.Status400BadRequest);
            }

            var note = new SessionNote { SessionId = id, UserId = userId, Text = text, CreatedAt = DateTime.UtcNow };
            db.SessionNotes.Add(note);
            await db.SaveChangesAsync();

            // Tell the session's owner on their phones, unless they wrote it. Every 5 minutes per member and
            // session at most, so three notes in a row buzz once.
            if (session.OwnerId != userId && cache.TryGetValue(("note-push", id, userId), out _) is false)
            {
                cache.Set(("note-push", id, userId), true, TimeSpan.FromMinutes(5));
                push.Add(new PushJob.Note(note.Id));
            }

            var authors = await SessionAuthors.LoadAsync(db, [userId], await SiteOwner.FindIdAsync(users, config));
            return Results.Created($"/api/sessions/{id}/notes/{note.Id}", ToResponse(note, authors, userId, canDeleteAll: false));
        }).RequireRateLimiting("notes");

        // Delete a note: your own, any on your session, or, for the site's owner, any on a session members may
        // see. 204 either way: a note you can't delete is left alone, and the answer doesn't tell you it's there.
        notes.MapDelete("/{noteId:int}", async (int id, int noteId, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var session = await FindSessionAsync(db, id, userId);
            var canDeleteAll = session is not null && (session.OwnerId == userId || user.IsInRole(SiteOwner.Role));
            await db.SessionNotes
                .Where(n => n.Id == noteId && n.SessionId == id && (canDeleteAll || n.UserId == userId))
                .ExecuteDeleteAsync();
            return Results.NoContent();
        });

        var mailbox = app.MapGroup("/api/notes").RequireAuthorization();

        // Your mailbox: the newest notes from other members, over all your sessions
        mailbox.MapGet("/", async (ClaimsPrincipal user, AppDbContext db, UserManager<AppUser> users, IConfiguration config) =>
        {
            var userId = user.GetUserId();
            var seenId = await db.TrackerSettings.Where(s => s.UserId == userId).Select(s => s.NotesSeenId).FirstOrDefaultAsync() ?? 0;
            var onYours = NotesForOwner(db, userId);
            var rows = await onYours
                .OrderByDescending(row => row.Note.Id)
                .Take(MailboxSize)
                .Select(row => new
                {
                    row.Note,
                    Session = new NotedSession(row.Session.Id, row.Session.Title, row.Session.TrainedAs ?? row.Session.Type, row.Session.Sport),
                })
                .ToListAsync();
            var authors = await SessionAuthors.LoadAsync(db, rows.Select(row => row.Note.UserId), await SiteOwner.FindIdAsync(users, config));

            return Results.Ok(new MailboxResponse(
                await onYours.CountAsync(row => row.Note.Id > seenId),
                rows.Select(row => new MailboxNote(
                        row.Note.Id,
                        authors.GetValueOrDefault(row.Note.UserId, SessionAuthors.Unknown),
                        row.Note.Text,
                        row.Note.CreatedAt,
                        IsNew: row.Note.Id > seenId,
                        row.Session))
                    .ToList()));
        });

        // You've seen your mailbox up to this note, so a note that came in meanwhile stays new. It only moves
        // forward, and only to a note that's really yours.
        mailbox.MapPost("/seen", async (NotesSeenRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var newest = await NotesForOwner(db, userId)
                .Where(row => row.Note.Id <= request.NoteId)
                .MaxAsync(row => (int?)row.Note.Id);
            if (newest is int noteId)
            {
                await TrackerSetup.EnsureAsync(db, userId);
                await db.TrackerSettings
                    .Where(s => s.UserId == userId && (s.NotesSeenId == null || s.NotesSeenId < noteId))
                    .ExecuteUpdateAsync(set => set.SetProperty(s => s.NotesSeenId, noteId));
            }
            return Results.NoContent();
        });

        return app;
    }

    // Other members' notes on this member's sessions, each with its session: a join, for the mailbox
    private static IQueryable<NoteOnSession> NotesForOwner(AppDbContext db, string ownerId) =>
        from note in db.SessionNotes
        join session in db.TrainingSessions on note.SessionId equals session.Id
        where session.UserId == ownerId && note.UserId != ownerId
        select new NoteOnSession { Note = note, Session = session };

    private sealed class NoteOnSession
    {
        public required SessionNote Note { get; init; }
        public required TrainingSession Session { get; init; }
    }

    // Whose session this is, and whether other members may see it. Null when it doesn't exist, or when
    // it's someone else's "Only me".
    private static async Task<NotableSession?> FindSessionAsync(AppDbContext db, int id, string userId)
    {
        var shared = await db.TrainingSessions
            .Where(s => s.Id == id)
            .VisibleTo(Viewer.Member)
            .Select(s => s.UserId)
            .FirstOrDefaultAsync();
        if (shared is not null)
        {
            return new NotableSession(shared, Shared: true);
        }
        return await db.TrainingSessions.AnyAsync(s => s.Id == id && s.UserId == userId)
            ? new NotableSession(userId, Shared: false)
            : null;
    }

    private sealed record NotableSession(string OwnerId, bool Shared);

    // The members among these who switched notes off for their sessions
    private static async Task<HashSet<string>> OwnersWithNotesOffAsync(AppDbContext db, IEnumerable<string> userIds)
    {
        var ids = userIds.Distinct().ToList();
        return (await db.TrackerSettings.Where(s => ids.Contains(s.UserId) && s.NotesOff).Select(s => s.UserId).ToListAsync()).ToHashSet();
    }

    // How many notes these sessions have, by session id, for the pages that show them. A session whose
    // owner switched notes off is left out, and for a visitor all of them are: they can't read notes, so
    // they don't hear that there are any.
    internal static async Task<Dictionary<int, int>> CountsAsync(
        AppDbContext db, IReadOnlyCollection<TrainingSession> sessions, Viewer viewer)
    {
        if (viewer != Viewer.Member || sessions.Count == 0)
        {
            return [];
        }
        var off = await OwnersWithNotesOffAsync(db, sessions.Select(s => s.UserId));
        var ids = sessions.Where(s => !off.Contains(s.UserId)).Select(s => s.Id).ToList();
        var counts = await db.SessionNotes
            .Where(n => ids.Contains(n.SessionId))
            .GroupBy(n => n.SessionId)
            .Select(g => new { SessionId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(row => row.SessionId, row => row.Count);
        return ids.ToDictionary(id => id, id => counts.GetValueOrDefault(id));
    }

    // The text as it's saved: no invisible control characters, which could hide or turn around what a
    // note says, and no space around it. Line breaks stay. The site shows it as plain text, never as HTML.
    private static string Clean(string? text) =>
        new string((text ?? "")
            .Replace("\r\n", "\n")
            .Where(letter => letter == '\n' || !(char.IsControl(letter) || letter is (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069')))
            .ToArray())
        .Trim();

    private static NoteResponse ToResponse(
        SessionNote note, Dictionary<string, SessionAuthor> authors, string userId, bool canDeleteAll) => new(
        note.Id,
        authors.GetValueOrDefault(note.UserId, SessionAuthors.Unknown),
        note.Text,
        note.CreatedAt,
        IsYours: note.UserId == userId,
        CanDelete: canDeleteAll || note.UserId == userId);
}
