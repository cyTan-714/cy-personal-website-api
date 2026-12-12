using System.ComponentModel.DataAnnotations;

namespace CyPersonalWebsite.Api.Data;

// A place a member hides from their routes, like home or work. One row in "privacy_zones", up to 10 per
// member, deleted with the account. Everyone else sees a gap in any route that passes through it (see
// Data/RoutePrivacy.cs); only the member sees the zone itself.
//
// The gap isn't centred on the spot the member picked. When the zone is made, its middle is moved a
// random distance (up to half the radius) in a random direction, and that's the circle cut out of
// routes. The picked spot is always well inside the gap, but the gap's edge no longer points at it:
// someone who traces the edges of many cut routes finds the moved middle, not the front door.
public class PrivacyZone
{
    public int Id { get; set; }

    public string UserId { get; set; } = "";

    // "Home", "Office": only the member sees it
    [MaxLength(40)]
    public string Name { get; set; } = "";

    // Where the member put it, in millionths of a degree. Only ever sent back to them.
    public int LatE6 { get; set; }
    public int LonE6 { get; set; }

    // The middle of the gap others see: the spot above, moved at random. Never sent to anyone.
    public int HiddenLatE6 { get; set; }
    public int HiddenLonE6 { get; set; }

    // 200, 500 or 1000 metres
    public int RadiusM { get; set; }

    // Always stored in UTC
    public DateTime CreatedAt { get; set; }
}
