using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// Who logged the sessions on a page that shows several people's: a place's page and the Community feed.
// Like eager loading just ->with('user:id,display_name,handle,avatar') in Laravel: only those fields are read,
// so nothing else about an account (its email above all) ever leaves the database.
public static class SessionAuthors
{
    // Each author's display name, whether they're the site's owner, their handle and picture, by user id
    internal static async Task<Dictionary<string, SessionAuthor>> LoadAsync(
        AppDbContext db, IEnumerable<string> userIds, string? ownerId)
    {
        var ids = userIds.Distinct().ToList();
        var rows = await db.Users
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.DisplayName, u.Handle, u.Avatar })
            .ToListAsync();
        return rows.ToDictionary(u => u.Id, u => new SessionAuthor(u.DisplayName, u.Id == ownerId, u.Handle, u.Avatar));
    }

    // For a session whose author has gone (deleted since the page was read): shown as "A member"
    internal static readonly SessionAuthor Unknown = new(null, false, null, null);
}
