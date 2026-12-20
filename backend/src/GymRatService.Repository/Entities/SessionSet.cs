using GymRatService.Common.Enums;

namespace GymRatService.Repository.Entities;

public class SessionSet
{
    public Guid Id { get; set; }

    public Guid SessionId { get; set; }

    public Guid ExerciseId { get; set; }

    public int SetNumber { get; set; }

    public int Reps { get; set; }

    public decimal WeightKg { get; set; }

    public int? RepsInReserve { get; set; }

    public decimal? TargetWeightKg { get; set; }

    public int? TargetReps { get; set; }

    public ProgressionReason? TargetReason { get; set; }

    public int? PlannedSets { get; set; }

    public int? PlannedRepsMin { get; set; }

    public int? PlannedRirMin { get; set; }

    public bool HitLimitEarly { get; set; }

    public WorkoutSession? Session { get; set; }

    public ExerciseCard Exercise { get; set; } = null!;
}
