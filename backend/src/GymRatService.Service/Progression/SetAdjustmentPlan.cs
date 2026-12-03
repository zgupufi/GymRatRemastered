namespace GymRatService.Service.Progression;

public sealed record SetAdjustmentPlan(
    decimal LoadChangeKg,
    decimal LighterFromWeightKg,
    int EarlySetCount,
    IReadOnlyList<SetAdjustmentTrigger> Triggers);
