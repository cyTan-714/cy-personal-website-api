using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Data;

// The app's connection to the database. Each DbSet is a table you can query
// with LINQ, a bit like Eloquent: db.Pings.CountAsync() is like Ping::count().
// The options (which database, which naming style) come from Program.cs
// through dependency injection.
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Ping> Pings => Set<Ping>();
}
