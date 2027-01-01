using System.Security.Claims;
using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// Your own room, for changing it. Changed says whether you ever saved one; Standard is how it looks until you do.
public record MyRoomResponse(IslandPiece Place, RoomLayout Room, bool Changed, RoomLayout Standard);

// PUT /api/community/rooms/{place}. Wall can be null here only so a missing one gets a clear message.
public record RoomRequest(RoomWall? Wall, RoomThing? Left, RoomThing? Front, RoomThing? Right);

// A room on an island you visit, and the place you go in by
public record VisitedRoom(IslandPiece Place, RoomLayout Room);

// The insides of the places on a member's Community island (Part 168). Here you change your own; your
// neighbours see them when they visit (GET /api/community/islands/{handle}, CommunityIslandEndpoints.cs).
// A room only holds its colour and its things: the sessions shown in it are the ones already shared.
public static class IslandRoomEndpoints
{
    public static IEndpointRouteBuilder MapIslandRoomEndpoints(this IEndpointRouteBuilder app)
    {
        // The default policy: signed in and approved. 404 for a place without an inside.
        var rooms = app.MapGroup("/api/community/rooms").RequireAuthorization();

        rooms.MapGet("/{place}", async (string place, ClaimsPrincipal user, AppDbContext db) =>
            IslandRoomRules.Find(place) is IslandPiece found
                ? Results.Ok(await LoadMineAsync(db, user.GetUserId(), found))
                : Results.NotFound());

        // Saves the whole room at once: a spot you leave out becomes empty
        rooms.MapPut("/{place}", async (string place, RoomRequest request, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (IslandRoomRules.Find(place) is not IslandPiece found)
            {
                return Results.NotFound();
            }
            var errors = new Dictionary<string, string[]>();
            if (request.Wall is null)
            {
                errors["wall"] = ["Pick a wall colour."];
            }
            void Check(string spot, RoomThing? thing, bool front = false)
            {
                if (!IslandRoomRules.Fits(found, thing, front))
                {
                    errors[spot] = ["That doesn't fit there. Pick something else."];
                }
            }
            Check("left", request.Left);
            Check("front", request.Front, front: true);
            Check("right", request.Right);
            if (errors.Count > 0 || request.Wall is not RoomWall wall)
            {
                return Results.ValidationProblem(errors);
            }

            var userId = user.GetUserId();
            var room = await db.IslandRooms.FirstOrDefaultAsync(r => r.UserId == userId && r.Place == found);
            if (room is null)
            {
                room = new IslandRoom { UserId = userId, Place = found };
                db.IslandRooms.Add(room);
            }
            Fill(room, wall, request);
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Two first saves at once: the other one added the row, so change that one instead
                db.ChangeTracker.Clear();
                room = await db.IslandRooms.FirstAsync(r => r.UserId == userId && r.Place == found);
                Fill(room, wall, request);
                await db.SaveChangesAsync();
            }
            return Results.Ok(await LoadMineAsync(db, userId, found));
        });

        // Back to the standard room. Fine when you never changed it.
        rooms.MapDelete("/{place}", async (string place, ClaimsPrincipal user, AppDbContext db) =>
        {
            if (IslandRoomRules.Find(place) is not IslandPiece found)
            {
                return Results.NotFound();
            }
            var userId = user.GetUserId();
            await db.IslandRooms.Where(r => r.UserId == userId && r.Place == found).ExecuteDeleteAsync();
            return Results.Ok(await LoadMineAsync(db, userId, found));
        });

        return app;
    }

    // The rooms you can go into on this island: only the places that stand on it, each once, so a room
    // saved for a place its member has taken down doesn't show
    internal static async Task<List<VisitedRoom>> OnIslandAsync(AppDbContext db, string memberId, IslandLayout island)
    {
        IslandPiece?[] plots = [island.BackLeft, island.BackRight, island.FrontLeft, island.FrontRight];
        var places = plots.OfType<IslandPiece>().Distinct().Where(IslandRoomRules.HasInside).ToList();
        if (places.Count == 0)
        {
            return [];
        }
        var saved = await db.IslandRooms.AsNoTracking()
            .Where(r => r.UserId == memberId && places.Contains(r.Place))
            .ToDictionaryAsync(r => r.Place);
        return places
            .Select(place => new VisitedRoom(
                place, saved.TryGetValue(place, out var room) ? RoomLayout.From(room) : IslandRoomRules.Standard(place)))
            .ToList();
    }

    private static void Fill(IslandRoom room, RoomWall wall, RoomRequest request)
    {
        room.Wall = wall;
        room.SpotLeft = request.Left;
        room.SpotFront = request.Front;
        room.SpotRight = request.Right;
        room.UpdatedAt = DateTime.UtcNow;
    }

    private static async Task<MyRoomResponse> LoadMineAsync(AppDbContext db, string userId, IslandPiece place)
    {
        var room = await db.IslandRooms.AsNoTracking().FirstOrDefaultAsync(r => r.UserId == userId && r.Place == place);
        var standard = IslandRoomRules.Standard(place);
        return new MyRoomResponse(place, room is null ? standard : RoomLayout.From(room), Changed: room is not null, standard);
    }
}
