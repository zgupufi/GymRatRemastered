using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class StallResponseCalculator
{
    public static ReliefPlan Apply(
        ProgressionSettings settings,
        int plannedSets,
        StrengthState state,
        ProgressionTarget target,
        DateTimeOffset now) =>
        Apply(settings, plannedSets, state, target, now, ProgressionRules.Default);

    public static ReliefPlan Apply(
        ProgressionSettings settings,
        int plannedSets,
        StrengthState state,
        ProgressionTarget target,
        DateTimeOffset now,
        ProgressionRules rules)
    {
        var unchanged = new ReliefPlan(target, plannedSets, null);
        var points = state.PointsOldestFirst;

        if (points.Count == 0)
        {
            return unchanged;
        }

        if (ServedVolumeTrigger(points, rules.StallResponse) is { } servedTrigger
            && VolumeRelief(settings, plannedSets, target, servedTrigger, now, rules) is { } runningRelief)
        {
            return runningRelief;
        }

        if (points.TakeLast(rules.StallResponse.SessionsBetweenReliefs).Any(point => point.IsRelief))
        {
            return unchanged;
        }

        if (HasRepeatedStruggle(settings, points, rules))
        {
            return LoadAndVolumeRelief(settings, plannedSets, target, points[^1], rules) ?? unchanged;
        }

        if (target.Reason == ProgressionReason.Stalled
            && !target.Details.Contains(TargetReasonDetail.LoadReduced)
            && HasLastingStall(settings, state, rules))
        {
            return VolumeRelief(settings, plannedSets, target, points[^1], now, rules) ?? unchanged;
        }

        return unchanged;
    }

    public static int ReducedSets(int plannedSets, StallResponseSettings settings)
    {
        var removed = (int)Math.Round(plannedSets * settings.VolumeReductionFraction, MidpointRounding.AwayFromZero);

        return Math.Max(plannedSets - removed, Math.Min(plannedSets, 1));
    }

    private static SessionStrengthPoint? ServedVolumeTrigger(
        IReadOnlyList<SessionStrengthPoint> points,
        StallResponseSettings settings)
    {
        var served = points
            .Select((point, index) => (Point: point, Index: index))
            .Where(entry => entry.Point.ServedReason == ProgressionReason.ReducedVolume)
            .ToList();

        if (served.Count == 0)
        {
            return null;
        }

        var weekStart = served[^1].Point.StartedAt - settings.VolumeReliefDuration;
        var first = served.First(entry => entry.Point.StartedAt > weekStart);

        return points[Math.Max(first.Index - 1, 0)];
    }

    private static bool HasLastingStall(ProgressionSettings settings, StrengthState state, ProgressionRules rules)
    {
        var exposures = ProgressionCalculator.TrendExposures(settings, state, rules);
        var readings = rules.StallResponse.ConsecutiveStalledReadings;

        return exposures.Count >= readings
            && Enumerable.Range(0, readings).All(sessionsBack => StallDetector
                .Detect(exposures.Take(exposures.Count - sessionsBack).ToList(), rules.StallDetection)
                .Trend == StallTrend.Stalled)
            && !StallDetector.IsBetterThanAnyRecent(exposures, rules.StallResponse.ClimbLookbackExposures, rules.StallDetection);
    }

    private static bool HasRepeatedStruggle(
        ProgressionSettings settings,
        IReadOnlyList<SessionStrengthPoint> points,
        ProgressionRules rules)
    {
        var sessions = rules.StallResponse.ConsecutiveStruggleSessions;

        if (points.Count < sessions)
        {
            return false;
        }

        var exposures = points.TakeLast(sessions).Select(point => ProgressionCalculator.Exposure(settings, point, rules)).ToList();

        return exposures.All(exposure => exposure.WeightKg == exposures[^1].WeightKg
            && StruggleSetCount(settings, exposure, rules) >= rules.MinimumRepeatedLimitSets);
    }

    private static int StruggleSetCount(ProgressionSettings settings, ProgressionExposure exposure, ProgressionRules rules)
    {
        if (settings.RirMin > rules.FailureRepsInReserve)
        {
            return ProgressionCalculator.LimitSetCount(settings, exposure, rules);
        }

        return exposure.WeightKg > 0 ? exposure.Sets.Count(set => set.Reps < settings.RepsMin) : 0;
    }

    private static ReliefPlan? VolumeRelief(
        ProgressionSettings settings,
        int plannedSets,
        ProgressionTarget target,
        SessionStrengthPoint trigger,
        DateTimeOffset now,
        ProgressionRules rules)
    {
        var endsAt = trigger.StartedAt + rules.StallResponse.VolumeReliefDuration;
        var sets = ReducedSets(plannedSets, rules.StallResponse);

        if (now >= endsAt || sets >= plannedSets)
        {
            return null;
        }

        var exposure = ProgressionCalculator.Exposure(settings, trigger, rules);

        return new ReliefPlan(
            target with
            {
                WeightKg = exposure.WeightKg,
                Reps = HeldReps(settings, exposure),
                Reason = ProgressionReason.ReducedVolume,
                Details = target.Details.Where(detail => detail != TargetReasonDetail.LoadReduced).ToList(),
            },
            sets,
            endsAt);
    }

    private static ReliefPlan? LoadAndVolumeRelief(
        ProgressionSettings settings,
        int plannedSets,
        ProgressionTarget target,
        SessionStrengthPoint latest,
        ProgressionRules rules)
    {
        var exposure = ProgressionCalculator.Exposure(settings, latest, rules);
        var isAlreadyLighter = target.Details.Contains(TargetReasonDetail.LoadReduced);
        var lighterKg = isAlreadyLighter ? target.WeightKg : SteppedDownWeight(settings, exposure.WeightKg, rules);
        var sets = ReducedSets(plannedSets, rules.StallResponse);

        if (lighterKg is null && sets >= plannedSets)
        {
            return null;
        }

        IReadOnlyList<TargetReasonDetail> details = lighterKg is not null && !isAlreadyLighter
            ? [.. target.Details, TargetReasonDetail.LoadReduced]
            : target.Details;

        return new ReliefPlan(
            target with
            {
                WeightKg = lighterKg ?? exposure.WeightKg,
                Reps = lighterKg is null ? HeldReps(settings, exposure) : settings.RepsMin,
                Reason = ProgressionReason.ReducedLoadAndVolume,
                Details = details,
            },
            sets,
            null);
    }

    private static decimal? SteppedDownWeight(ProgressionSettings settings, decimal weightKg, ProgressionRules rules)
    {
        var stepKg = settings.WeightStepKg;

        if (stepKg > weightKg * rules.MaximumSingleStepDropFraction)
        {
            return null;
        }

        var loweredKg = Math.Ceiling((weightKg - stepKg * rules.StallResponse.LoadStepsDown) / stepKg) * stepKg;

        return loweredKg > 0 && loweredKg < weightKg ? loweredKg : null;
    }

    private static int HeldReps(ProgressionSettings settings, ProgressionExposure exposure) =>
        exposure.WeightKg == 0 ? exposure.TypicalReps : Math.Clamp(exposure.TypicalReps, settings.RepsMin, settings.RepsMax);
}
