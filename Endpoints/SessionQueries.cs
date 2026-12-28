using CyPersonalWebsite.Api.Data;

namespace CyPersonalWebsite.Api.Endpoints;

// Query scopes for the endpoints that list sessions. Like a Laravel model's scopes (scopeOfKind,
// scopeNewestBefore), each one adds to the query and hands it back, so they chain:
// db.TrainingSessions.Where(s => s.UserId == userId).OfKind(type).Matching(search).NewestBefore(before, beforeId)
// Nothing runs until the query is used (ToListAsync), so the whole chain becomes one SQL query.
public static class SessionQueries
{
    // Only sessions of this type, such as gym or bouldering, and of this sport. Null keeps every one. An
    // "I trained today" goes with what it says it was, so gym finds those too, and trained only finds the
    // ones that don't say.
    internal static IQueryable<TrainingSession> OfKind(this IQueryable<TrainingSession> sessions, SessionType? type, Sport? sport = null) =>
        sessions.Where(s => (type == null || (s.TrainedAs ?? s.Type) == type) && (sport == null || s.Sport == sport));

    // Only sessions the search finds. Null keeps every one.
    internal static IQueryable<TrainingSession> Matching(this IQueryable<TrainingSession> sessions, SessionSearch? search) =>
        search is null ? sessions : search.Filter(sessions);

    // Sessions newest first, from just before the cursor when there is one: the session with this start
    // time (before) and id (beforeId). Like Laravel's cursorPaginate(), it pages by the columns the list
    // is sorted by. Unlike ?page=2, a session saved in the meantime doesn't shift the pages, so none shows
    // up twice, and the id tells apart sessions that started at the same moment, so none is skipped.
    // Your own sessions list, the tracker's feed and a place's sessions all page this way.
    internal static IQueryable<TrainingSession> NewestBefore(this IQueryable<TrainingSession> sessions, DateTime? before, int? beforeId) =>
        sessions
            .Where(s => before == null
                || s.StartedAt < before
                || (s.StartedAt == before && beforeId != null && s.Id < beforeId))
            .OrderByDescending(s => s.StartedAt)
            .ThenByDescending(s => s.Id);
}
