using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// Uploaded photos for members' pictures (Data/MemberPhoto.cs): uploading and removing your own, and the
// public address that shows one. The owner's "remove this photo" is with the Members endpoints.
public static class AvatarPhotoEndpoints
{
    public static IEndpointRouteBuilder MapAvatarPhotoEndpoints(this IEndpointRouteBuilder app)
    {
        // Upload a photo and make it your picture. The body is the picture itself (Content-Type
        // image/webp, image/jpeg or image/png), not a form: the site has already cut it to a small
        // square. A second upload replaces the first. Answers like /api/auth/me. Approved members only.
        //
        // Not a form on purpose: an image Content-Type makes the browser check with the API first
        // (CORS), as JSON does, so another website can't upload a photo with your login cookie.
        app.MapPut("/api/auth/avatar/photo", async (
            HttpRequest request, ClaimsPrincipal principal, UserManager<AppUser> users, AppDbContext db, CancellationToken cancel) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            var tooBig = Results.Problem(
                $"Keep the photo under {MemberPhotos.MaxBytes / 1024} KB.", statusCode: StatusCodes.Status413PayloadTooLarge);
            if (request.ContentLength > MemberPhotos.MaxBytes)
            {
                return tooBig;
            }
            var bytes = await MemberPhotos.ReadAsync(request.Body, cancel);
            if (bytes is null)
            {
                return tooBig;
            }
            var type = MemberPhotos.TypeOf(bytes);
            if (type is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["Photo"] = ["Use a WebP, JPEG or PNG picture."],
                });
            }

            // One photo per member: the old one goes, and the new one gets a new address
            await db.MemberPhotos.Where(p => p.UserId == user.Id).ExecuteDeleteAsync(cancel);
            var photo = new MemberPhoto
            {
                Id = MemberPhotos.NewId(),
                UserId = user.Id,
                ContentType = type,
                Bytes = bytes,
                CreatedAt = DateTime.UtcNow,
            };
            db.MemberPhotos.Add(photo);
            await db.SaveChangesAsync(cancel);

            user.Avatar = MemberPhotos.KeyFor(photo.Id);
            await users.UpdateAsync(user);

            var isOwner = principal.IsInRole(SiteOwner.Role);
            return Results.Ok(await AuthEndpoints.ToResponseAsync(db, user, isOwner, user.ApprovedAt is not null || isOwner));
        }).RequireAuthorization().RequireRateLimiting("photos");

        // Remove your photo. If it was your picture, you're back to your initials on green. Answers like
        // /api/auth/me, the same whether you had a photo or not.
        app.MapDelete("/api/auth/avatar/photo", async (ClaimsPrincipal principal, UserManager<AppUser> users, AppDbContext db) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            await RemoveAsync(db, users, user);
            var isOwner = principal.IsInRole(SiteOwner.Role);
            return Results.Ok(await AuthEndpoints.ToResponseAsync(db, user, isOwner, user.ApprovedAt is not null || isOwner));
        }).RequireAuthorization();

        // A photo, by the code in a picture's key ("photo-<code>"). Anyone can see it, like the name next
        // to it. A new upload gets a new code, so a photo never changes and browsers keep it for a year.
        app.MapGet("/api/avatars/{id}", async (string id, HttpResponse response, AppDbContext db) =>
        {
            if (!MemberPhotos.LooksLikeId(id))
            {
                return Results.NotFound();
            }
            var photo = await db.MemberPhotos
                .Where(p => p.Id == id)
                .Select(p => new { p.Bytes, p.ContentType })
                .FirstOrDefaultAsync();
            if (photo is null)
            {
                return Results.NotFound();
            }

            response.Headers.CacheControl = "public, max-age=31536000, immutable";
            // Show it only as the picture it says it is, never as a page
            response.Headers.XContentTypeOptions = "nosniff";
            response.Headers.ContentSecurityPolicy = "default-src 'none'";
            return Results.Bytes(photo.Bytes, photo.ContentType);
        });

        return app;
    }

    // Deletes a member's photo, and puts them back on initials if it was their picture. Shared with
    // the owner's "remove photo" on the Members page. Whether there was one to remove.
    internal static async Task<bool> RemoveAsync(AppDbContext db, UserManager<AppUser> users, AppUser user)
    {
        var deleted = await db.MemberPhotos.Where(p => p.UserId == user.Id).ExecuteDeleteAsync();
        if (MemberPhotos.IsPhotoKey(user.Avatar))
        {
            user.Avatar = null;
            await users.UpdateAsync(user);
        }
        return deleted > 0;
    }
}
