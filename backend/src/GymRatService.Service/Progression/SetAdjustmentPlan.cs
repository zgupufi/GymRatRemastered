namespace GymRatService.Service.Progression;

public sealed record SetAdjustmentPlan(
    decimal LoadChangeKg,
    decimal LighterFromWeightKg,
    int EarlySetCount,
    int TargetRepsToFailure,
    int MaximumFittedRepsToFailure,
    decimal MaximumLoadDropFraction,
    decimal MaximumLoadRaiseFraction,
    decimal MaximumSessionChangeFraction,
    IReadOnlyList<SetAdjustmentTrigger> Triggers,
    int RepsMin);
