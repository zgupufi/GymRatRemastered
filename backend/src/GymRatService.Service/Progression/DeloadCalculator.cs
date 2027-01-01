using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class DeloadCalculator
{
    public static DeloadTrigger? Offer(
        ProgressionSettings settings,
        StrengthState state,
        ProgressionTarget target,
        DateTimeOffset? declinedAt,
        DateTimeOffset now,
        int? readiness = null,
        bool hasRepeatedJointAche = false,
        DateTimeOffset? acheDeclinedAt = null) =>
        Offer(settings, state, target, declinedAt, now, readiness, ProgressionRules.Default, hasRepeatedJointAche, acheDeclinedAt);

    public static DeloadTrigger? Offer(
        ProgressionSettings settings,
        StrengthState state,
        ProgressionTarget target,
        DateTimeOffset? declinedAt,
        DateTimeOffset now,
        int? readiness,
        ProgressionRules rules,
        bool hasRepeatedJointAche = false,
        DateTimeOffset? acheDeclinedAt = null,
        int? plannedSets = null)
    {
        var points = state.TrendPointsOldestFirst;

        if (points.Count == 0 || now >= points[^1].StartedAt + rules.Deload.OfferLifetime)
        {
            return null;
        }

        if (hasRepeatedJointAche && !IsCoolingDown(points, acheDeclinedAt, now, rules.Deload))
        {
            return DeloadTrigger.JointAche;
        }

        if (points[^1].IsRelief || IsCoolingDown(points, declinedAt, now, rules.Deload))
        {
            return null;
        }

        if (target.Reason == ProgressionReason.IncreaseWeight)
        {
            return null;
        }

        var exposures = ProgressionCalculator.TrendExposures(settings, state, rules);
        var assessment = StallDetector.Detect(exposures, ProgressionCalculator.TrendDetection(state, rules));

        if (assessment.Trend == StallTrend.Stalled)
        {
            if (assessment.Evidence.Contains(StallEvidence.RepeatedHighEffortDeclines))
            {
                return DeloadTrigger.RepeatedDeclines;
            }

            if ((ProgressionCalculator.IsUnbeatenSinceTheLatestLighterSession(settings, state, rules)
                    || HasRefusedALighterWeek(points, rules.Deload)
                    || CannotCutSets(plannedSets, rules))
                && StallResponseCalculator.HasLastingStall(settings, state, rules))
            {
                return DeloadTrigger.StallAfterRelief;
            }
        }

        return rules.Readiness.IsLow(readiness) && StallDetector.HasRepeatedDeclines(exposures, rules.StallDetection)
            ? DeloadTrigger.DeclinesWithLowReadiness
            : null;
    }

    private static bool CannotCutSets(int? plannedSets, ProgressionRules rules) =>
        plannedSets is { } planned && StallResponseCalculator.ReducedSets(planned, rules.StallResponse) >= planned;

    private static bool HasRefusedALighterWeek(IReadOnlyList<SessionStrengthPoint> points, DeloadSettings settings)
    {
        var refused = points.ToList().FindIndex(point => point.ServedReason == ProgressionReason.ReducedVolume && !point.WasLighter);

        return refused >= 0 && points.Count - refused - 1 >= settings.SessionsAfterRefusedLighterWeek;
    }

    public static DeloadPlan? Plan(ProgressionSettings settings, int plannedSets, StrengthState state, ProgressionTarget target) =>
        Plan(settings, plannedSets, state, target, ProgressionRules.Default);

    public static DeloadPlan? Plan(
        ProgressionSettings settings,
        int plannedSets,
        StrengthState state,
        ProgressionTarget target,
        ProgressionRules rules)
    {
        var point = state.PointsOldestFirst.LastOrDefault(entry => !entry.WasLighter) ?? state.PointsOldestFirst.LastOrDefault();

        if (point is null)
        {
            return null;
        }

        var exposure = ProgressionCalculator.Exposure(settings, point, rules);
        var cutKg = ReducedWeight(settings, exposure.WeightKg, rules);
        var weightKg = target.WeightKg is { } targetKg ? Math.Min(cutKg, targetKg) : cutKg;
        var reps = Math.Min(ReducedReps(settings, exposure, rules.Deload), target.Reps);
        var repsInReserve = Math.Min(
            Math.Max(settings.RirMin + rules.Deload.RepsInReserveRaise, rules.Deload.MinimumRepsInReserve),
            rules.Deload.MaximumRepsInReserve);

        return new DeloadPlan(
            target with
            {
                WeightKg = weightKg,
                Reps = reps,
                Reason = ProgressionReason.Deload,
                Details = weightKg < exposure.WeightKg ? [TargetReasonDetail.LoadReduced] : [],
            },
            ReducedSets(plannedSets, rules.Deload),
            settings with
            {
                RepsMin = Math.Min(settings.RepsMin, reps),
                RirMin = repsInReserve,
                RirMax = rules.Deload.MaximumRepsInReserve,
            });
    }

    public static int ReducedSets(int plannedSets, DeloadSettings settings) =>
        Math.Max(plannedSets - (int)Math.Floor(plannedSets * settings.VolumeReductionFraction), Math.Min(plannedSets, 1));

    private static bool IsCoolingDown(
        IReadOnlyList<SessionStrengthPoint> points,
        DateTimeOffset? declinedAt,
        DateTimeOffset now,
        DeloadSettings settings) =>
        declinedAt is { } declined
        && (now < declined + settings.DeclineCooldown
            || points.Count(point => point.StartedAt > declined) < settings.SessionsAfterDecline);

    private static decimal ReducedWeight(ProgressionSettings settings, decimal weightKg, ProgressionRules rules)
    {
        var stepKg = settings.WeightStepKg;

        if (stepKg > weightKg * rules.MaximumSingleStepDropFraction)
        {
            return weightKg;
        }

        var onGridKg = WeightGrid.Round(weightKg * (1 - rules.Deload.LoadReductionFraction), weightKg, stepKg);
        var dropKg = weightKg - onGridKg;

        return dropKg >= stepKg * rules.StallResponse.MinimumLoadDropStepFraction
            && dropKg <= weightKg * rules.Deload.MaximumLoadReductionFraction
                ? onGridKg
                : weightKg - stepKg;
    }

    private static int ReducedReps(ProgressionSettings settings, ProgressionExposure exposure, DeloadSettings deload)
    {
        var reps = exposure.WeightKg == 0
            ? Math.Min((int)Math.Round(exposure.TypicalReps * deload.BodyweightRepFraction, MidpointRounding.AwayFromZero), exposure.TypicalReps - 1)
            : Math.Min(settings.RepsMin, exposure.TypicalReps - deload.RepReduction);

        return Math.Max(reps, 1);
    }
}
