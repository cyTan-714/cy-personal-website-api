using System.Security.Claims;
using System.Text.RegularExpressions;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// What the site sends to add a place, or to change one you added. Branch, Website and MapUrl
// are optional; a blank one is saved as null.
public record SavePlaceRequest(string Name, string? Branch, string Area, GradeSystem? GradeSystem, string? Website, string? MapUrl);

// What the site sends to rate a place: 1 to 5 stars and, if you like, a few words
public record SaveReviewRequest(int Stars, string? Text);

// A place in a list. ReviewCount and AverageStars cover everyone's reviews. For a signed-in
// visitor, IsMine says they added the place, LastVisitAt is when their latest session there
// started and MyStars is their own rating. For anyone else those are false and null.
public record PlaceListItem(
    int Id,
    string Slug,
    string Name,
    string? Branch,
    string Area,
    GradeSystem GradeSystem,
    string? Website,
    string? MapUrl,
    bool IsBuiltIn,
    bool IsMine,
    int ReviewCount,
    double? AverageStars,
    DateTime? LastVisitAt,
    int? MyStars);

// One place with its reviews (newest first) and its other branches: places with the same name
public record PlaceResponse(
    int Id,
    string Slug,
    string Name,
    string? Branch,
    string Area,
    GradeSystem GradeSystem,
    string? Website,
    string? MapUrl,
    bool IsBuiltIn,
    bool IsMine,
    int ReviewCount,
    double? AverageStars,
    List<ReviewResponse> Reviews,
    List<BranchResponse> OtherBranches);

// A review as anyone can see it. AuthorName is the writer's display name, never their email,
// and null if they haven't set one. AuthorAvatar is their picture's key, null for initials.
public record ReviewResponse(int Id, string? AuthorName, int Stars, string? Text, DateTime CreatedAt, DateTime UpdatedAt, bool IsMine, string? AuthorAvatar);

public record BranchResponse(int Id, string Slug, string? Branch, string Area);

// One grade. For BUMP's dots it comes with Gear Loop's rough V-scale and Font estimates;
// for the other systems those are null.
public record GradeInfo(string Grade, string? ApproxV, string? ApproxFont);

// A grade system with its grades, easiest first. EstimatesSource and EstimatesUrl say where
// the estimates come from, for the systems that have them.
public record GradeSystemInfo(GradeSystem System, List<GradeInfo> Grades, string? EstimatesSource, string? EstimatesUrl);

// Bouldering places, their reviews and the grade systems. Places are public, so the GET endpoints
// answer everyone; adding or changing a place, and reviewing one, need you signed in.
// "partial" lets .NET write the code for the [GeneratedRegex] pattern at the bottom.
public static partial class PlaceEndpoints
{
    private const string LinkMessage = "Use a full web address of up to 300 characters, starting with https://.";

