namespace CyPersonalWebsite.Api.Data;

// The built-in exercises everyone can pick from. HasData in AppDbContext puts them into
// the database as part of the migration, a bit like a Laravel seeder that runs with
// `php artisan migrate`.
//
// Each Id is fixed for good, because saved sessions point at it. To add an exercise,
// give it the next free number and create a migration; never reuse or renumber one.
// Ids up to 999 are kept for this list. Exercises people add themselves start at 1000.
public static class StarterExercises
{
    // When the list was written. HasData needs fixed values, so not DateTime.UtcNow.
    private static readonly DateTime Added = new(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc);

    public static Exercise[] All { get; } =
    [
        // Chest
        Make(1, "Bench press", Muscle.Chest, Equipment.Barbell),
        Make(2, "Incline bench press", Muscle.Chest, Equipment.Barbell),
        Make(3, "Decline bench press", Muscle.Chest, Equipment.Barbell),
        Make(4, "Dumbbell bench press", Muscle.Chest, Equipment.Dumbbell),
        Make(5, "Incline dumbbell press", Muscle.Chest, Equipment.Dumbbell),
        Make(6, "Dumbbell fly", Muscle.Chest, Equipment.Dumbbell),
        Make(7, "Cable fly", Muscle.Chest, Equipment.Cable),
        Make(8, "Machine chest press", Muscle.Chest, Equipment.Machine),
        Make(9, "Pec deck", Muscle.Chest, Equipment.Machine),
        Make(10, "Push-up", Muscle.Chest, Equipment.Bodyweight),
        Make(11, "Dip", Muscle.Chest, Equipment.Bodyweight),

        // Back
        Make(12, "Deadlift", Muscle.Back, Equipment.Barbell),
        Make(13, "Pull-up", Muscle.Back, Equipment.Bodyweight),
        Make(14, "Chin-up", Muscle.Back, Equipment.Bodyweight),
        Make(15, "Lat pulldown", Muscle.Back, Equipment.Cable),
        Make(16, "Close-grip lat pulldown", Muscle.Back, Equipment.Cable),
        Make(17, "Barbell row", Muscle.Back, Equipment.Barbell),
        Make(18, "Dumbbell row", Muscle.Back, Equipment.Dumbbell),
        Make(19, "Seated cable row", Muscle.Back, Equipment.Cable),
        Make(20, "T-bar row", Muscle.Back, Equipment.Barbell),
        Make(21, "Machine row", Muscle.Back, Equipment.Machine),
        Make(22, "Straight-arm pulldown", Muscle.Back, Equipment.Cable),
        Make(23, "Back extension", Muscle.Back, Equipment.Bodyweight),
        Make(24, "Shrug", Muscle.Back, Equipment.Dumbbell),

        // Legs
        Make(25, "Squat", Muscle.Legs, Equipment.Barbell),
        Make(26, "Front squat", Muscle.Legs, Equipment.Barbell),
        Make(27, "Hack squat", Muscle.Legs, Equipment.Machine),
        Make(28, "Leg press", Muscle.Legs, Equipment.Machine),
        Make(29, "Romanian deadlift", Muscle.Legs, Equipment.Barbell),
        Make(30, "Sumo deadlift", Muscle.Legs, Equipment.Barbell),
        Make(31, "Bulgarian split squat", Muscle.Legs, Equipment.Dumbbell),
        Make(32, "Walking lunge", Muscle.Legs, Equipment.Dumbbell),
        Make(33, "Goblet squat", Muscle.Legs, Equipment.Dumbbell),
        Make(34, "Step-up", Muscle.Legs, Equipment.Dumbbell),
        Make(35, "Leg extension", Muscle.Legs, Equipment.Machine),
        Make(36, "Leg curl", Muscle.Legs, Equipment.Machine),
        Make(37, "Hip thrust", Muscle.Legs, Equipment.Barbell),
        Make(38, "Calf raise", Muscle.Legs, Equipment.Machine),
        Make(39, "Seated calf raise", Muscle.Legs, Equipment.Machine),
        Make(40, "Hip abduction", Muscle.Legs, Equipment.Machine),
        Make(41, "Hip adduction", Muscle.Legs, Equipment.Machine),

        // Shoulders
        Make(42, "Overhead press", Muscle.Shoulders, Equipment.Barbell),
        Make(43, "Seated dumbbell press", Muscle.Shoulders, Equipment.Dumbbell),
        Make(44, "Arnold press", Muscle.Shoulders, Equipment.Dumbbell),
        Make(45, "Machine shoulder press", Muscle.Shoulders, Equipment.Machine),
        Make(46, "Lateral raise", Muscle.Shoulders, Equipment.Dumbbell),
        Make(47, "Cable lateral raise", Muscle.Shoulders, Equipment.Cable),
        Make(48, "Front raise", Muscle.Shoulders, Equipment.Dumbbell),
        Make(49, "Rear delt fly", Muscle.Shoulders, Equipment.Dumbbell),
        Make(50, "Reverse pec deck", Muscle.Shoulders, Equipment.Machine),
        Make(51, "Face pull", Muscle.Shoulders, Equipment.Cable),
        Make(52, "Upright row", Muscle.Shoulders, Equipment.Barbell),

        // Biceps
        Make(53, "Barbell curl", Muscle.Biceps, Equipment.Barbell),
        Make(54, "EZ-bar curl", Muscle.Biceps, Equipment.Barbell),
        Make(55, "Dumbbell curl", Muscle.Biceps, Equipment.Dumbbell),
        Make(56, "Hammer curl", Muscle.Biceps, Equipment.Dumbbell),
        Make(57, "Incline dumbbell curl", Muscle.Biceps, Equipment.Dumbbell),
        Make(58, "Preacher curl", Muscle.Biceps, Equipment.Barbell),
        Make(59, "Cable curl", Muscle.Biceps, Equipment.Cable),
        Make(60, "Concentration curl", Muscle.Biceps, Equipment.Dumbbell),

        // Triceps
        Make(61, "Triceps pushdown", Muscle.Triceps, Equipment.Cable),
        Make(62, "Overhead triceps extension", Muscle.Triceps, Equipment.Cable),
        Make(63, "Skull crusher", Muscle.Triceps, Equipment.Barbell),
        Make(64, "Close-grip bench press", Muscle.Triceps, Equipment.Barbell),
        Make(65, "Triceps kickback", Muscle.Triceps, Equipment.Dumbbell),
        Make(66, "Bench dip", Muscle.Triceps, Equipment.Bodyweight),

        // Forearms
        Make(67, "Wrist curl", Muscle.Forearms, Equipment.Dumbbell),
        Make(68, "Reverse curl", Muscle.Forearms, Equipment.Barbell),

        // Core. Only exercises counted in reps: sets are kg × reps, so timed holds like
        // the plank don't fit yet.
        Make(69, "Hanging leg raise", Muscle.Core, Equipment.Bodyweight),
        Make(70, "Hanging knee raise", Muscle.Core, Equipment.Bodyweight),
        Make(71, "Cable crunch", Muscle.Core, Equipment.Cable),
        Make(72, "Crunch", Muscle.Core, Equipment.Bodyweight),
        Make(73, "Decline sit-up", Muscle.Core, Equipment.Bodyweight),
        Make(74, "Russian twist", Muscle.Core, Equipment.Bodyweight),
        Make(75, "Ab wheel rollout", Muscle.Core, Equipment.Bodyweight),
        Make(76, "Dead bug", Muscle.Core, Equipment.Bodyweight),
        Make(77, "Pallof press", Muscle.Core, Equipment.Cable),
        Make(78, "Cable woodchop", Muscle.Core, Equipment.Cable),
        Make(79, "Side bend", Muscle.Core, Equipment.Dumbbell),
        Make(80, "Machine crunch", Muscle.Core, Equipment.Machine),
    ];

    private static Exercise Make(int id, string name, Muscle muscle, Equipment equipment) => new()
    {
        Id = id,
        Name = name,
        Muscle = muscle,
        Equipment = equipment,
        CreatedAt = Added,
    };
}
