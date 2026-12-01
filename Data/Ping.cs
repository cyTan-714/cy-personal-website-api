namespace CyPersonalWebsite.Api.Data;

// One row in the "pings" table for every press of the Ping button.
// Each property becomes a column, like the fields of an Eloquent model:
// Id becomes id (the primary key, numbered automatically), CreatedAt becomes created_at.
public class Ping
{
    public int Id { get; set; }

    // Always stored in UTC
    public DateTime CreatedAt { get; set; }
}
