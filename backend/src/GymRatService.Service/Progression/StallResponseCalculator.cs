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
        var plan = ApplyRelief(settings, plannedSets, state, target, now, rules);

        return plan.Target == target && target.Reason is ProgressionReason.AddRep or ProgressionReason.Hold && IsFlatWithoutEffort(settings, state, rules) && !target.Details.Contains(TargetReasonDetail.FlatWithoutEffort)
            ? plan with { Target = target with { Details = [.. target.Details, TargetReasonDetail.FlatWithoutEffort] } }
            : plan;
    }

    private static bool IsFlatWithoutEffort(ProgressionSettings settings, StrengthState state, ProgressionRules rules)
    {
        if (state.PointsOldestFirst.Count == 0 || ProgressionCalculator.Exposure(settings, state.PointsOldestFirst[^1], rules).Sets.Any(set => set.RepsInReserve is not null))
        {
            return false;
        }

        var assessment = StallDetector.Detect(ProgressionCalculator.TrendExposures(settings, state, rules), ProgressionCalculator.TrendDetection(state, rules));

        return assessment.Evidence.Contains(StallEvidence.NoMeaningfulImprovement)
            && assessment.Evidence.Contains(StallEvidence.NotEnoughEffortData)
            && assessment.ComparableExposuresOldestFirst.Count >= rules.StallResponse.SessionsForFlatWithoutEffort;
    }

    private static ReliefPlan ApplyRelief(
        ProgressionSettings settings,
        int plannedSets,
        StrengthState state,
        ProgressionTarget target,
        DateTimeOffset now,
        ProgressionRules rules)
    {
        var unchanged = new ReliefPlan(target, plannedSets, null);
        var points = state.TrendPointsOldestFirst;

        if (points.Count == 0)
        {
            return unchanged;
        }

        var sets = ReducedSets(plannedSets, rules.StallResponse);

        if (RunningWeek(points, now, rules.StallResponse) is { } week && sets < plannedSets)
        {
            var hasNewStruggle = points[^1].ServedReason != ProgressionReason.ReducedLoadAndVolume
                && HasRepeatedStruggle(settings, points, rules);

            return hasNewStruggle
                ? LoadAndVolumeRelief(settings, plannedSets, target, points[^1], rules) ?? unchanged
                : RunningVolumeRelief(settings, sets, target, points, week, rules);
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
            && sets < plannedSets
            && !IsBrakedByARecentRelief(state, now, rules.StallResponse)
            && now < points[^1].StartedAt + rules.StallResponse.PendingVolumeReliefLifetime
            && HasLastingStall(settings, state, rules))
        {
            return PendingVolumeRelief(settings, sets, target, points[^1], rules);
        }

        return unchanged;
    }

    public static int ReducedSets(int plannedSets, StallResponseSettings settings)
    {
        var removed = (int)Math.Round(plannedSets * settings.VolumeReductionFraction, MidpointRounding.AwayFromZero);

        return Math.Max(plannedSets - removed, Math.Min(plannedSets, 1));
    }

    private static ServedVolumeWeek? RunningWeek(
        IReadOnlyList<SessionStrengthPoint> points,
        DateTimeOffset now,
        StallResponseSettings settings)
    {
        var served = points
            .Select(point => new ServedSession(point.StartedAt, point.ServedReason == ProgressionReason.ReducedVolume && !point.WasLighter ? null : point.ServedReason))
            .ToList();

        if (LastLighterWeekFirstIndex(served, settings) is not { } firstServed)
        {
            return null;
        }

        var endsAt = points[firstServed].StartedAt + settings.VolumeReliefDuration;

        return now < endsAt ? new ServedVolumeWeek(firstServed, endsAt) : null;
    }

    private static int? LastLighterWeekFirstIndex(IReadOnlyList<ServedSession> sessions, StallResponseSettings settings)
    {
        int? first = null;
        var previous = 0;

        for (var index = 0; index < sessions.Count; index++)
        {
            if (sessions[index].Reason != ProgressionReason.ReducedVolume)
            {
                continue;
            }

            if (first is not { } started
                || sessions[index].StartedAt >= sessions[started].StartedAt + settings.VolumeReliefDuration
                || index - previous - 1 >= settings.SessionsBetweenReliefs)
            {
                first = index;
            }

            previous = index;
        }

        return first;
    }

    private static bool IsBrakedByARecentRelief(StrengthState state, DateTimeOffset now, StallResponseSettings settings)
    {
        var served = state.Served;
        DateTimeOffset? lighterWeekStart = LastLighterWeekFirstIndex(served, settings) is { } index ? served[index].StartedAt : null;
        var latestStart = lighterWeekStart is { } week && state.TrendRestartsAt is { } deload
            ? (week > deload ? week : deload)
            : lighterWeekStart ?? state.TrendRestartsAt;

        return latestStart is { } start && now < start + settings.MinimumTimeBetweenLighterWeeks;
    }

    internal static bool HasLastingStall(ProgressionSettings settings, StrengthState state, ProgressionRules rules)
    {
        var exposures = ProgressionCalculator.TrendExposures(settings, state, rules);
        var readings = rules.StallResponse.ConsecutiveStalledReadings;
        var detection = ProgressionCalculator.TrendDetection(state, rules);

        return exposures.Count >= readings
            && Enumerable.Range(0, readings).All(sessionsBack => StallDetector
                .Detect(exposures.Take(exposures.Count - sessionsBack).ToList(), detection)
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

    private static ReliefPlan PendingVolumeRelief(
        ProgressionSettings settings,
        int sets,
        ProgressionTarget target,
        SessionStrengthPoint latest,
        ProgressionRules rules)
    {
        var exposure = ProgressionCalculator.Exposure(settings, latest, rules);

        return CappedVolumePlan(settings, sets, target, exposure, false, null);
    }

    private static ReliefPlan RunningVolumeRelief(
        ProgressionSettings settings,
        int sets,
        ProgressionTarget target,
        IReadOnlyList<SessionStrengthPoint> points,
        ServedVolumeWeek week,
        ProgressionRules rules)
    {
        var beforeWeek = ProgressionCalculator.Exposure(settings, points[Math.Max(week.FirstServedIndex - 1, 0)], rules);
        var hadLighterDay = points
            .Skip(week.FirstServedIndex)
            .Any(point => point.ServedReason == ProgressionReason.ReducedLoadAndVolume);

        return CappedVolumePlan(settings, sets, target, beforeWeek, hadLighterDay, week.EndsAt);
    }

    private static ReliefPlan CappedVolumePlan(
        ProgressionSettings settings,
        int sets,
        ProgressionTarget target,
        ProgressionExposure held,
        bool hadLighterDay,
        DateTimeOffset? endsAt)
    {
        var heldReps = HeldReps(settings, held);
        var mustNotExceedTarget = hadLighterDay || target.Details.Any(IsHoldCause);

        if (!mustNotExceedTarget || target.WeightKg is not { } targetKg || targetKg > held.WeightKg)
        {
            return VolumePlan(target, sets, held.WeightKg, heldReps, false, endsAt);
        }

        var reps = targetKg < held.WeightKg ? target.Reps : Math.Min(target.Reps, heldReps);

        return VolumePlan(target, sets, targetKg, reps, target.Details.Contains(TargetReasonDetail.LoadReduced), endsAt);
    }

    private static bool IsHoldCause(TargetReasonDetail detail) =>
        detail is TargetReasonDetail.RepsBelowRange
            or TargetReasonDetail.HarderThanTargetEffort
            or TargetReasonDetail.RepeatedLimitSets;

    private static ReliefPlan VolumePlan(
        ProgressionTarget target,
        int sets,
        decimal weightKg,
        int reps,
        bool isLighterLoad,
        DateTimeOffset? endsAt)
    {
        var details = target.Details.Where(detail => detail != TargetReasonDetail.LoadReduced).ToList();

        if (isLighterLoad)
        {
            details.Add(TargetReasonDetail.LoadReduced);
        }

        return new ReliefPlan(
            target with { WeightKg = weightKg, Reps = reps, Reason = ProgressionReason.ReducedVolume, Details = details },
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
        var steppedKg = SteppedDownWeight(settings, exposure.WeightKg, rules);
        var lighterKg = isAlreadyLighter ? Lower(target.WeightKg, steppedKg) : steppedKg;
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

        var dropKg = stepKg * rules.StallResponse.LoadStepsDown;
        var onGridKg = WeightGrid.Ceiling(weightKg - dropKg, weightKg, stepKg);
        var loweredKg = weightKg - onGridKg >= stepKg * rules.StallResponse.MinimumLoadDropStepFraction
            ? onGridKg
            : weightKg - dropKg;

        return loweredKg > 0 ? loweredKg : null;
    }

    private static decimal? Lower(decimal? first, decimal? second) =>
        first is { } a && second is { } b ? Math.Min(a, b) : first;

    private static int HeldReps(ProgressionSettings settings, ProgressionExposure exposure) =>
        exposure.WeightKg == 0 ? ProgressionCalculator.BodyweightHeldReps(settings, exposure) : Math.Clamp(exposure.TypicalReps, settings.RepsMin, settings.RepsMax);
}
