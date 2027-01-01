using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using CyPersonalWebsite.Api.Data;
using CyPersonalWebsite.Api.Endpoints;
using CyPersonalWebsite.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

// `dotnet run -- generate-vapid-keys` prints a new key pair for notifications (Services/PushOptions.cs)
// and stops, like a one-off artisan command. Put the two keys in Render and in your user secrets.
if (args.Contains("generate-vapid-keys"))
{
    var keys = WebPush.VapidHelper.GenerateVapidKeys();
    Console.WriteLine("A new key pair for notifications. Keep the private key secret: never in the repo.");
    Console.WriteLine();
    Console.WriteLine("On this computer, run these two lines:");
    Console.WriteLine($"  dotnet user-secrets set \"Push:VapidPublicKey\" \"{keys.PublicKey}\"");
    Console.WriteLine($"  dotnet user-secrets set \"Push:VapidPrivateKey\" \"{keys.PrivateKey}\"");
    Console.WriteLine();
    Console.WriteLine("On Render (Environment), add two variables, each with only the key as its value:");
    Console.WriteLine($"  Push__VapidPublicKey   {keys.PublicKey}");
    Console.WriteLine($"  Push__VapidPrivateKey  {keys.PrivateKey}");
    return;
}

var builder = WebApplication.CreateBuilder(args);

// Websites allowed to call this API from the browser (list is in appsettings.json).
// AllowCredentials lets them send the login cookie along with their requests.
var allowedOrigins = builder.Configuration
    .GetSection("AllowedOrigins")
    .Get<string[]>() ?? [];

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials());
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

// Accounts, with ASP.NET Core Identity. Like Laravel's built-in auth, it hashes
// passwords, checks password rules and locks an account after too many wrong passwords.
builder.Services
    .AddIdentity<AppUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;

        // Long passwords rather than complicated ones
        options.Password.RequiredLength = 10;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;

        // 5 wrong passwords in a row lock the account for 5 minutes
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);

        // Left off on purpose: the login endpoint checks for a confirmed email itself, after the
        // password, so it never tells a stranger that an email has an unconfirmed account
        options.SignIn.RequireConfirmedEmail = false;

        // Password reset links use their own provider, so they last an hour instead of a day
        options.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider.ProviderName;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    // Makes the one-time tokens in email links (confirm your email, and later reset your password)
    .AddDefaultTokenProviders()
    .AddTokenProvider<PasswordResetTokenProvider>(PasswordResetTokenProvider.ProviderName)
    // Adds the "pending" claim to the login cookie of accounts waiting for approval (Data/MemberApproval.cs)
    .AddClaimsPrincipalFactory<MemberClaimsFactory>();

// Signing in gives the browser a cookie, which it then sends with every request
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "cy_auth";
    // JavaScript can't read it, so a malicious script can't steal it
    options.Cookie.HttpOnly = true;
    // Other websites' requests don't carry it, which protects against forged requests (CSRF)
    options.Cookie.SameSite = SameSiteMode.Lax;
    // HTTPS only in production. On your computer the API runs on plain http://localhost.
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    // Stay signed in for 30 days; using the site renews it
    options.ExpireTimeSpan = TimeSpan.FromDays(30);
    options.SlidingExpiration = true;

    // This is an API, so answer 401 or 403 instead of redirecting to a login page
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

// How often a login cookie is checked against its account, like Laravel's AuthenticateSession
// middleware. Changing the password (or the Owner role) renews the account's security stamp, and a
// cookie with the old one stops working at its next check. Identity's default is 30 minutes; 5 means a
// password reset signs out other devices within a few minutes, for one small database read per
// signed-in person every 5 minutes.
builder.Services.Configure<SecurityStampValidatorOptions>(options =>
    options.ValidationInterval = TimeSpan.FromMinutes(5));

// The keys that protect the login cookie are kept in the database. Otherwise they'd
// be lost each time Render restarts the free server, and everyone would be signed out.
// (Laravel's APP_KEY plays the same role: change it and every session breaks.)
builder.Services
    .AddDataProtection()
    .SetApplicationName("cy-personal-website-api")
    .PersistKeysToDbContext<AppDbContext>();