    public static IEndpointRouteBuilder MapPlaceEndpoints(this IEndpointRouteBuilder app)
    {
        // The three grade systems with their grades, for the grade pickers and the place page
        app.MapGet("/api/grading", () => Results.Ok(Enum.GetValues<GradeSystem>().Select(DescribeSystem).ToList()));

        // Two groups with the same prefix: one anyone can call, one that needs you signed in
        var publicRoutes = app.MapGroup("/api/places");
        var signedInRoutes = app.MapGroup("/api/places").RequireAuthorization();

        // Every place. Signed in, the places you've climbed at come first, most recent first,
        // then the rest A to Z. For anyone else, all of them A to Z.
        publicRoutes.MapGet("/", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.FindUserId();
            var places = await db.Places.AsNoTracking().ToListAsync();
            var ratings = await LoadRatingsAsync(db);

            var lastVisits = new Dictionary<int, DateTime>();
            var myStars = new Dictionary<int, int>();
            if (userId is not null)
            {
                // Like ->groupBy('place_id')->selectRaw('max(started_at)') in Laravel
                var visits = await db.TrainingSessions
                    .Where(s => s.UserId == userId && s.PlaceId != null)
                    .GroupBy(s => s.PlaceId)
                    .Select(group => new { PlaceId = group.Key, LastVisitAt = group.Max(s => s.StartedAt) })
                    .ToListAsync();
                lastVisits = visits.ToDictionary(visit => visit.PlaceId!.Value, visit => visit.LastVisitAt);

                myStars = await db.PlaceReviews
                    .Where(r => r.UserId == userId)
                    .ToDictionaryAsync(r => r.PlaceId, r => r.Stars);
            }

            var items = places
                // A place you've never climbed at has no last visit, so it comes after the others
                .OrderByDescending(p => lastVisits.GetValueOrDefault(p.Id))
                .ThenBy(p => p.Name)
                .ThenBy(p => p.Branch)
                .Select(p =>
                {
                    var rating = ratings.GetValueOrDefault(p.Id);
                    return new PlaceListItem(
                        p.Id,
                        p.Slug,
                        p.Name,
                        p.Branch,
                        p.Area,
                        p.GradeSystem,
                        p.Website,
                        p.MapUrl,
                        IsBuiltIn: p.AddedById is null,
                        IsMine: userId is not null && p.AddedById == userId,
                        ReviewCount: rating?.Count ?? 0,
                        AverageStars: rating?.Average,
                        LastVisitAt: lastVisits.TryGetValue(p.Id, out var lastVisit) ? lastVisit : null,
                        MyStars: myStars.TryGetValue(p.Id, out var stars) ? stars : null);
                })
                .ToList();
            return Results.Ok(items);
        });

        // One place by its address on the site, such as bump-jaya-one
        publicRoutes.MapGet("/{slug}", async (string slug, ClaimsPrincipal user, AppDbContext db) =>
        {
            var place = await db.Places.AsNoTracking().FirstOrDefaultAsync(p => p.Slug == slug);
            return place is null ? Results.NotFound() : Results.Ok(await ToResponseAsync(db, place, user.FindUserId()));
        });

