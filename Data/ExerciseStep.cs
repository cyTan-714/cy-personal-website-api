using Microsoft.EntityFrameworkCore;

namespace CyPersonalWebsite.Api.Data;

// Your own weight step for one exercise, for when the default for its equipment doesn't
// fit, such as a cable stack that goes up 2.5 kg at a time. One row in "exercise_steps"
// per user and exercise.
public class ExerciseStep
{
    public string UserId { get; set; } = "";

    public int ExerciseId { get; set; }

    // [Precision(5, 2)] makes the column numeric(5, 2), like $table->decimal('weight_step', 5, 2)
    [Precision(5, 2)]
    public decimal WeightStep { get; set; }
}
