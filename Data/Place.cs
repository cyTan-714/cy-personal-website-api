using System.ComponentModel.DataAnnotations;

namespace CyPersonalWebsite.Api.Data;

// How a place grades its boulder problems. v2 knows these three; another gym's own system is
// only added once its details are confirmed. Data/Grading.cs has each system's grades.
public enum GradeSystem
{
    // BUMP Bouldering's dots: 1 dot (easiest) to 12 dots, then Alien
    BumpDots,
    // The V-scale: VB (beginner), then V0 to V17
    V,
    // The Fontainebleau scale: 3 up to 9A, with + grades in between
    Font,
}

// A bouldering gym, such as BUMP Bouldering at Jaya One. Places are public: anyone can see their
// details and reviews. One row in "places", with its reviews in "place_reviews".
// The built-in places (Data/BuiltInPlaces.cs) have no AddedById; a place you add is yours to change.
public class Place
{
    public int Id { get; set; }

    // The place's address on the site, like bump-jaya-one. It never changes, so links keep working.
    [MaxLength(80)]
    public string Slug { get; set; } = "";

    // "BUMP Bouldering"
    [MaxLength(60)]
    public string Name { get; set; } = "";

    // "Jaya One". Null for a gym with only one location.
    [MaxLength(60)]
    public string? Branch { get; set; }

    // The city or area, such as "Petaling Jaya"
    [MaxLength(60)]
    public string Area { get; set; } = "";

    // How its walls are graded. A session there logs grades in this system unless you pick another.
    public GradeSystem GradeSystem { get; set; }

    [MaxLength(300)]
    public string? Website { get; set; }

    // A Google Maps link, for directions
    [MaxLength(300)]
    public string? MapUrl { get; set; }

    // Who added it. Null for the built-in places.
    public string? AddedById { get; set; }

    // Always stored in UTC
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

// One person's review of a place: 1 to 5 stars and, if they like, a few words.
// Each person has at most one review per place, and can change it later.
public class PlaceReview
{
    public int Id { get; set; }

    public int PlaceId { get; set; }
    public Place Place { get; set; } = null!;

    public string UserId { get; set; } = "";
    public AppUser User { get; set; } = null!;

    public int Stars { get; set; }

    [MaxLength(1000)]
    public string? Text { get; set; }

    // Always stored in UTC
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