        // Add a place, such as a gym you're trying for the first time. Places are public. If one
        // with the same name and branch is already there, the answer is 409 with its id and slug,
        // so the site can simply pick that one.
        signedInRoutes.MapPost("/", async (SavePlaceRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var (fields, errors) = Check(request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var existing = await FindByNameAsync(db, fields.Name, fields.Branch);
            if (existing is not null)
            {
                return NameTaken(existing);
            }

            var now = DateTime.UtcNow;
            var place = new Place
            {
                Slug = await UniqueSlugAsync(db, SlugFrom(fields.Name, fields.Branch)),
                AddedById = userId,
                CreatedAt = now,
            };
            Apply(place, fields, now);
            db.Places.Add(place);
            await db.SaveChangesAsync();

            return Results.Created($"/api/places/{place.Slug}", await ToResponseAsync(db, place, userId));
        });

        // Change a place you added. Its slug stays the same, so links to it keep working.
        signedInRoutes.MapPut("/{id:int}", async (int id, SavePlaceRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var place = await db.Places.FindAsync(id);
            if (place is null)
            {
                return Results.NotFound();
            }
            if (place.AddedById != userId)
            {
                return Results.Problem(
                    place.AddedById is null
                        ? "Built-in places can't be changed."
                        : "Only the person who added a place can change it.",
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var (fields, errors) = Check(request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var existing = await FindByNameAsync(db, fields.Name, fields.Branch);
            if (existing is not null && existing.Id != place.Id)
            {
                return NameTaken(existing);
            }

            Apply(place, fields, DateTime.UtcNow);
            await db.SaveChangesAsync();
            return Results.Ok(await ToResponseAsync(db, place, userId));
        });

        // Rate a place, or change your rating: { "stars": 5, "text": "..." }. One review per
        // person and place, so sending it again updates the one you wrote.
        signedInRoutes.MapPut("/{id:int}/review", async (int id, SaveReviewRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            if (!await db.Places.AnyAsync(p => p.Id == id))
            {
                return Results.NotFound();
            }

            var errors = new Dictionary<string, string[]>();
            if (request.Stars is < 1 or > 5)
            {
                errors["stars"] = ["Give 1 to 5 stars."];
            }
            if (request.Text?.Length > 1000)
            {
                errors["text"] = ["Keep the review to 1,000 characters."];
            }
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            // Like Eloquent's updateOrCreate
            var now = DateTime.UtcNow;
            var review = await db.PlaceReviews.FirstOrDefaultAsync(r => r.PlaceId == id && r.UserId == userId);
            if (review is null)
            {
                review = new PlaceReview { PlaceId = id, UserId = userId, CreatedAt = now };
                db.PlaceReviews.Add(review);
            }
            review.Stars = request.Stars;
            review.Text = TrackerRules.CleanNote(request.Text);
            review.UpdatedAt = now;
            await db.SaveChangesAsync();

            var author = await db.Users.Where(u => u.Id == userId).Select(u => new { u.DisplayName, u.Avatar }).FirstOrDefaultAsync();
            return Results.Ok(new ReviewResponse(
                review.Id, author?.DisplayName, review.Stars, review.Text, review.CreatedAt, review.UpdatedAt, IsMine: true, author?.Avatar));
        });

        // Take your review of a place back
        signedInRoutes.MapDelete("/{id:int}/review", async (int id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            var deleted = await db.PlaceReviews
                .Where(r => r.PlaceId == id && r.UserId == userId)
                .ExecuteDeleteAsync();
            return deleted == 0 ? Results.NotFound() : Results.NoContent();
        });

        return app;
    }

    // A grade system with its grades, plus Gear Loop's estimates for BUMP's dots
    private static GradeSystemInfo DescribeSystem(GradeSystem system)
    {
        var hasEstimates = system == GradeSystem.BumpDots;
        var grades = Grading.GradesOf(system)
            .Select((grade, i) => hasEstimates
                ? new GradeInfo(grade, Grading.BumpEstimates[i].V, Grading.BumpEstimates[i].Font)
                : new GradeInfo(grade, null, null))
            .ToList();
        return new GradeSystemInfo(
            system,
            grades,
            hasEstimates ? Grading.EstimatesSource : null,
            hasEstimates ? Grading.EstimatesUrl : null);
    }

    // A place ready to send: its details, everyone's reviews (newest first) and its other branches
    private static async Task<PlaceResponse> ToResponseAsync(AppDbContext db, Place place, string? userId)
    {
        var reviews = await db.PlaceReviews
            .Where(r => r.PlaceId == place.Id)
            .OrderByDescending(r => r.UpdatedAt)
            .Select(r => new ReviewResponse(r.Id, r.User.DisplayName, r.Stars, r.Text, r.CreatedAt, r.UpdatedAt, r.UserId == userId, r.User.Avatar))
            .ToListAsync();

        var otherBranches = await db.Places
            .Where(p => p.Name == place.Name && p.Id != place.Id)
            .OrderBy(p => p.Branch)
            .Select(p => new BranchResponse(p.Id, p.Slug, p.Branch, p.Area))
            .ToListAsync();

        return new PlaceResponse(
            place.Id,
            place.Slug,
            place.Name,
            place.Branch,
            place.Area,
            place.GradeSystem,
            place.Website,
            place.MapUrl,
            IsBuiltIn: place.AddedById is null,
            IsMine: userId is not null && place.AddedById == userId,
            ReviewCount: reviews.Count,
            AverageStars: reviews.Count == 0 ? null : Math.Round(reviews.Average(r => r.Stars), 1),
            Reviews: reviews,
            OtherBranches: otherBranches);
    }

    // How many reviews each place has, and their average stars to one decimal place
    private sealed record Rating(int Count, double Average);

    private static async Task<Dictionary<int, Rating>> LoadRatingsAsync(AppDbContext db)
    {
        var rows = await db.PlaceReviews
            .GroupBy(r => r.PlaceId)
            .Select(group => new { PlaceId = group.Key, Count = group.Count(), Average = group.Average(r => r.Stars) })
            .ToListAsync();
        return rows.ToDictionary(row => row.PlaceId, row => new Rating(row.Count, Math.Round(row.Average, 1)));
    }

    // A place's details, tidied up: no extra spaces, and a blank optional field becomes null
    private sealed record PlaceFields(
        string Name, string? Branch, string Area, GradeSystem GradeSystem, string? Website, string? MapUrl);

    // The checks for adding or changing a place, like the rules() of a Laravel form request
    private static (PlaceFields Fields, Dictionary<string, string[]> Errors) Check(SavePlaceRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        var name = TrackerRules.CleanName(request.Name);
        var branch = TrackerRules.CleanName(request.Branch);
        var area = TrackerRules.CleanName(request.Area);
        var website = request.Website?.Trim() ?? "";
        var mapUrl = request.MapUrl?.Trim() ?? "";

        if (name.Length is 0 or > 60)
        {
            errors["name"] = ["Give the place a name of up to 60 characters."];
        }
        if (branch.Length > 60)
        {
            errors["branch"] = ["Keep the branch to 60 characters."];
        }
        if (area.Length is 0 or > 60)
        {
            errors["area"] = ["Add the city or area, in up to 60 characters."];
        }
        if (request.GradeSystem is null)
        {
            errors["gradeSystem"] = ["Choose how the walls are graded."];
        }
        if (website.Length > 0 && !TrackerRules.IsWebLink(website))
        {
            errors["website"] = [LinkMessage];
        }
        if (mapUrl.Length > 0 && !TrackerRules.IsWebLink(mapUrl))
        {
            errors["mapUrl"] = [LinkMessage];
        }

        var fields = new PlaceFields(
            name,
            branch.Length == 0 ? null : branch,
            area,
            request.GradeSystem ?? GradeSystem.V,
            website.Length == 0 ? null : website,
            mapUrl.Length == 0 ? null : mapUrl);
        return (fields, errors);
    }

    private static void Apply(Place place, PlaceFields fields, DateTime now)
    {
        place.Name = fields.Name;
        place.Branch = fields.Branch;
        place.Area = fields.Area;
        place.GradeSystem = fields.GradeSystem;
        place.Website = fields.Website;
        place.MapUrl = fields.MapUrl;
        place.UpdatedAt = now;
    }

    // A place with this name and branch, whatever the upper and lower case
    private static Task<Place?> FindByNameAsync(AppDbContext db, string name, string? branch)
    {
        var lowerName = name.ToLowerInvariant();
        if (branch is null)
        {
            return db.Places.FirstOrDefaultAsync(p => p.Name.ToLower() == lowerName && p.Branch == null);
        }
        var lowerBranch = branch.ToLowerInvariant();
        return db.Places.FirstOrDefaultAsync(p =>
            p.Name.ToLower() == lowerName && p.Branch != null && p.Branch.ToLower() == lowerBranch);
    }

    private static IResult NameTaken(Place existing) => Results.Problem(
        existing.Branch is null
            ? $"There's already a place called {existing.Name}."
            : $"There's already a place called {existing.Name}, {existing.Branch}.",
        statusCode: StatusCodes.Status409Conflict,
        extensions: new Dictionary<string, object?> { ["placeId"] = existing.Id, ["slug"] = existing.Slug });

    // "BUMP Bouldering" and "Jaya One" become "bump-bouldering-jaya-one". Anything other than
    // a to z and 0 to 9 turns into a dash, and a name with none of those becomes "place".
    private static string SlugFrom(string name, string? branch)
    {
        var slug = NotSlugCharacters().Replace($"{name} {branch}".ToLowerInvariant(), "-").Trim('-');
        if (slug.Length > 60)
        {
            slug = slug[..60].TrimEnd('-');
        }
        return slug.Length == 0 ? "place" : slug;
    }

    // The slug, or the slug with -2, -3 and so on after it when another place has it already
    private static async Task<string> UniqueSlugAsync(AppDbContext db, string slug)
    {
        var taken = await db.Places
            .Where(p => p.Slug == slug || p.Slug.StartsWith(slug + "-"))
            .Select(p => p.Slug)
            .ToListAsync();
        if (!taken.Contains(slug))
        {
            return slug;
        }

        var number = 2;
        while (taken.Contains($"{slug}-{number}"))
        {
            number++;
        }
        return $"{slug}-{number}";
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotSlugCharacters();
}
