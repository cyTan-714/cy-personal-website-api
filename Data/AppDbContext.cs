using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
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

    // Fine-tunes how classes map to tables, for things attributes like [MaxLength]
    // can't express. A bit like the Schema builder calls in a Laravel migration.
    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Identity sets up its own tables in here, so it has to run first
        base.OnModelCreating(builder);

        // Identity names its tables and three of its indexes itself (AspNetUsers,
        // EmailIndex...). The snake_case convention only renames names EF makes up,
        // so it leaves those alone. Here they get snake_case names like everything else.
        builder.Entity<AppUser>(users =>
        {
            users.ToTable("asp_net_users");
            users.HasIndex(user => user.NormalizedEmail).HasDatabaseName("ix_asp_net_users_normalized_email");
            users.HasIndex(user => user.NormalizedUserName).HasDatabaseName("ix_asp_net_users_normalized_user_name");
        });
        builder.Entity<IdentityRole>(roles =>
        {
            roles.ToTable("asp_net_roles");
            roles.HasIndex(role => role.NormalizedName).HasDatabaseName("ix_asp_net_roles_normalized_name");
        });
        builder.Entity<IdentityUserRole<string>>().ToTable("asp_net_user_roles");
        builder.Entity<IdentityUserClaim<string>>().ToTable("asp_net_user_claims");
        builder.Entity<IdentityUserLogin<string>>().ToTable("asp_net_user_logins");
        builder.Entity<IdentityUserToken<string>>().ToTable("asp_net_user_tokens");
        builder.Entity<IdentityRoleClaim<string>>().ToTable("asp_net_role_claims");
    }
}
