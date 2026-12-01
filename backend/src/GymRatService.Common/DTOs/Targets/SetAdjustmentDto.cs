namespace GymRatService.Common.DTOs.Targets;

public sealed record SetAdjustmentDto(
    decimal LoadChangeKg,
    decimal LighterFromWeightKg,
    int EarlySetCount,
    IReadOnlyList<SetAdjustmentTriggerDto> Triggers);
