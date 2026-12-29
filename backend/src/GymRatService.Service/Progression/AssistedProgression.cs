using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class AssistedProgression
{
    public static ProgressionTarget Calculate(ProgressionSettings settings, StrengthState state, ProgressionRules rules, DateTimeOffset asOf)
    {
        var target = Calculate(settings, state);
        var daysAway = ProgressionCalculator.DaysAway(state, asOf);

        return daysAway >= rules.BreakDaysWithoutRaise ? AfterBreak(settings, target, daysAway.Value, rules) : target;
    }

    private static ProgressionTarget AfterBreak(ProgressionSettings settings, ProgressionTarget target, int daysAway, ProgressionRules rules)
    {
        if (target.LastWeightKg is not { } lastWeightKg || target.Reason == ProgressionReason.NoHistory)
        {
            return target;
        }

        var lastKg = Math.Max(target.WeightKg ?? lastWeightKg, lastWeightKg);

        var share = daysAway >= rules.BreakDaysMuchLighter ? rules.BreakMuchLighterFraction
            : daysAway >= rules.BreakDaysLighter ? rules.BreakLighterFraction
            : 0m;

        if (lastKg == 0)
        {
            var typicalReps = target.LastReps.Count == 0 ? settings.RepsMin : target.LastReps.Order().ElementAt(target.LastReps.Count / 2);

            return target with { Reps = Math.Max(1, (int)Math.Floor(typicalReps * (1 - share))), Reason = ProgressionReason.Hold, Details = [] };
        }

        var helpKg = share == 0 ? lastKg : WeightGrid.Ceiling(lastKg * (1 + share), lastKg, settings.WeightStepKg);

        return target with { WeightKg = helpKg, Reps = settings.RepsMin, Reason = ProgressionReason.Hold, Details = [] };
    }

    public static ProgressionTarget Calculate(ProgressionSettings settings, StrengthState state)
    {
        var sessions = state.PointsOldestFirst
            .Reverse()
            .Select(point => point.Sets.Select(scored => scored.Set).Where(set => set.WeightKg >= 0 && set.Reps > 0).ToList())
            .Where(sets => sets.Count > 0)
            .Take(2)
            .ToList();

        if (sessions.Count == 0)
        {
            return new ProgressionTarget(null, settings.RepsMin, ProgressionReason.NoHistory, null, [], []);
        }

        var (weightKg, reps) = WorkingSets(sessions[0]);
        var typicalReps = ProgressionExposure.TypicalRepsOf(sessions[0].Where(set => set.WeightKg == weightKg).ToList());
        var lastReps = sessions[0].Select(set => set.Reps).ToList();

        if (reps.All(count => count >= settings.RepsMax) && weightKg > 0)
        {
            return new ProgressionTarget(
                Math.Max(0, weightKg - settings.WeightStepKg), settings.RepsMin, ProgressionReason.IncreaseWeight, weightKg, lastReps, [TargetReasonDetail.TopOfRangeReached]);
        }

        if (typicalReps < settings.RepsMin)
        {
            var repeated = sessions.Count > 1 && WorkingSets(sessions[1]) is var (previousKg, previousReps)
                && previousKg == weightKg
                && ProgressionExposure.TypicalRepsOf(sessions[1].Where(set => set.WeightKg == previousKg).ToList()) < settings.RepsMin;

            return repeated
                ? new ProgressionTarget(weightKg + settings.WeightStepKg, settings.RepsMin, ProgressionReason.Hold, weightKg, lastReps, [TargetReasonDetail.RepsBelowRange, TargetReasonDetail.LoadReduced])
                : new ProgressionTarget(weightKg, settings.RepsMin, ProgressionReason.Hold, weightKg, lastReps, [TargetReasonDetail.RepsBelowRange]);
        }

        return new ProgressionTarget(
            weightKg, Math.Min(Math.Max(typicalReps + 1, settings.RepsMin), settings.RepsMax), ProgressionReason.AddRep, weightKg, lastReps, []);
    }

    private static (decimal WeightKg, List<int> Reps) WorkingSets(List<LoggedSet> sets)
    {
        var weightKg = sets
            .GroupBy(set => set.WeightKg)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key)
            .First()
            .Key;

        return (weightKg, sets.Where(set => set.WeightKg == weightKg).Select(set => set.Reps).ToList());
    }
}
