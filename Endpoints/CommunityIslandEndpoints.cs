using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// The Community neighbourhood (Part 160): every member who shares something has a small island that other
// members can visit. Approved members only, and everything here is worked out from the sessions members
// may see (SessionAccess.cs), your own island included, so an "Only me" session never shows and nothing
// hints at one: not in a count, not in a date, not in what stands on an island.

// GET /api/community/islands: your island, then your neighbours', a page at a time. Count is how many
// neighbours there are (the ones the search finds, when there's a search), for the dots and arrows.
public record NeighbourhoodResponse(NeighbourIsland You, List<NeighbourIsland> Neighbours, int Count, int Page, int Size);

// One island in the bay: whose it is, what stands on it, how many sessions they share, and the newest
// one's kind and start (both null when they share nothing, which only your own island can)
public record NeighbourIsland(IslandOwner Member, IslandLayout Island, int SharedSessions, NewestShared? Newest);

public record NewestShared(SessionType Type, Sport? Sport, DateTime StartedAt);

// Whose island it is: a display name (null shows "A member"), the handle its address uses, whether it's
// the site's owner, and the picture's key. Never an email. Handle is only null on your own island, when
// you haven't chosen one yet: until then your neighbours don't see it.
public record IslandOwner(string? Name, string? Handle, bool IsOwner, string? Avatar);

// GET /api/community/islands/{handle}: visiting one island. Places has one entry for each kind of
// training they share, the most recent first, each with its newest session in full. Rooms has the places
// on the island you can go into (Part 168, IslandRoomEndpoints.cs).
public record IslandVisitResponse(
    IslandOwner Member, bool IsYours, IslandLayout Island, int SharedSessions, List<IslandVisitPlace> Places,
    List<VisitedRoom> Rooms);

// Piece is where these sessions belong when it stands on the island. It's null for a kind without a large
// piece, such as a ride (the bicycle) or an activity of their own.
public record IslandVisitPlace(SessionType Type, Sport? Sport, IslandPiece? Piece, int Sessions, PublicSession Newest);

// Your island for building it. Built says whether you ever saved one; Suggested is the one filled from
// what you share, which others see until you do.
public record MyIslandResponse(IslandLayout Island, bool Built, IslandLayout Suggested);

// PUT /api/community/island. House can be null here only so a missing one gets a clear message.
public record IslandRequest(
    IslandHouse? House,
    IslandPiece? BackLeft,
    IslandPiece? BackRight,
    IslandPiece? FrontLeft,
    IslandPiece? FrontRight,
    IslandDecoration? SpotLeft,
    IslandDecoration? SpotRight,
    IslandDecoration? SpotFront);

public static class CommunityIslandEndpoints
{
    // Neighbours per page, unless ?size= asks for another number, up to MaxPageSize
    private const int PageSize = 10;
    private const int MaxPageSize = 20;

    // The longest search, the same as for your sessions
    private const int MaxSearch = SessionSearch.MaxLength;

    public static IEndpointRouteBuilder MapCommunityIslandEndpoints(this IEndpointRouteBuilder app)
    {
        // The default policy: signed in and approved, like the feed
        var community = app.MapGroup("/api/community").RequireAuthorization();

        // The neighbourhood. Neighbours are approved members with a handle who share at least one session,
        // whoever trained most recently first. ?search= looks in names and handles, never in emails.
        community.MapGet("/islands", async (
            ClaimsPrincipal user, AppDbContext db, UserManager<AppUser> users, IConfiguration config,
            string? search, int? page, int? size) =>
        {
            var wanted = search?.Trim().Replace("\0", "") ?? "";
            if (wanted.Length > MaxSearch)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["search"] = [$"Search with {MaxSearch} characters or fewer."],
                });
            }

            var userId = user.GetUserId();
            var take = Math.Clamp(size ?? PageSize, 1, MaxPageSize);
            // The upper limit only keeps the sum below from overflowing
            var pageNumber = Math.Clamp(page ?? 1, 1, 100_000);

            // Each member's newest shared session, joined to the member: a subquery with max() and group by,
            // like joinSub in Laravel. Someone who shares nothing has no row here, so they drop out.
            var newest = db.TrainingSessions
                .VisibleTo(Viewer.Member)
                .GroupBy(s => s.UserId)
                .Select(g => new { UserId = g.Key, NewestAt = g.Max(s => s.StartedAt) });
            var neighbours =
                from member in db.Users
                join shared in newest on member.Id equals shared.UserId
                where member.Id != userId && member.Handle != null && member.ApprovedAt != null
                select new { member.Id, member.DisplayName, member.Handle, member.Avatar, shared.NewestAt };
            if (wanted.Length > 0)
            {
                // Handles are written with an @ in front on the site, so "@aina" finds aina too
                var pattern = SessionSearch.Pattern(wanted);
                var handle = SessionSearch.Pattern(wanted.TrimStart('@'));
                neighbours = neighbours.Where(n =>
                    (n.DisplayName != null && EF.Functions.ILike(n.DisplayName, pattern, "\\"))
                    || EF.Functions.ILike(n.Handle!, handle, "\\"));
            }

