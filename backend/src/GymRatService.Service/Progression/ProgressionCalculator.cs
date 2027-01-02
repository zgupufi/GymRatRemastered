using GymRatService.Common.Constants;
using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class ProgressionCalculator
{
    public static ProgressionTarget Calculate(ProgressionSettings settings, StrengthState state) =>
        Calculate(settings, state, ProgressionRules.Default);

    public static ProgressionTarget Calculate(ProgressionSettings settings, StrengthState state, ProgressionRules rules, DateTimeOffset asOf)
    {
        return AfterBreakIfAway(settings, state, Calculate(settings, state, rules), asOf, rules);
    }

    public static ProgressionTarget AfterBreakIfAway(
        ProgressionSettings settings, StrengthState state, ProgressionTarget target, DateTimeOffset asOf, ProgressionRules rules) =>
        IsAfterBreak(state, asOf, rules) ? AfterBreak(settings, target, DaysAway(state, asOf) ?? 0, rules) : target;

    public static int? DaysAway(StrengthState state, DateTimeOffset asOf) =>
        (state.LastSessionAt ?? (state.Served.Count == 0 ? null : state.Served[^1].StartedAt)) is { } lastAt ? (int)Math.Floor((asOf - lastAt).TotalDays) : null;

    public static bool IsAfterBreak(StrengthState state, DateTimeOffset asOf, ProgressionRules rules) =>
        DaysAway(state, asOf) >= rules.BreakDaysWithoutRaise;

    private static ProgressionTarget AfterBreak(ProgressionSettings settings, ProgressionTarget target, int daysAway, ProgressionRules rules)
    {
        if (target.LastWeightKg is not { } lastWeightKg || target.Reason == ProgressionReason.NoHistory)
        {
            return target;
        }

        var lastKg = Math.Min(target.WeightKg ?? lastWeightKg, lastWeightKg);

        var share = daysAway >= rules.BreakDaysMuchLighter ? rules.BreakMuchLighterFraction
            : daysAway >= rules.BreakDaysLighter ? rules.BreakLighterFraction
            : 0m;

        if (lastKg == 0)
        {
            var typicalReps = target.LastReps.Count == 0 ? settings.RepsMin : target.LastReps.Order().ElementAt(target.LastReps.Count / 2);

            return target with { Reps = Math.Max(1, (int)Math.Floor(typicalReps * (1 - share))), Reason = ProgressionReason.Hold, Details = [] };
        }

        var weightKg = share == 0 || settings.WeightStepKg > lastKg * rules.MaximumSingleStepDropFraction
            ? lastKg
            : Math.Max(0, WeightGrid.Floor(lastKg * (1 - share), lastKg, settings.WeightStepKg));

        return target with { WeightKg = weightKg, Reps = settings.RepsMin, Reason = ProgressionReason.Hold, Details = [] };
    }

    public static ProgressionTarget Calculate(ProgressionSettings settings, StrengthState state, ProgressionRules rules)
    {
        var exposures = state.PointsOldestFirst
            .Reverse()
            .Take(3)
            .Select(point => Exposure(settings, point, rules))
            .ToList();

        if (exposures.Count == 0)
        {
            return new ProgressionTarget(null, settings.RepsMin, ProgressionReason.NoHistory, null, [], []);
        }

        var trend = StallDetector.Detect(TrendExposures(settings, state, rules), TrendDetection(state, rules));
        var isStalled = trend.Trend == StallTrend.Stalled;
        var last = exposures[0];
        var previous = exposures.ElementAtOrDefault(1);
        var holdDetails = HoldDetails(settings, last, previous, rules);

        if (holdDetails.Count > 0)
        {
            var wasHeld = previous is not null
                && previous.WeightKg == last.WeightKg
                && HoldDetails(settings, previous, exposures.ElementAtOrDefault(2), rules).Count > 0;

            var raisedOnRepsAlone = previous is not null
                && previous.WeightKg > 0
                && previous.WeightKg < last.WeightKg
                && IsFarAboveTheRange(settings, previous.Sets, rules)
                && !IsRealisticRaise(settings, previous, exposures.ElementAtOrDefault(2), last.WeightKg, rules);

            return Hold(settings, state, last, raisedOnRepsAlone, holdDetails, wasHeld, isStalled, rules);
        }

        var target = Progress(settings, state, last, previous, rules);

        return isStalled && target.Reason == ProgressionReason.AddRep
            ? target with { Reason = ProgressionReason.Stalled }
            : target;
    }

    public static ProgressionTarget FirstInThisRange(ProgressionSettings settings, StrengthState state, ProgressionRules rules)
    {
        var last = Calculate(settings, state, rules);
        var weightKg = last.LastWeightKg;

        if (weightKg is > 0 && state is { Confidence: not StrengthConfidence.Low, Estimate: { } estimate })
        {
            var anchorKg = weightKg.Value;
            var fittedKg = WeightGrid.Floor(OneRepMaxFormula.LoadFor(estimate.ValueKg, settings.RepsMin, settings.TargetRepsInReserve), anchorKg, settings.WeightStepKg);
            var cappedKg = WeightGrid.Floor(anchorKg * (1 + rules.MaximumFirstWeightIncreaseFraction), anchorKg, settings.WeightStepKg);

            weightKg = Math.Max(0, Math.Min(fittedKg, cappedKg));
        }

        return new ProgressionTarget(weightKg, settings.RepsMin, ProgressionReason.Hold, last.LastWeightKg, last.LastReps, [TargetReasonDetail.NewRepRange]);
    }

    public static decimal IncreaseWeight(decimal weightKg, decimal stepKg) => weightKg + stepKg;

    internal static List<TrendExposure> TrendExposures(ProgressionSettings settings, StrengthState state, ProgressionRules rules) =>
        state.TrendPointsOldestFirst
            .Where(point => !point.WasLighter)
            .Select(point => TrendExposureOf(settings, point, rules))
            .ToList();

    internal static StallDetectionSettings TrendDetection(StrengthState state, ProgressionRules rules) =>
        state.TrendPointsOldestFirst.Any(point => point.WasLighter)
            ? rules.StallDetection with { EarlierStalledReadingsForAFlatRun = 0 }
            : rules.StallDetection;

    internal static bool IsClimbingIntoTheLatestSession(ProgressionSettings settings, StrengthState state, ProgressionRules rules)
    {
        var latest = state.PointsOldestFirst.TakeLast(rules.StallDetection.ConsecutiveRisesToClimb + 1).ToList();

        return !latest.Any(point => point.WasLighter)
            && StallDetector.IsClimbing(latest.Select(point => TrendExposureOf(settings, point, rules)).ToList(), rules.StallDetection);
    }

    internal static bool HadEarnedAnIncreaseBeforeTheLatestSession(
        ProgressionSettings settings,
        StrengthState state,
        ProgressionRules rules)
    {
        var points = state.PointsOldestFirst;

        if (points.Count < 2 || points.TakeLast(2).Any(point => point.WasLighter))
        {
            return false;
        }

        var latest = Exposure(settings, points[^1], rules);
        var previous = Exposure(settings, points[^2], rules);
        var beforeThat = points.Count > 2 ? Exposure(settings, points[^3], rules) : null;

        return previous.WeightKg == latest.WeightKg
            && HoldDetails(settings, previous, beforeThat, rules).Count == 0
            && LighterStruggleCount(settings, previous, rules) == 0
            && ReachedTheTop(settings, previous);
    }

    internal static bool IsUnbeatenSinceTheLatestLighterSession(
        ProgressionSettings settings,
        StrengthState state,
        ProgressionRules rules)
    {
        var points = state.TrendPointsOldestFirst.ToList();
        var lighterIndex = points.FindLastIndex(point => point.WasLighter);

        if (lighterIndex < 0)
        {
            return false;
        }

        var before = points.Take(lighterIndex)
            .Where(point => !point.WasLighter)
            .Select(point => TrendExposureOf(settings, point, rules))
            .ToList();

        return before.Count > 0
            && !points.Skip(lighterIndex + 1)
                .Any(point => StallDetector.BeatsAll(before, TrendExposureOf(settings, point, rules), rules.StallDetection));
    }

    internal static ProgressionExposure Exposure(ProgressionSettings settings, SessionStrengthPoint point, ProgressionRules rules)
    {
        var all = point.Sets.Select(scored => scored.Set).ToList();
        var top = point.TopSets.Select(scored => scored.Set).ToList();
        var weightKg = AnchorWeight(settings, all, top, rules);
        var firstAnchorIndex = all.FindIndex(set => set.WeightKg == weightKg);
        var laterLighterSets = all.Skip(firstAnchorIndex + 1).Where(set => set.WeightKg > 0 && set.WeightKg < weightKg).ToList();

        return new ProgressionExposure(weightKg, all.Where(set => set.WeightKg == weightKg).ToList(), laterLighterSets);
    }

    private static TrendExposure TrendExposureOf(ProgressionSettings settings, SessionStrengthPoint point, ProgressionRules rules)
    {
        var exposure = Exposure(settings, point, rules);
        var setsWithEffort = exposure.Sets.Count(set => set.RepsInReserve is not null);
        var hasEnoughEffort = setsWithEffort >= exposure.Sets.Count * rules.StallDetection.MinimumEffortSetShare;

        return new TrendExposure(
            exposure.WeightKg,
            exposure.TypicalReps,
            hasEnoughEffort ? exposure.TypicalRepsInReserve : null,
            exposure.Sets.Count,
            exposure.Sets.Sum(set => set.Reps));
    }

    private static decimal AnchorWeight(
        ProgressionSettings settings,
        List<LoggedSet> all,
        List<LoggedSet> top,
        ProgressionRules rules)
    {
        var candidates = top.Where(set => set.Reps >= Math.Min(rules.MinimumAnchorReps, settings.RepsMin)).ToList();
        var heaviestKg = (candidates.Count > 0 ? candidates : top).Max(set => set.WeightKg);
        var heaviestSets = all.Where(set => set.WeightKg == heaviestKg).ToList();

        if (heaviestKg == 0 || ProgressionExposure.TypicalRepsOf(heaviestSets) >= settings.RepsMin)
        {
            return heaviestKg;
        }

        var firstHeaviestIndex = all.FindIndex(set => set.WeightKg == heaviestKg);

        var heaviestTypicalReps = ProgressionExposure.TypicalRepsOf(heaviestSets);

        return all
            .Select((set, index) => (Set: set, Index: index))
            .Where(entry => entry.Set.WeightKg > 0 && entry.Set.WeightKg < heaviestKg)
            .GroupBy(entry => entry.Set.WeightKg)
            .Where(load =>
            {
                var typicalReps = ProgressionExposure.TypicalRepsOf(load.Select(entry => entry.Set));
                var isInRange = typicalReps >= settings.RepsMin;

                if (load.Count() > heaviestSets.Count)
                {
                    return load.Key >= heaviestKg * rules.MinimumReplacementLoadFraction
                        && (isInRange || typicalReps > heaviestTypicalReps);
                }

                return isInRange
                    && load.Count() == heaviestSets.Count
                    && load.Any(entry => top.Contains(entry.Set))
                    && load.Any(entry => entry.Index > firstHeaviestIndex);
            })
            .Select(load => load.Key)
            .DefaultIfEmpty(heaviestKg)
            .Max();
    }

    private static List<TargetReasonDetail> HoldDetails(
        ProgressionSettings settings,
        ProgressionExposure exposure,
        ProgressionExposure? predecessor,
        ProgressionRules rules)
    {
        var details = new List<TargetReasonDetail>();

        if (exposure.WeightKg > 0 && exposure.TypicalReps < settings.RepsMin)
        {
            details.Add(TargetReasonDetail.RepsBelowRange);
        }

        if (exposure.TypicalRepsInReserve < settings.RirMin && !ReachedTheTopWithEnoughInTheTank(settings, exposure))
        {
            details.Add(TargetReasonDetail.HarderThanTargetEffort);
        }

        var limitSets = LimitSetCount(settings, exposure, rules);
        var repeatsPrevious = limitSets > 0
            && predecessor is not null
            && predecessor.WeightKg == exposure.WeightKg
            && LimitSetCount(settings, predecessor, rules) > 0;

        if (limitSets >= rules.MinimumRepeatedLimitSets || repeatsPrevious)
        {
            details.Add(TargetReasonDetail.RepeatedLimitSets);
        }

        return details;
    }

    internal static bool ReachedTheTop(ProgressionSettings settings, ProgressionExposure exposure) =>
        exposure.TypicalReps >= settings.RepsMax && exposure.Sets.All(set => set.Reps >= Math.Max(settings.RepsMin, settings.RepsMax - 1));

    internal static int LimitSetCount(ProgressionSettings settings, ProgressionExposure exposure, ProgressionRules rules) =>
        exposure.Sets.Count(set => LimitSets.IsLimit(settings, set))
        + LighterStruggleCount(settings, exposure, rules);

    private static bool ReachedTheTopWithEnoughInTheTank(ProgressionSettings settings, ProgressionExposure exposure) =>
        exposure.WeightKg > 0
            && ReachedTheTop(settings, exposure)
            && exposure.TypicalReps + exposure.TypicalRepsInReserve.GetValueOrDefault() >= settings.RepsMin + settings.TargetRepsInReserve;

    private static int LighterStruggleCount(ProgressionSettings settings, ProgressionExposure exposure, ProgressionRules rules)
    {
        var struggles = exposure.LaterLighterSets.Count(set => LimitSets.IsLimit(settings, set));

        return struggles >= exposure.Sets.Count ? struggles : 0;
    }

    internal static int BodyweightHeldReps(ProgressionSettings settings, ProgressionExposure exposure) =>
        exposure.TypicalRepsInReserve is { } repsLeft && repsLeft < settings.RirMin
            ? Math.Max(1, exposure.TypicalReps + repsLeft - settings.TargetRepsInReserve)
            : exposure.TypicalReps;

    private static ProgressionTarget Hold(
        ProgressionSettings settings,
        StrengthState state,
        ProgressionExposure last,
        bool raisedOnRepsAlone,
        List<TargetReasonDetail> details,
        bool wasHeld,
        bool isStalled,
        ProgressionRules rules)
    {
        var reason = isStalled ? ProgressionReason.Stalled : ProgressionReason.Hold;

        if (last.WeightKg == 0)
        {
            return Target(0, BodyweightHeldReps(settings, last), reason, last, details);
        }

        if (settings.IsAddedToBodyweight)
        {
            return HoldAddedWeight(settings, last, details, wasHeld, reason);
        }

        if (!wasHeld
            && details.Contains(TargetReasonDetail.RepsBelowRange)
            && last.TypicalReps < settings.RepsMin
            && raisedOnRepsAlone
            && WayBack(settings, state, last, rules) is { } backAtOnce)
        {
            details.Add(TargetReasonDetail.LoadReduced);

            return Target(backAtOnce.WeightKg, backAtOnce.Reps, reason, last, details);
        }

        if (last.TypicalRepsInReserve is null
            && last.TypicalReps <= settings.RepsMin - rules.UnratedRepsBelowRangeToDropAtOnce
            && last.Sets.All(set => set.Reps < settings.RepsMin)
            && !WasDoneInRange(settings, state, last.WeightKg, rules)
            && ReducedWeight(settings, new RollingEstimate(OneRepMaxFormula.Estimate(last.WeightKg, last.TypicalReps), StrengthEstimateBasis.RepsAndLoad, false), last.WeightKg, rules) is { } droppedKg)
        {
            details.Add(TargetReasonDetail.LoadReduced);

            return Target(droppedKg, settings.RepsMin, reason, last, details);
        }

        var isRepeatedStruggle = wasHeld || details.Contains(TargetReasonDetail.RepsBelowRange);

        if (isRepeatedStruggle
            && ReliableEstimate(state) is { IsLowerBound: false } estimate
            && ReducedWeight(settings, estimate, last.WeightKg, rules) is { } reducedKg)
        {
            details.Add(TargetReasonDetail.LoadReduced);

            return Target(reducedKg, settings.RepsMin, reason, last, details);
        }

        if (wasHeld
            && details.Contains(TargetReasonDetail.RepsBelowRange)
            && settings.WeightStepKg > last.WeightKg * rules.MaximumSingleStepDropFraction
            && WayBack(settings, state, last, rules) is { } back)
        {
            details.Add(TargetReasonDetail.LoadReduced);

            return Target(back.WeightKg, back.Reps, reason, last, details);
        }

        var heldReps = LighterStruggleCount(settings, last, rules) > 0
            ? settings.RepsMin
            : Math.Clamp(last.TypicalReps, settings.RepsMin, settings.RepsMax);

        return Target(last.WeightKg, heldReps, reason, last, details);
    }

    private static ProgressionTarget HoldAddedWeight(
        ProgressionSettings settings,
        ProgressionExposure last,
        List<TargetReasonDetail> details,
        bool wasHeld,
        ProgressionReason reason)
    {
        var isBelowRange = details.Contains(TargetReasonDetail.RepsBelowRange);

        if (isBelowRange && (wasHeld || last.TypicalReps <= settings.RepsMin - 2))
        {
            details.Add(TargetReasonDetail.LoadReduced);

            return Target(Math.Max(0, last.WeightKg - settings.WeightStepKg), settings.RepsMin, reason, last, details);
        }

        return Target(last.WeightKg, Math.Clamp(last.TypicalReps, settings.RepsMin, settings.RepsMax), reason, last, details);
    }

    private static ProgressionTarget Progress(
        ProgressionSettings settings,
        StrengthState state,
        ProgressionExposure last,
        ProgressionExposure? previous,
        ProgressionRules rules)
    {
        if (last.WeightKg == 0)
        {
            return Target(0, last.TypicalReps + 1, ProgressionReason.AddRep, last, []);
        }

        var increasedKg = IncreaseWeight(last.WeightKg, settings.WeightStepKg);
        var mayIncrease = LighterStruggleCount(settings, last, rules) == 0;

        if (mayIncrease && ReachedTheTop(settings, last))
        {
            if (!IsRealisticRaise(settings, last, previous, increasedKg, rules) && !MayRaiseOnRepsAlone(settings, state, last, increasedKg, rules))
            {
                if (IsFarAboveTheRange(settings, last.Sets, rules))
                {
                    return Target(last.WeightKg, last.TypicalReps, ProgressionReason.Hold, last, [TargetReasonDetail.StepTooLarge]);
                }

                return Target(
                    last.WeightKg,
                    Math.Max(last.TypicalReps + 1, settings.RepsMin),
                    ProgressionReason.AddRep,
                    last,
                    [TargetReasonDetail.StepTooLarge]);
            }

            var raisedKg = settings.IsAddedToBodyweight ? increasedKg : EarnedWeight(settings, state, last, increasedKg, rules);

            return Target(
                raisedKg,
                RepsAfterRaise(settings, last, raisedKg),
                ProgressionReason.IncreaseWeight,
                last,
                [TargetReasonDetail.TopOfRangeReached]);
        }

        if (mayIncrease
            && !settings.IsAddedToBodyweight
            && IsEasierThanTheZone(settings, last)
            && ReliableEstimate(state) is { } estimate
            && FittedWeight(settings, estimate, last.WeightKg) >= increasedKg
            && IsRealisticRaise(settings, last, previous, increasedKg, rules))
        {
            var raisedKg = EarnedWeight(settings, state, last, increasedKg, rules);

            return Target(
                raisedKg,
                RepsAfterRaise(settings, last, raisedKg),
                ProgressionReason.IncreaseWeight,
                last,
                [TargetReasonDetail.EasierThanTargetEffort]);
        }

        var reps = Math.Min(Math.Max(last.TypicalReps + 1, settings.RepsMin), settings.RepsMax);

        return Target(last.WeightKg, reps, ProgressionReason.AddRep, last, []);
    }

    private static decimal RepsToFailureAt(ProgressionExposure last, decimal weightKg) =>
        last.WeightKg * (OneRepMaxFormula.RepsDivisor + last.TypicalReps + last.TypicalRepsInReserve.GetValueOrDefault()) / weightKg
            - OneRepMaxFormula.RepsDivisor;

    private static int RepsAfterRaise(ProgressionSettings settings, ProgressionExposure last, decimal raisedKg)
    {
        if (settings.IsAddedToBodyweight)
        {
            return settings.RepsMin;
        }

        var reps = (int)Math.Floor(RepsToFailureAt(last, raisedKg)) - settings.RirMax - 1;

        return Math.Clamp(reps, settings.RepsMin, settings.RepsMax);
    }

    private static bool IsRealisticRaise(
        ProgressionSettings settings,
        ProgressionExposure last,
        ProgressionExposure? previous,
        decimal nextKg,
        ProgressionRules rules)
    {
        if (settings.IsAddedToBodyweight)
        {
            return true;
        }

        var stepKg = nextKg - last.WeightKg;
        var isRated = last.TypicalRepsInReserve is not null;
        var neededReps = isRated ? settings.RepsMin + settings.RirMin : settings.RepsMin;

        return RepsToFailureAt(last, nextKg) >= neededReps
            || (!isRated && stepKg <= last.WeightKg * rules.MaximumUnratedRaiseFraction)
            || (stepKg <= last.WeightKg * rules.MaximumRepeatedEasyRaiseFraction
                && previous is not null
                && previous.WeightKg == last.WeightKg
                && IsEasyAtTheTop(settings, last)
                && IsEasyAtTheTop(settings, previous));
    }

    private static bool WasDoneInRange(ProgressionSettings settings, StrengthState state, decimal weightKg, ProgressionRules rules) =>
        state.PointsOldestFirst
            .Where(point => !point.WasLighter)
            .Select(point => Exposure(settings, point, rules))
            .Any(exposure => exposure.WeightKg == weightKg && exposure.TypicalReps >= settings.RepsMin);

    private static bool IsEasierThanTheZone(ProgressionSettings settings, ProgressionExposure last) =>
        last.TypicalRepsInReserve > settings.RirMax
            || (settings.RirMax == SetScoringSettings.Default.MaximumRepsInReserve
                && last.TypicalRepsInReserve == settings.RirMax
                && last.TypicalReps >= settings.RepsMin);

    private static bool IsFarAboveTheRange(ProgressionSettings settings, IReadOnlyList<LoggedSet> sets, ProgressionRules rules) =>
        sets.All(set => set.Reps >= settings.RepsMax + rules.RepsAboveRangeToRaiseAnyway);

    private static bool MayRaiseOnRepsAlone(ProgressionSettings settings, StrengthState state, ProgressionExposure last, decimal nextKg, ProgressionRules rules) =>
        IsFarAboveTheRange(settings, last.Sets, rules)
        && RepsToFailureAt(last, nextKg) >= settings.RepsMin
        && !HasFailedAtOrAbove(settings, state, nextKg, rules);

    private static bool HasFailedAtOrAbove(ProgressionSettings settings, StrengthState state, decimal weightKg, ProgressionRules rules) =>
        state.PointsOldestFirst
            .Where(point => !point.WasLighter)
            .Select(point => Exposure(settings, point, rules))
            .Any(exposure => exposure.WeightKg >= weightKg && exposure.TypicalReps < settings.RepsMin);

    private static bool IsEasyAtTheTop(ProgressionSettings settings, ProgressionExposure exposure) =>
        exposure.Sets.All(set => set.Reps >= settings.RepsMax)
            && (exposure.TypicalRepsInReserve is null || exposure.TypicalRepsInReserve >= SetScoringSettings.Default.MaximumRepsInReserve);

    private static (decimal WeightKg, int Reps)? WayBack(
        ProgressionSettings settings,
        StrengthState state,
        ProgressionExposure last,
        ProgressionRules rules) =>
        state.PointsOldestFirst
            .Reverse()
            .Where(point => !point.WasLighter)
            .Select(point => Exposure(settings, point, rules))
            .Where(exposure => exposure.WeightKg > 0 && exposure.WeightKg < last.WeightKg && exposure.TypicalReps >= settings.RepsMin)
            .Select(exposure => ((decimal WeightKg, int Reps)?)(exposure.WeightKg, Math.Min(exposure.TypicalReps, settings.RepsMax)))
            .FirstOrDefault();

    private static decimal EarnedWeight(
        ProgressionSettings settings,
        StrengthState state,
        ProgressionExposure last,
        decimal singleStepKg,
        ProgressionRules rules)
    {
        if (rules.MaximumStepsUp <= 1
            || state.PointsOldestFirst[^1].WasLighter
            || LimitSetCount(settings, last, rules) > 0
            || StruggledAboveTheWorkingLoad(settings, state.PointsOldestFirst[^1], last)
            || !last.Sets.All(set => set.RepsInReserve >= settings.TargetRepsInReserve)
            || ReliableEstimate(state) is not { } estimate)
        {
            return singleStepKg;
        }

        var supportedKg = Math.Min(FittedWeight(settings, estimate, last.WeightKg), last.WeightKg * (1 + rules.MaximumMultiStepIncreaseFraction));

        return Enumerable.Range(1, rules.MaximumStepsUp - 1)
            .Select(extraSteps => singleStepKg + extraSteps * settings.WeightStepKg)
            .Where(weightKg => weightKg <= supportedKg)
            .DefaultIfEmpty(singleStepKg)
            .Max();
    }

    private static bool StruggledAboveTheWorkingLoad(
        ProgressionSettings settings,
        SessionStrengthPoint latest,
        ProgressionExposure exposure) =>
        latest.Sets.Any(scored => scored.Set.WeightKg > exposure.WeightKg
            && (scored.Set.Reps < settings.RepsMin || scored.Set.RepsInReserve < settings.TargetRepsInReserve));

    private static RollingEstimate? ReliableEstimate(StrengthState state) =>
        state is { Confidence: not StrengthConfidence.Low, Estimate.Basis: StrengthEstimateBasis.RirAdjusted }
            ? state.Estimate
            : null;

    private static decimal FittedWeight(ProgressionSettings settings, RollingEstimate estimate, decimal anchorKg)
    {
        var loadKg = OneRepMaxFormula.LoadFor(estimate.ValueKg, settings.RepsMin, settings.TargetRepsInReserve);

        return WeightGrid.Round(loadKg, anchorKg, settings.WeightStepKg);
    }

    private static decimal? ReducedWeight(
        ProgressionSettings settings,
        RollingEstimate estimate,
        decimal lastWeightKg,
        ProgressionRules rules)
    {
        var stepKg = settings.WeightStepKg;
        if (stepKg > lastWeightKg * rules.MaximumSingleStepDropFraction)
        {
            return null;
        }

        var limitKg = Math.Min(
            lastWeightKg - stepKg,
            Math.Max(lastWeightKg - stepKg * rules.MaximumStepsDown, lastWeightKg * (1 - rules.MaximumLoadDropFraction)));
        var lowestKg = WeightGrid.Ceiling(limitKg, lastWeightKg, stepKg);
        var reducedKg = Math.Max(FittedWeight(settings, estimate, lastWeightKg), lowestKg);

        return reducedKg > 0 && reducedKg < lastWeightKg ? reducedKg : null;
    }

    private static ProgressionTarget Target(
        decimal weightKg,
        int reps,
        ProgressionReason reason,
        ProgressionExposure last,
        IReadOnlyList<TargetReasonDetail> details) =>
        new(Math.Min(weightKg, SetLimits.MaximumWeightKg), Math.Min(reps, SetLimits.MaximumReps), reason, last.WeightKg, last.Sets.Select(set => set.Reps).ToList(), details);
}
