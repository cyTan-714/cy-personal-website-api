using CyPersonalWebsite.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Endpoints;

// A set's weight and reps, as the site shows them: "60 kg × 5"
public record SetValues(decimal WeightKg, int Reps);

// Your best set of an exercise, and when the session it was in started
public record BestSet(decimal WeightKg, int Reps, DateTime DoneAt);

// What you've done before with some exercises: your sets from last time, and your best
// set, which is the heaviest weight, then the most reps at that weight. Only ticked-off
// sets count.
public class GymHistory
{
    // What GymHistory knows about one exercise. LastDoneAt is when last time's session started.
    public record ExercisePast(List<SetValues> LastTime, DateTime? LastDoneAt, BestSet? Best);

    // One done set from the past, with the session it belongs to
    public record PastSet(int ExerciseId, int SessionExerciseId, DateTime StartedAt, int Position, decimal WeightKg, int Reps);

    private static readonly ExercisePast Nothing = new([], null, null);

    private readonly Dictionary<int, ExercisePast> _byExercise;

    private GymHistory(Dictionary<int, ExercisePast> byExercise) => _byExercise = byExercise;

    // The history of one exercise. Empty if you've never done it.
    public ExercisePast For(int exerciseId) => _byExercise.GetValueOrDefault(exerciseId, Nothing);

    // A record means beating your earlier best: heavier, or as heavy for more reps.
    // The first time you do an exercise doesn't count, as there's nothing to beat yet.
    public static bool IsRecord(decimal weightKg, int reps, BestSet? earlierBest) =>
        earlierBest is not null
        && (weightKg > earlierBest.WeightKg || (weightKg == earlierBest.WeightKg && reps > earlierBest.Reps));

    // Loads the history of these exercises. With `before`, only sessions that started
    // earlier count: that's how a saved session finds out whether it set a record.
    public static async Task<GymHistory> LoadAsync(
        AppDbContext db, string userId, List<int> exerciseIds, DateTime? before = null)
    {
        // A personal log holds a few thousand sets at most, so the database sends every done
        // set of these exercises, and C# picks out last time and the best set of each one
        var sets = await db.SessionSets
            .Where(s => s.Done
                && s.SessionExercise.Session.UserId == userId
                && exerciseIds.Contains(s.SessionExercise.ExerciseId)
                && (before == null || s.SessionExercise.Session.StartedAt < before))
            .Select(s => new PastSet(
                s.SessionExercise.ExerciseId,
                s.SessionExerciseId,
                s.SessionExercise.Session.StartedAt,
                s.Position,
                s.WeightKg,
                s.Reps))
            .ToListAsync();

        var byExercise = sets
            // Oldest first, so when two sets tie for best, the earlier one (the day the
            // record was set) wins
            .OrderBy(s => s.StartedAt)
            .GroupBy(s => s.ExerciseId)
            .ToDictionary(group => group.Key, group =>
            {
                var latest = group.MaxBy(s => (s.StartedAt, s.SessionExerciseId))!;
                var lastTime = group
                    .Where(s => s.SessionExerciseId == latest.SessionExerciseId)
                    .OrderBy(s => s.Position)
                    .Select(s => new SetValues(s.WeightKg, s.Reps))
                    .ToList();
                var best = group.MaxBy(s => (s.WeightKg, s.Reps))!;
                return new ExercisePast(lastTime, latest.StartedAt, new BestSet(best.WeightKg, best.Reps, best.StartedAt));
            });

        return new GymHistory(byExercise);
    }
}
