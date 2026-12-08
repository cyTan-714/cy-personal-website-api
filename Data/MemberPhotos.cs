using System.Security.Cryptography;

namespace CyPersonalWebsite.Api.Data;

// The rules for uploaded photos (see Data/MemberPhoto.cs). Like a Laravel rule:
// required|file|mimes:webp,jpg,png|max:150, except the type is read from the file's first bytes.
//
// A photo is public, like the display name: anyone who sees your name next to a session can see it.
// Its address is a random code, so it says nothing about your account, and a new upload gets a new
// code, so browsers can keep a photo for good and an old one simply stops being linked.
public static class MemberPhotos
{
    // The site sends a 256 by 256 picture of about 15 KB; this leaves plenty of room for a JPEG from a
    // browser that can't make WebP, while keeping the free database small
    public const int MaxBytes = 150 * 1024;

    public const int IdLength = 20;

    // What Avatar holds while your photo is your picture: "photo-" and the photo's code
    public const string KeyPrefix = "photo-";

    // What the site sends to PUT /api/auth/avatar to go back to the photo you uploaded before
    public const string UsePhoto = "photo";

    public static string NewId() => RandomNumberGenerator.GetHexString(IdLength, lowercase: true);

    public static string KeyFor(string photoId) => KeyPrefix + photoId;

    public static bool IsPhotoKey(string? avatar) => avatar?.StartsWith(KeyPrefix, StringComparison.Ordinal) == true;

    // Whether a code from an address could be a photo's: 20 of 0-9 and a-f. Anything else is a 404
    // without asking the database.
    public static bool LooksLikeId(string id) =>
        id.Length == IdLength && id.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    // The picture's type from its first bytes, or null when it's none of the three. Browsers are told
    // this type and not to guess another (nosniff), so a file can't pass itself off as a web page.
    public static string? TypeOf(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return "image/jpeg";
        }
        // \x89 then "PNG"
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1..4].SequenceEqual("PNG"u8))
        {
            return "image/png";
        }
        return null;
    }

    // Reads the request body, or null when it's longer than MaxBytes. It stops reading as soon as it
    // passes the limit, so a huge upload never fills the server's memory.
    public static async Task<byte[]?> ReadAsync(Stream body, CancellationToken cancel)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await body.ReadAsync(chunk, cancel)) > 0)
        {
            if (buffer.Length + read > MaxBytes)
            {
                return null;
            }
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }
}
