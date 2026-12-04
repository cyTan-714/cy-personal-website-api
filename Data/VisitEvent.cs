using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Data;

// One row in the "visit_events" table for each thing a visitor does that's worth
// counting: viewing a page, or a click like downloading the resume.
// No cookie or browser details are kept, and the visitor's IP address only in a shortened form, for
// 60 days (see Endpoints/VisitorIp.cs): enough to see roughly where visits come from, without
// pointing at one person.
//
// [Index] adds a database index on created_at, because the stats always ask for
// "everything since a date". [MaxLength(40)] makes the column varchar(40), like
// $table->string('name', 40) in a Laravel migration.
[Index(nameof(CreatedAt))]
public class VisitEvent
{
    public long Id { get; set; }

    // What happened, e.g. "page_view" or "resume_download" (the full list is in StatsEndpoints.cs)
    [MaxLength(40)]
    public string Name { get; set; } = "";

    // The page it happened on, e.g. "/projects"
    [MaxLength(100)]
    public string Path { get; set; } = "";

    // The website the visit came from, e.g. "linkedin.com". Only set on a visit's first page view.
    [MaxLength(100)]
    public string? Referrer { get; set; }

    // True for the first page view of a visit, so counting these gives the number of visits
    public bool Landing { get; set; }

    // The visitor's IP address, shortened: 203.0.113.0 rather than 203.0.113.57. Cleared after
    // 60 days by Services/VisitorIpCleanup.cs, while the visit itself stays for the counts.
    [MaxLength(45)]
    public string? ShortenedIp { get; set; }

    // Always stored in UTC
    public DateTime CreatedAt { get; set; }
}