// The "Owner" policy lets only the site's owner in: the account with the Owner role (see
// Data/SiteOwner.cs). An endpoint asks for it with RequireAuthorization(SiteOwner.Policy), a bit
// like a Laravel gate used as middleware, ->middleware('can:owner').
//
// The default policy, used by every plain RequireAuthorization(), asks for an approved account: signed
// in and not waiting for the owner (see Data/MemberApproval.cs). A waiting account gets 403 everywhere
// except the endpoints that ask for the SignedIn policy instead, like /api/auth/me.
builder.Services.AddAuthorization(options =>
{
    options.DefaultPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .RequireAssertion(context => !MemberApproval.IsPending(context.User))
        .Build();
    options.AddPolicy(MemberApproval.SignedInPolicy, policy => policy.RequireAuthenticatedUser());
    options.AddPolicy(SiteOwner.Policy, policy => policy.RequireRole(SiteOwner.Role));
});

// Rate limits, a bit like Laravel's throttle middleware. Extra requests get 429.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // At most 30 pings a minute across all visitors, so nobody can flood the free database
    options.AddFixedWindowLimiter("pings", limiter =>
    {
        limiter.PermitLimit = 30;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });

    // At most 10 sign-in or sign-up attempts a minute, to slow down password guessing
    options.AddFixedWindowLimiter("auth", limiter =>
    {
        limiter.PermitLimit = 10;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });

    // At most 20 photo uploads a minute in total, so nobody can fill the free database with them
    options.AddFixedWindowLimiter("photos", limiter =>
    {
        limiter.PermitLimit = 20;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });

    // At most 20 test notifications a minute in total, so "Send a test" can't be used to flood phones
    options.AddFixedWindowLimiter("push-test", limiter =>
    {
        limiter.PermitLimit = 20;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });

    // At most 60 coach's note requests a minute in total (Part 109). Most are answered from the database;
    // the AI model is asked once a week per member at most, under a daily limit of its own.
    options.AddFixedWindowLimiter("coach", limiter =>
    {
        limiter.PermitLimit = 60;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });

    // At most 20 notes in 10 minutes for each member (Part 161), so nobody can flood someone's session. A
    // partition is a counter of its own: Limit::perMinutes(10, 20)->by($user->id) in Laravel.
    options.AddPolicy("notes", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindUserId() ?? "",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));

    // At most 120 visitor events a minute in total: plenty for real visits,
    // while a script can't fill the database
    options.AddFixedWindowLimiter("events", limiter =>
    {
        limiter.PermitLimit = 120;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });
});

// The tracker's fixed choices, like "barbell" or "summary", travel as words in the JSON
// instead of numbers. allowIntegerValues: false turns away numbers like 7 that match no choice.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(
        new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));

// Every error reply gets a code next to its English text, so the site can show it in the member's
// language (Endpoints/ErrorCodes.cs). Results.Problem and Results.ValidationProblem go through this.
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ErrorCodes.Add);

// Clears visitors' shortened IP addresses after 60 days (see Services/VisitorIpCleanup.cs)
builder.Services.AddHostedService<VisitorIpCleanup>();
// Deletes accounts that didn't confirm their email within a week (see Services/UnconfirmedAccountCleanup.cs)
builder.Services.AddHostedService<UnconfirmedAccountCleanup>();

// Emails go through Resend when there's an API key (Services/ResendMailer.cs), and to the log when
// there isn't (Services/Mailer.cs), like switching MAIL_MAILER between resend and log in Laravel's .env.
var resend = builder.Configuration.GetSection(ResendOptions.Section).Get<ResendOptions>() ?? new ResendOptions();
if (!string.IsNullOrWhiteSpace(resend.ApiKey))
{
    if (string.IsNullOrWhiteSpace(resend.From))
    {
        throw new InvalidOperationException("Resend:From is empty. Set the sender, such as \"Name <no-reply@your-domain>\".");
    }
    builder.Services.AddSingleton(resend);
    builder.Services.AddHttpClient<IMailer, ResendMailer>(http => ResendMailer.Configure(http, resend));
}
else
{
    builder.Services.AddSingleton<IMailer, LogMailer>();
}

