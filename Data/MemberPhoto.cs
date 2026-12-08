using System.ComponentModel.DataAnnotations;

namespace CyPersonalWebsite.Api.Data;

// A member's uploaded photo, for their picture. One row in "member_photos", at most one per member:
// uploading another replaces it, and deleting the account deletes it too. The picture itself is kept
// in the database (Bytes, a Postgres bytea), since Render's disk is wiped on every deploy. The site
// shrinks it to a small square before sending, so a row is about 15 KB.
public class MemberPhoto
{
    // The photo's address, /api/avatars/<Id>: a random code, never the member's id or anything made
    // from their account, so a photo can't be traced back to who they are (see Data/MemberPhotos.cs)
    [MaxLength(MemberPhotos.IdLength)]
    public string Id { get; set; } = "";

    public string UserId { get; set; } = "";

    // "image/webp", "image/jpeg" or "image/png", worked out from the file itself, never from what the
    // browser claims
    [MaxLength(20)]
    public string ContentType { get; set; } = "";

    public byte[] Bytes { get; set; } = [];

    // Always stored in UTC
    public DateTime CreatedAt { get; set; }
}
