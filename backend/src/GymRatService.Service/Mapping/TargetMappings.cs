using GymRatService.Common.DTOs.Targets;
using GymRatService.Service.Progression;

namespace GymRatService.Service.Mapping;

internal static class TargetMappings
{
    public static SetAdjustmentDto ToDto(this SetAdjustmentPlan plan) => new(
        plan.LoadChangeKg,
        plan.LighterFromWeightKg,
        plan.EarlySetCount,
        plan.TargetRepsToFailure,
        plan.MaximumFittedRepsToFailure,
        plan.MaximumLoadDropFraction,
        plan.MaximumLoadRaiseFraction,
        plan.MaximumSessionChangeFraction,
        plan.Triggers
            .Select(trigger => new SetAdjustmentTriggerDto(
                trigger.RepsInReserve,
                trigger.LighterUpToReps,
                trigger.HeavierFromReps,
                trigger.FlagsEarlyLimit))
            .ToList(),
        plan.RepsMin);
}