// The AI model behind the weekly coach's note (Part 108): Groq's free plan when there's a key
// (Services/GroqClient.cs), and a stand-in when there isn't (Services/Llm.cs), the same switch as emails.
var groq = builder.Configuration.GetSection(GroqOptions.Section).Get<GroqOptions>() ?? new GroqOptions();
if (!string.IsNullOrWhiteSpace(groq.ApiKey))
{
    builder.Services.AddSingleton(groq);
    builder.Services.AddHttpClient<ILlmClient, GroqClient>(http => GroqClient.Configure(http, groq));
}
else
{
    builder.Services.AddSingleton<ILlmClient, LogLlm>();
}
// Writes the notes: the week's facts, one question to the model, a check of the answer (Part 109)
builder.Services.AddScoped<CoachNoteWriter>();

// Notifications on members' phones (Part 81): the keys from the "Push" settings, a queue the endpoints
// drop notifications in, and a background worker that sends them (Services/PushQueue.cs)
var push = builder.Configuration.GetSection(PushOptions.Section).Get<PushOptions>() ?? new PushOptions();
push.Validate();
builder.Services.AddSingleton(push);
builder.Services.AddSingleton<PushQueue>();
builder.Services.AddHttpClient<PushSender>(http => http.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHostedService<PushWorker>();

// A small in-memory cache, like Laravel's 'array' cache store. Password reset uses it to space out emails.
builder.Services.AddMemoryCache();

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
// `php artisan migrate --force` in a deploy script. Then give the Owner role to the account in
// Site:OwnerEmail, and take it from anyone else (see Data/SiteOwner.cs).
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
    await SiteOwner.SyncRoleAsync(scope.ServiceProvider, app.Configuration);
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors();
// Read the login cookie to find out who is calling, then check they're allowed in.
// These come after UseCors, so even a 401 answer has the CORS headers the browser needs.
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapGet("/", () => "My API is running");

// The other endpoints live in the Endpoints folder, like routes files in Laravel
app.MapPingEndpoints();
app.MapAuthEndpoints();
// Forgot password: a reset link by email, then a new password
app.MapPasswordResetEndpoints();
app.MapStatsEndpoints();
// The owner's Members page: approving or rejecting sign-ups
app.MapMemberEndpoints();
// The exercise tracker. Every one of these needs you signed in.
app.MapExerciseEndpoints();
app.MapWorkoutEndpoints();
app.MapSessionEndpoints();
// "I trained today", and the activities members add themselves
app.MapTrainedEndpoints();
app.MapActivityEndpoints();
app.MapSettingsEndpoints();
app.MapPrivacyZoneEndpoints();
app.MapWeightEndpoints();
app.MapDashboardEndpoints();
app.MapIslandEndpoints();
// Bouldering places, their reviews and the grade systems. Anyone can read these;
// adding a place or writing a review needs you signed in.
app.MapPlaceEndpoints();
// The sessions at a place, from everyone, as the caller may see them
app.MapPlaceSessionEndpoints();
// The public tracker page. Anyone can read it: it shows the site owner's log (Site:OwnerEmail),
// and only the sessions the owner has shared.
app.MapPublicTrackerEndpoints();
app.MapMemberPageEndpoints();
app.MapFeedEndpoints();
// The Community neighbourhood: members' small islands, visiting one, and building your own
app.MapCommunityIslandEndpoints();
// The insides of the places on your island, such as the gym
app.MapIslandRoomEndpoints();
app.MapKudosEndpoints();
// Notes members leave on each other's sessions, and your mailbox
app.MapNoteEndpoints();
// Members' uploaded photos: uploading and removing your own, and the address that shows one
app.MapAvatarPhotoEndpoints();
// Notifications on members' phones: turning them on for a phone, which ones you get, a test
app.MapPushEndpoints();
// The weekly coach's note on Home, written by an AI model, and turning it on or off
app.MapCoachNoteEndpoints();

app.Run();