            var count = await neighbours.CountAsync();
            var found = await neighbours
                .OrderByDescending(n => n.NewestAt)
                .ThenBy(n => n.Handle)
                .Skip((pageNumber - 1) * take)
                .Take(take)
                .ToListAsync();
            var me = await db.Users
                .Where(u => u.Id == userId)
                .Select(u => new { u.DisplayName, u.Handle, u.Avatar })
                .FirstAsync();

            // Everyone on the page in two queries, not two a member (no N+1)
            var ids = found.Select(n => n.Id).Append(userId).ToList();
            var kinds = await SharedKindsAsync(db, ids);
            var built = await db.CommunityIslands.Where(i => ids.Contains(i.UserId)).ToDictionaryAsync(i => i.UserId);
            var ownerId = await SiteOwner.FindIdAsync(users, config);

            NeighbourIsland ToNeighbour(string id, string? name, string? handle, string? avatar)
            {
                var shared = kinds.GetValueOrDefault(id) ?? [];
                var latest = shared.MaxBy(kind => kind.NewestAt);
                return new NeighbourIsland(
                    new IslandOwner(name, handle, id == ownerId, avatar),
                    LayoutOf(id, built.GetValueOrDefault(id), shared),
                    shared.Sum(kind => kind.Sessions),
                    latest is null ? null : new NewestShared(latest.Type, latest.Sport, latest.NewestAt));
            }

