using CyPersonalWebsite.Api.Data;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Websites allowed to call this API from the browser (list is in appsettings.json)
var allowedOrigins = builder.Configuration
    .GetSection("AllowedOrigins")
    .Get<string[]>() ?? [];

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod());
});

// The database connection string never lives in this repo. On your computer it
// comes from user secrets, on Render from the ConnectionStrings__Default setting.
var rawConnectionString = builder.Configuration.GetConnectionString("Default");
var connectionString = string.IsNullOrWhiteSpace(rawConnectionString)
    ? null
    : DatabaseUrl.ToNpgsql(rawConnectionString);

// Registers AppDbContext, so any endpoint can ask for it as a parameter
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString)
           // Tables and columns in snake_case (created_at), like Laravel and most Postgres databases
           .UseSnakeCaseNamingConvention());

// At most 30 pings a minute across all visitors, so nobody can flood the free
// database. A bit like Laravel's throttle:30,1 middleware. Extra requests get 429.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("pings", limiter =>
    {
        limiter.PermitLimit = 30;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });
});

builder.Services.AddOpenApi();

var app = builder.Build();

// Stop straight away with a clear message, instead of a confusing database error later
if (connectionString is null)
{
    throw new InvalidOperationException(
        "No database connection string. On your computer, set it with " +
        "dotnet user-secrets set \"ConnectionStrings:Default\" '<Neon URL>'. " +
        "On Render, add ConnectionStrings__Default under Environment.");
}

// Apply any new migrations when the app starts, like running
// `php artisan migrate --force` in a deploy script
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors();
app.UseRateLimiter();

app.MapGet("/", () => "My API is running");

app.MapGet("/api/hello", () => new
{
    message = "Hello from the .NET API on Render!",
    serverTime = DateTime.UtcNow
});

// Saves a ping, then says how many there have been in total.
// POST rather than GET because it changes data: GET requests should only read.
app.MapPost("/api/pings", async (AppDbContext db) =>
{
    db.Pings.Add(new Ping { CreatedAt = DateTime.UtcNow });
    await db.SaveChangesAsync();
    var pingCount = await db.Pings.CountAsync();

    return new
    {
        message = "Hello from the .NET API on Render!",
        serverTime = DateTime.UtcNow,
        pingCount
    };
}).RequireRateLimiting("pings");

app.Run();
