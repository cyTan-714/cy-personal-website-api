using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CyPersonalWebsite.Api.Data;

// The app's connection to the database. Each DbSet is a table you can query
// with LINQ, a bit like Eloquent: db.Pings.CountAsync() is like Ping::count().
// VisitEvents holds the visitor stats (see Endpoints/StatsEndpoints.cs), and the
// sets after it hold the exercise tracker (set up in ConfigureTracker, below):
// the gym, then bouldering and its places, then body weight.
//
// IdentityDbContext<AppUser> adds the account tables for us (users, roles,
// logins and so on). IDataProtectionKeyContext adds a table for the keys that
// protect the login cookie (see Program.cs).
public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser>(options), IDataProtectionKeyContext
{
    public DbSet<Ping> Pings => Set<Ping>();

    public DbSet<VisitEvent> VisitEvents => Set<VisitEvent>();

    public DbSet<Exercise> Exercises => Set<Exercise>();
    public DbSet<ExerciseStep> ExerciseSteps => Set<ExerciseStep>();
    public DbSet<OwnActivity> OwnActivities => Set<OwnActivity>();
    public DbSet<Workout> Workouts => Set<Workout>();
    public DbSet<WorkoutExercise> WorkoutExercises => Set<WorkoutExercise>();
    public DbSet<TrainingSession> TrainingSessions => Set<TrainingSession>();
    public DbSet<SessionExercise> SessionExercises => Set<SessionExercise>();
    public DbSet<SessionSet> SessionSets => Set<SessionSet>();
    public DbSet<TrackerSettings> TrackerSettings => Set<TrackerSettings>();
    public DbSet<SessionClimb> SessionClimbs => Set<SessionClimb>();
    public DbSet<SessionComment> SessionComments => Set<SessionComment>();
    public DbSet<SessionKudos> SessionKudos => Set<SessionKudos>();
    public DbSet<SessionNote> SessionNotes => Set<SessionNote>();
    public DbSet<SessionRoute> SessionRoutes => Set<SessionRoute>();
    public DbSet<PrivacyZone> PrivacyZones => Set<PrivacyZone>();
    public DbSet<Place> Places => Set<Place>();
    public DbSet<PlaceReview> PlaceReviews => Set<PlaceReview>();
    public DbSet<WeighIn> WeighIns => Set<WeighIn>();
    public DbSet<BodyGoal> BodyGoals => Set<BodyGoal>();
    public DbSet<MemberPhoto> MemberPhotos => Set<MemberPhoto>();
    public DbSet<PushDevice> PushDevices => Set<PushDevice>();
    public DbSet<CoachNote> CoachNotes => Set<CoachNote>();
    public DbSet<IslandUnlock> IslandUnlocks => Set<IslandUnlock>();
    public DbSet<CommunityIsland> CommunityIslands => Set<CommunityIsland>();
    public DbSet<IslandRoom> IslandRooms => Set<IslandRoom>();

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
            // The database's own default, so accounts that existed before this column get today's
            // date rather than year 1, which the clean-up of unconfirmed accounts would take as ancient
            users.Property(user => user.CreatedAt).HasDefaultValueSql("now()");
            // Accounts that existed before languages get English, which is what they've had all along
            users.Property(user => user.Language).HasDefaultValue(Languages.English);
            // New accounts start with the site's own colour, peach
            users.Property(user => user.AccentColour).HasDefaultValue(AccentColours.Default);
            // One account per handle. Postgres treats every NULL as different, so any number of accounts
            // can have no handle. Handles are saved in lower case, so this also stops Aina next to aina.
            users.HasIndex(user => user.Handle).IsUnique();
        });
        // Members' uploaded photos (Data/MemberPhoto.cs): one per member, gone with the account
        builder.Entity<MemberPhoto>(photos =>
        {
            photos.ToTable("member_photos");
            photos.HasIndex(p => p.UserId).IsUnique();
            photos.HasOne<AppUser>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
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

        ConfigureTracker(builder);
    }

    // The exercise tracker's tables. Every row belongs to a user, and deleting a user
    // deletes their rows too: OnDelete(Cascade) is ->cascadeOnDelete() in a Laravel migration.
    private static void ConfigureTracker(ModelBuilder builder)
    {
        builder.Entity<Exercise>(exercises =>
        {
            // Numbering starts at 1000, so the built-in list keeps 1 to 999 for itself
            exercises.Property(e => e.Id).HasIdentityOptions(startValue: 1000);
            // Enums are stored as words ("Barbell") rather than numbers, so rows read well in SQL
            exercises.Property(e => e.Muscle).HasConversion<string>().HasMaxLength(20);
            exercises.Property(e => e.Equipment).HasConversion<string>().HasMaxLength(20);
            exercises.HasOne<AppUser>().WithMany().HasForeignKey(e => e.OwnerId).OnDelete(DeleteBehavior.Cascade);
            // No two exercises with the same name for the same owner. Postgres usually treats
            // every NULL as different, so AreNullsDistinct(false) covers the built-in list too.
            exercises.HasIndex(e => new { e.OwnerId, e.Name }).IsUnique().AreNullsDistinct(false);
            exercises.HasData(StarterExercises.All);
        });

        builder.Entity<ExerciseStep>(steps =>
        {
            // The primary key is the pair (user_id, exercise_id): one step per user and exercise
            steps.HasKey(s => new { s.UserId, s.ExerciseId });
            steps.HasOne<AppUser>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
            steps.HasOne<Exercise>().WithMany().HasForeignKey(s => s.ExerciseId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Workout>(workouts =>
        {
            workouts.HasOne<AppUser>().WithMany().HasForeignKey(w => w.UserId).OnDelete(DeleteBehavior.Cascade);
            workouts.HasMany(w => w.Exercises).WithOne().HasForeignKey(we => we.WorkoutId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<WorkoutExercise>(items =>
        {
            items.HasOne(we => we.Exercise).WithMany().HasForeignKey(we => we.ExerciseId).OnDelete(DeleteBehavior.Cascade);
            // Each exercise at most once per workout
            items.HasIndex(we => new { we.WorkoutId, we.ExerciseId }).IsUnique();
        });

        builder.Entity<TrainingSession>(sessions =>
        {
            sessions.Property(s => s.Type).HasConversion<string>().HasMaxLength(20);
            sessions.Property(s => s.TrainedAs).HasConversion<string>().HasMaxLength(20);
            sessions.Property(s => s.Visibility).HasConversion<string>().HasMaxLength(20);
            sessions.HasOne<AppUser>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
            // Deleting a workout keeps its sessions; they just lose the link (->nullOnDelete())
            sessions.HasOne<Workout>().WithMany().HasForeignKey(s => s.WorkoutId).OnDelete(DeleteBehavior.SetNull);
            sessions.HasMany(s => s.Exercises).WithOne(se => se.Session).HasForeignKey(se => se.SessionId).OnDelete(DeleteBehavior.Cascade);
            sessions.HasMany(s => s.Climbs).WithOne(c => c.Session).HasForeignKey(c => c.SessionId).OnDelete(DeleteBehavior.Cascade);
            sessions.HasMany(s => s.Comments).WithOne().HasForeignKey(c => c.SessionId).OnDelete(DeleteBehavior.Cascade);
            // A place can't be deleted while sessions point at it, so your history keeps its places
            sessions.HasOne(s => s.Place).WithMany().HasForeignKey(s => s.PlaceId).OnDelete(DeleteBehavior.NoAction);
            sessions.Property(s => s.GradeSystem).HasConversion<string>().HasMaxLength(20);
            sessions.Property(s => s.Sport).HasConversion<string>().HasMaxLength(20);
            sessions.Property(s => s.Effort).HasConversion<string>().HasMaxLength(20);
            // Your own activities are never deleted, only taken off the list (RemovedAt), so your history
            // keeps their names. NoAction still lets a whole account go, as for exercises below.
            sessions.HasOne(s => s.OwnActivity).WithMany().HasForeignKey(s => s.OwnActivityId).OnDelete(DeleteBehavior.NoAction);
            // The sport's details as one JSON column: C# to JSON on the way in and back on the way out,
            // like $casts in Laravel. The comparer tells EF when they changed, by comparing the JSON.
            sessions.Property(s => s.Details)
                .HasColumnType("jsonb")
                .HasConversion(
                    details => details!.ToJson(),
                    json => ActivityDetails.FromJson(json),
                    new ValueComparer<ActivityDetails>(
                        (a, b) => (a == null ? null : a.ToJson()) == (b == null ? null : b.ToJson()),
                        details => details.ToJson().GetHashCode(),
                        details => details));
            // The database itself refuses to save the same session twice (see ClientId)
            sessions.HasIndex(s => new { s.UserId, s.ClientId }).IsUnique();
            // Lists of sessions are always "yours, newest first"
            sessions.HasIndex(s => new { s.UserId, s.StartedAt });
        });

        builder.Entity<OwnActivity>(activities =>
        {
            activities.Property(a => a.Icon).HasConversion<string>().HasMaxLength(20);
            activities.HasOne<AppUser>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
            // No two with the same name for the same member
            activities.HasIndex(a => new { a.UserId, a.Name }).IsUnique();
        });

        builder.Entity<SessionExercise>(items =>
        {
            // An exercise can't be deleted while your history uses it. NoAction rather than
            // Restrict, so deleting a whole account (sessions and exercises together) still works.
            items.HasOne(se => se.Exercise).WithMany().HasForeignKey(se => se.ExerciseId).OnDelete(DeleteBehavior.NoAction);
            items.HasMany(se => se.Sets).WithOne(set => set.SessionExercise).HasForeignKey(set => set.SessionExerciseId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TrackerSettings>(settings =>
        {
            // One row per account, so the user id is the primary key
            settings.HasKey(s => s.UserId);
            settings.Property(s => s.DefaultVisibility).HasConversion<string>().HasMaxLength(20);
            // The database's own default, so the settings rows that already exist get a weekly
            // target of 3 when the migration adds the column (->default(3) in Laravel)
            settings.Property(s => s.WeeklyTarget).HasDefaultValue(3);
            settings.HasOne<AppUser>().WithOne().HasForeignKey<TrackerSettings>(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SessionClimb>(climbs =>
        {
            climbs.Property(c => c.HoldColour).HasConversion<string>().HasMaxLength(20);
        });

        builder.Entity<SessionComment>(comments =>
        {
            comments.HasOne<AppUser>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SessionRoute>(routes =>
        {
            // One route per session, so the session's id is the primary key, and deleting the session
            // deletes its route (a one-to-one relation, like hasOne() with cascadeOnDelete())
            routes.HasKey(r => r.SessionId);
            routes.HasOne<TrainingSession>().WithOne(s => s.Route).HasForeignKey<SessionRoute>(r => r.SessionId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PrivacyZone>(zones =>
        {
            // A member's zones go with their account (foreignId('user_id')->cascadeOnDelete())
            zones.HasOne<AppUser>().WithMany().HasForeignKey(z => z.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // Weekly coach's notes (Data/CoachNote.cs): one per member and week, going with the account.
        // The created_at index is for counting today's notes against the daily limit.
        builder.Entity<CoachNote>(notes =>
        {
            notes.HasIndex(n => new { n.UserId, n.WeekStart }).IsUnique();
            notes.HasIndex(n => n.CreatedAt);
            notes.HasOne<AppUser>().WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // What has opened on each member's island (Data/IslandUnlock.cs), going with the account
        builder.Entity<IslandUnlock>(unlocks =>
        {
            // The primary key is the pair, so nothing opens twice
            unlocks.HasKey(u => new { u.UserId, u.Unlock });
            unlocks.Property(u => u.Unlock).HasConversion<string>().HasMaxLength(30);
            unlocks.HasOne<AppUser>().WithMany().HasForeignKey(u => u.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // The island each member builds in Community (Data/CommunityIsland.cs): one a member, going with
        // the account, with what stands on it saved as words
        builder.Entity<CommunityIsland>(islands =>
        {
            islands.HasKey(i => i.UserId);
            islands.Property(i => i.House).HasConversion<string>().HasMaxLength(20);
            islands.Property(i => i.BackLeft).HasConversion<string>().HasMaxLength(20);
            islands.Property(i => i.BackRight).HasConversion<string>().HasMaxLength(20);
            islands.Property(i => i.FrontLeft).HasConversion<string>().HasMaxLength(20);
            islands.Property(i => i.FrontRight).HasConversion<string>().HasMaxLength(20);
            islands.Property(i => i.SpotLeft).HasConversion<string>().HasMaxLength(20);
            islands.Property(i => i.SpotRight).HasConversion<string>().HasMaxLength(20);
            islands.Property(i => i.SpotFront).HasConversion<string>().HasMaxLength(20);
            islands.HasOne<AppUser>().WithOne().HasForeignKey<CommunityIsland>(i => i.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // The insides of the places on it (Data/IslandRoom.cs): one a member for each place, saved as
        // words and going with the account
        builder.Entity<IslandRoom>(rooms =>
        {
            rooms.HasKey(r => new { r.UserId, r.Place });
            rooms.Property(r => r.Place).HasConversion<string>().HasMaxLength(20);
            rooms.Property(r => r.Wall).HasConversion<string>().HasMaxLength(20);
            rooms.Property(r => r.SpotLeft).HasConversion<string>().HasMaxLength(20);
            rooms.Property(r => r.SpotFront).HasConversion<string>().HasMaxLength(20);
            rooms.Property(r => r.SpotRight).HasConversion<string>().HasMaxLength(20);
            rooms.HasOne<AppUser>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // Phones that get a member's notifications (Data/PushDevice.cs). An address belongs to one
        // account at a time, and goes with the account.
        builder.Entity<PushDevice>(devices =>
        {
            devices.HasIndex(d => d.Endpoint).IsUnique();
            devices.HasIndex(d => d.UserId);
            devices.HasOne<AppUser>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SessionKudos>(kudos =>
        {
            kudos.ToTable("session_kudos");
            // The primary key is the pair: one kudos per member and session
            kudos.HasKey(k => new { k.SessionId, k.UserId });
            kudos.HasOne<TrainingSession>().WithMany().HasForeignKey(k => k.SessionId).OnDelete(DeleteBehavior.Cascade);
            kudos.HasOne<AppUser>().WithMany().HasForeignKey(k => k.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // Notes members leave on each other's sessions (Data/SessionNote.cs), going with the session or
        // the writer's account
        builder.Entity<SessionNote>(notes =>
        {
            notes.HasIndex(n => n.SessionId);
            notes.HasIndex(n => n.UserId);
            notes.HasOne<TrainingSession>().WithMany().HasForeignKey(n => n.SessionId).OnDelete(DeleteBehavior.Cascade);
            notes.HasOne<AppUser>().WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Place>(places =>
        {
            // Numbering starts at 1000, so the built-in places keep 1 to 999 for themselves
            places.Property(p => p.Id).HasIdentityOptions(startValue: 1000);
            places.Property(p => p.GradeSystem).HasConversion<string>().HasMaxLength(20);
            places.HasIndex(p => p.Slug).IsUnique();
            // No two places with the same name and branch (a gym without branches counts too)
            places.HasIndex(p => new { p.Name, p.Branch }).IsUnique().AreNullsDistinct(false);
            // Places are shared, so deleting the account that added one keeps the place;
            // it just loses the link (->nullOnDelete())
            places.HasOne<AppUser>().WithMany().HasForeignKey(p => p.AddedById).OnDelete(DeleteBehavior.SetNull);
            places.HasData(BuiltInPlaces.All);
        });

        builder.Entity<PlaceReview>(reviews =>
        {
            reviews.HasOne(r => r.Place).WithMany().HasForeignKey(r => r.PlaceId).OnDelete(DeleteBehavior.Cascade);
            reviews.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
            // One review per person and place
            reviews.HasIndex(r => new { r.PlaceId, r.UserId }).IsUnique();
        });

        builder.Entity<WeighIn>(weighIns =>
        {
            weighIns.HasOne<AppUser>().WithMany().HasForeignKey(w => w.UserId).OnDelete(DeleteBehavior.Cascade);
            // One weigh-in per person and day. The same index finds your weigh-ins by date.
            weighIns.HasIndex(w => new { w.UserId, w.Date }).IsUnique();
        });

        builder.Entity<BodyGoal>(goals =>
        {
            // One goal per account, so the user id is the primary key
            goals.HasKey(g => g.UserId);
            goals.Property(g => g.Direction).HasConversion<string>().HasMaxLength(20);
            goals.HasOne<AppUser>().WithOne().HasForeignKey<BodyGoal>(g => g.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
