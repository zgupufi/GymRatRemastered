using GymRatService.Common.Constants;

namespace GymRatService.Repository.Entities;

public class WorkoutExercise
{
    public Guid Id { get; set; }

    public Guid WorkoutId { get; set; }

    public Guid ExerciseId { get; set; }

    public int Position { get; set; }

    public int TargetSets { get; set; }

    public int RepsMin { get; set; } = 8;

    public int RepsMax { get; set; } = 12;

    public int RirMin { get; set; } = EffortZones.DefaultMin;

    public int RirMax { get; set; } = EffortZones.DefaultMax;

    public decimal WeightStepKg { get; set; } = 2.5m;

    public DateTimeOffset? WeightStepChosenAt { get; set; }

    public ExerciseCard? Exercise { get; set; }
}
