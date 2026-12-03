using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Data;

// The app's connection to the database. Each DbSet is a table you can query
// with LINQ, a bit like Eloquent: db.Pings.CountAsync() is like Ping::count().
// VisitEvents holds the visitor stats (see Endpoints/StatsEndpoints.cs).
//
// IdentityDbContext<AppUser> adds the account tables for us (users, roles,
// logins and so on). IDataProtectionKeyContext adds a table for the keys that
// protect the login cookie (see Program.cs).
public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser>(options), IDataProtectionKeyContext
{
    public DbSet<Ping> Pings => Set<Ping>();

    public DbSet<VisitEvent> VisitEvents => Set<VisitEvent>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
}
