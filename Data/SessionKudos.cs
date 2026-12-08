namespace CyPersonalWebsite.Api.Data;

// Kudos: one member's thumbs-up on someone else's session. One row in "session_kudos", and at most one
// per member and session (the pair is the primary key), so giving it twice changes nothing. Taking it
// back deletes the row. Deleting the session or either account deletes its kudos too.
public class SessionKudos
{
    public int SessionId { get; set; }

    // Who gave it
    public string UserId { get; set; } = "";

    // Always stored in UTC. Your session lists who gave kudos in this order.
    public DateTime CreatedAt { get; set; }
}
