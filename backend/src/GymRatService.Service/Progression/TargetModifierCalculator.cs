using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class TargetModifierCalculator
{
    public static ModifiedTarget Apply(
        ProgressionSettings settings,
        StrengthState state,
        ProgressionTarget target,
        int? readiness,
        FatigueContext fatigue,
        bool hasDeloadOffer) =>
        Apply(settings, state, target, readiness, fatigue, hasDeloadOffer, ProgressionRules.Default);

    public static ModifiedTarget Apply(
        ProgressionSettings settings,
        StrengthState state,
        ProgressionTarget target,
        int? readiness,
        FatigueContext fatigue,
        bool hasDeloadOffer,
        ProgressionRules rules,
        bool hasJointAche = false)
    {
        if (target.Reason is ProgressionReason.NoHistory or ProgressionReason.Deload || state.PointsOldestFirst.Count == 0)
        {
            return new ModifiedTarget(target, settings, []);
        }

        var modifiers = new List<TargetModifier>();

        if (hasJointAche && target.Reason == ProgressionReason.IncreaseWeight
            && Held(settings, target, ProgressionCalculator.Exposure(settings, state.PointsOldestFirst[^1], rules)) is { } kept)
        {
            target = kept.Target;
            modifiers.Add(TargetModifier.JointAcheHeldWeight);
        }

        var modified = target;
        var modifiedSettings = settings;
        var lostStrongTrend = false;

        if (rules.Readiness.IsLow(readiness))
        {
            var last = ProgressionCalculator.Exposure(settings, state.PointsOldestFirst[^1], rules);

            var raised = RaisedEffort(settings, rules.Readiness);

            if (Held(settings, target, last) is { } held)
            {
                var hasStrongTrend = HasStrongTrend(settings, state, target.Reason, rules);
                var step = SingleStep(settings, target, last);
                var stepRepsLeft = RepsLeft(last, step);

                var fitsToday = stepRepsLeft >= RepsLeft(last, held.Target) - rules.RepsLeftTolerance
                    || (!fatigue.IsPresent && stepRepsLeft >= raised.RirMin - rules.RepsLeftTolerance);
                var keepStep = (hasStrongTrend && !fatigue.IsPresent)
                    || (fitsToday
                        && (target.Reason != ProgressionReason.IncreaseWeight || stepRepsLeft >= rules.MinimumRepsLeftToKeepAStep));
                lostStrongTrend = hasStrongTrend && fatigue.IsPresent && !keepStep;

                if (keepStep)
                {
                    modified = step;
                    modifiers.Add(TargetModifier.ReadinessKeptStep);
                }
                else
                {
                    modified = held.Target;
                    modifiers.Add(held.Modifier);
                }
            }

            modifiedSettings = raised;

            if (modifiedSettings != settings)
            {
                modifiers.Add(TargetModifier.ReadinessRaisedEffort);
            }
        }

        var isStallContext = hasDeloadOffer
            || target.Reason == ProgressionReason.Stalled
            || ReliefReasons.Contains(target.Reason);

        if (isStallContext || lostStrongTrend)
        {
            if (fatigue.HasRisingLoad)
            {
                modifiers.Add(TargetModifier.RisingLoad);
            }

            if (fatigue.HasRepeatedFailures)
            {
                modifiers.Add(TargetModifier.RepeatedFailures);
            }
        }

        return new ModifiedTarget(modified, modifiedSettings, modifiers);
    }

    private static (ProgressionTarget Target, TargetModifier Modifier)? Held(
        ProgressionSettings settings,
        ProgressionTarget target,
        ProgressionExposure last)
    {
        var heldReps = last.WeightKg == 0 ? last.TypicalReps : Math.Clamp(last.TypicalReps, settings.RepsMin, settings.RepsMax);

        if (target.Reason == ProgressionReason.IncreaseWeight)
        {
            return (
                target with { WeightKg = last.WeightKg, Reps = heldReps, Reason = ProgressionReason.Hold, Details = [] },
                TargetModifier.ReadinessHeldWeight);
        }

        if (target.Reason is not (ProgressionReason.AddRep or ProgressionReason.Stalled)
            || target.WeightKg != last.WeightKg
            || target.Reps <= heldReps)
        {
            return null;
        }

        var reason = target.Reason == ProgressionReason.AddRep ? ProgressionReason.Hold : target.Reason;

        return (target with { Reps = heldReps, Reason = reason }, TargetModifier.ReadinessHeldReps);
    }

    private static decimal RepsLeft(ProgressionExposure last, ProgressionTarget target)
    {
        var left = last.TypicalRepsInReserve ?? 0;

        if (target.WeightKg is not { } weightKg || weightKg == 0)
        {
            return last.TypicalReps + left - target.Reps;
        }

        var strengthKg = OneRepMaxFormula.Estimate(last.WeightKg, last.TypicalReps + left);

        return OneRepMaxFormula.RepsDivisor * (strengthKg / weightKg - 1) - target.Reps;
    }

    private static ProgressionTarget SingleStep(ProgressionSettings settings, ProgressionTarget target, ProgressionExposure last) =>
        target.Reason == ProgressionReason.IncreaseWeight && target.WeightKg is { } targetKg
            ? target with { WeightKg = Math.Min(targetKg, ProgressionCalculator.IncreaseWeight(last.WeightKg, settings.WeightStepKg)) }
            : target;

    private static bool HasStrongTrend(
        ProgressionSettings settings,
        StrengthState state,
        ProgressionReason reason,
        ProgressionRules rules) => reason switch
        {
            ProgressionReason.IncreaseWeight => ProgressionCalculator.HadEarnedAnIncreaseBeforeTheLatestSession(settings, state, rules),
            ProgressionReason.AddRep => ProgressionCalculator.IsClimbingIntoTheLatestSession(settings, state, rules),
            _ => false,
        };

    private static ProgressionSettings RaisedEffort(ProgressionSettings settings, ReadinessSettings readiness) =>
        settings with
        {
            RirMin = Math.Min(settings.RirMin + readiness.RepsInReserveRaise, readiness.MaximumRepsInReserve),
            RirMax = Math.Min(settings.RirMax + readiness.RepsInReserveRaise, readiness.MaximumRepsInReserve),
        };
}
