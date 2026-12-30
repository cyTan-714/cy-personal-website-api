using System.ComponentModel.DataAnnotations;

namespace CyPersonalWebsite.Api.Data;

// A note one member leaves on a session, one row in "session_notes": "Nice pace!" (Part 161). Every
// member who may see the session can read it, and visitors never can (Endpoints/NoteEndpoints.cs).
//
// Not to be mixed up with a SessionComment: those are the owner's own diary on their session, only for
// them, and they never go to anyone else. That's why notes have a table of their own.
// Deleting the session, or the writer's account, deletes the note too.
public class SessionNote
{
    public const int MaxLength = 300;

    public int Id { get; set; }

    public int SessionId { get; set; }

    // Who wrote it: a neighbour, or the session's owner answering one
    public string UserId { get; set; } = "";

    [MaxLength(MaxLength)]
    public string Text { get; set; } = "";

    // Always stored in UTC
    public DateTime CreatedAt { get; set; }
}