            return Results.Ok(new NeighbourhoodResponse(
                ToNeighbour(userId, me.DisplayName, me.Handle, me.Avatar),
                found.Select(n => ToNeighbour(n.Id, n.DisplayName, n.Handle, n.Avatar)).ToList(),
                count,
                pageNumber,
                take));
        });

        // Visiting one island. Your own works too, and shows what the others see. 404 for a handle nobody
        // approved has, the same as /api/u/{handle}, which has the older sessions.
        community.MapGet("/islands/{handle}", async (
            string handle, ClaimsPrincipal user, AppDbContext db, UserManager<AppUser> users, IConfiguration config) =>
        {
            var member = await MemberPageEndpoints.FindAsync(db, handle);
            if (member is null)
            {
                return Results.NotFound();
            }

            var userId = user.GetUserId();
            var shared = (await SharedKindsAsync(db, [member.Id])).GetValueOrDefault(member.Id) ?? [];
            var built = await db.CommunityIslands.FirstOrDefaultAsync(i => i.UserId == member.Id);
            var island = LayoutOf(member.Id, built, shared);
            var newest = await NewestByKindAsync(db, member.Id, userId);

            return Results.Ok(new IslandVisitResponse(
                new IslandOwner(member.DisplayName, member.Handle, member.Id == await SiteOwner.FindIdAsync(users, config), member.Avatar),
                IsYours: member.Id == userId,
                island,
                shared.Sum(kind => kind.Sessions),
                shared
                    .Where(kind => newest.ContainsKey((kind.Type, kind.Sport)))
                    .OrderByDescending(kind => kind.NewestAt)
                    .Select(kind => new IslandVisitPlace(
                        kind.Type,
                        kind.Sport,
                        CommunityIslandRules.PieceFor(kind.Type, kind.Sport),
                        kind.Sessions,
                        newest[(kind.Type, kind.Sport)]))
                    .ToList(),
                await IslandRoomEndpoints.OnIslandAsync(db, member.Id, island)));
        });

        // Your island, for building it
        community.MapGet("/island", async (ClaimsPrincipal user, AppDbContext db) =>
            Results.Ok(await LoadMineAsync(db, user.GetUserId())));

        // Saves your whole island at once: a plot you leave out becomes empty
        community.MapPut("/island", async (IslandRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (request.House is not IslandHouse house)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["house"] = ["Pick a house."] });
            }

            var userId = user.GetUserId();
            var island = await db.CommunityIslands.FirstOrDefaultAsync(i => i.UserId == userId);
            if (island is null)
            {
                island = new CommunityIsland { UserId = userId };
                db.CommunityIslands.Add(island);
            }
            Fill(island, house, request);
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Two first saves at once: the other one added the row, so change that one instead
                db.ChangeTracker.Clear();
                island = await db.CommunityIslands.FirstAsync(i => i.UserId == userId);
                Fill(island, house, request);
                await db.SaveChangesAsync();
            }
            return Results.Ok(await LoadMineAsync(db, userId));
        });

        // Back to the island that fills itself from what you share. Fine when you never built one.
        community.MapDelete("/island", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var userId = user.GetUserId();
            await db.CommunityIslands.Where(i => i.UserId == userId).ExecuteDeleteAsync();
            return Results.Ok(await LoadMineAsync(db, userId));
        });

        return app;
    }

    private static void Fill(CommunityIsland island, IslandHouse house, IslandRequest request)
    {
        island.House = house;
        island.BackLeft = request.BackLeft;
        island.BackRight = request.BackRight;
        island.FrontLeft = request.FrontLeft;
        island.FrontRight = request.FrontRight;
        island.SpotLeft = request.SpotLeft;
        island.SpotRight = request.SpotRight;
        island.SpotFront = request.SpotFront;
        island.UpdatedAt = DateTime.UtcNow;
    }

    private static async Task<MyIslandResponse> LoadMineAsync(AppDbContext db, string userId)
    {
        var shared = (await SharedKindsAsync(db, [userId])).GetValueOrDefault(userId) ?? [];
        var built = await db.CommunityIslands.FirstOrDefaultAsync(i => i.UserId == userId);
        return new MyIslandResponse(
            LayoutOf(userId, built, shared),
            Built: built is not null,
            CommunityIslandRules.Filled(userId, shared));
    }

    // The island they built, or the one filled from what they share
    private static IslandLayout LayoutOf(string userId, CommunityIsland? built, IReadOnlyCollection<SharedKind> shared) =>
        built is null ? CommunityIslandRules.Filled(userId, shared) : IslandLayout.From(built);

    // What these members share, by member: how many sessions of each kind, and when the newest was. Only
    // sessions members may see. Counted by the database, so it stays quick with years of sessions.
    private static async Task<Dictionary<string, List<SharedKind>>> SharedKindsAsync(AppDbContext db, List<string> userIds)
    {
        var rows = await db.TrainingSessions
            .Where(s => userIds.Contains(s.UserId))
            .VisibleTo(Viewer.Member)
            .GroupBy(s => new { s.UserId, Type = s.TrainedAs ?? s.Type, s.Sport })
            .Select(g => new { g.Key.UserId, g.Key.Type, g.Key.Sport, Sessions = g.Count(), NewestAt = g.Max(s => s.StartedAt) })
            .ToListAsync();
        return rows
            .GroupBy(row => row.UserId)
            .ToDictionary(g => g.Key, g => g.Select(row => new SharedKind(row.Type, row.Sport, row.Sessions, row.NewestAt)).ToList());
    }

    // One member's newest shared session of each kind, in full, as their page shows it: with its records,
    // its kudos, how many notes it has, and a route outline cut by their privacy zones
    private static async Task<Dictionary<(SessionType, Sport?), PublicSession>> NewestByKindAsync(
        AppDbContext db, string memberId, string viewerId)
    {
        const Viewer viewer = Viewer.Member;
        var rows = await db.TrainingSessions
            .Where(s => s.UserId == memberId)
            .VisibleTo(viewer)
            .Select(s => new { s.Id, s.StartedAt, Type = s.TrainedAs ?? s.Type, s.Sport })
            .ToListAsync();
        var ids = rows
            .GroupBy(row => (row.Type, row.Sport))
            .Select(g => g.OrderByDescending(row => row.StartedAt).ThenByDescending(row => row.Id).First().Id)
            .ToList();

        // VisibleTo again, in case one was changed to "Only me" since the line above
        var sessions = await SessionEndpoints.LoadFull(db).Where(s => ids.Contains(s.Id)).VisibleTo(viewer).ToListAsync();
        var records = await PublicTrackerEndpoints.RecordsForAsync(db, memberId, viewer);
        var kudos = await KudosEndpoints.SummariesAsync(db, ids, viewerId);
        var outlines = await RouteOutlines.LoadAsync(db, sessions, viewer);
        var notes = await NoteEndpoints.CountsAsync(db, sessions, viewer);
        return sessions.ToDictionary(
            s => (s.TrainedAs ?? s.Type, s.Sport),
            s => PublicTrackerEndpoints.ToPublicSession(
                s, viewer, records[s.Id], kudos.GetValueOrDefault(s.Id, KudosSummary.None), outlines.GetValueOrDefault(s.Id),
                notes.TryGetValue(s.Id, out var count) ? count : null));
    }
}
