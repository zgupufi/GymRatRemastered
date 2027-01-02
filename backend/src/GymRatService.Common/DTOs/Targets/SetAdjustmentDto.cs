namespace GymRatService.Common.DTOs.Targets;

public sealed record SetAdjustmentDto(
    decimal LoadChangeKg,
    decimal LighterFromWeightKg,
    int EarlySetCount,
    int TargetRepsToFailure,
    int MaximumFittedRepsToFailure,
    decimal MaximumLoadDropFraction,
    decimal MaximumLoadRaiseFraction,
    decimal MaximumSessionChangeFraction,
    IReadOnlyList<SetAdjustmentTriggerDto> Triggers,
    int? RepsMin = null);
