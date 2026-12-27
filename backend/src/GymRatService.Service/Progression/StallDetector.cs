namespace GymRatService.Service.Progression;

public static class StallDetector
{
    public static StallAssessment Detect(IReadOnlyList<TrendExposure> exposuresOldestFirst, StallDetectionSettings settings)
    {
        if (exposuresOldestFirst.Count == 0)
        {
            return new StallAssessment(StallTrend.NotEnoughData, [], []);
        }

        var latest = exposuresOldestFirst[^1];
        var comparable = exposuresOldestFirst.Where(exposure => IsComparable(exposure, latest, settings)).ToList();

        if (comparable.Count < settings.MinimumComparableExposures)
        {
            return new StallAssessment(StallTrend.NotEnoughData, comparable, []);
        }

        if (HasRepeatedHighEffortDeclines(comparable, settings))
        {
            return new StallAssessment(StallTrend.Stalled, comparable, [StallEvidence.RepeatedHighEffortDeclines]);
        }

        var hasRecentBest = HasRecentBest(comparable, settings);
        var flatRun = FlatRun(comparable, hasRecentBest, settings);
        var hasEffortData = flatRun is not null && HasEnoughEffortData(flatRun, settings);

        if (hasEffortData && WasStalledBefore(exposuresOldestFirst, settings))
        {
            return new StallAssessment(StallTrend.Stalled, comparable, [StallEvidence.NoMeaningfulImprovement]);
        }

        List<StallEvidence> evidence = [];

        if (flatRun is not null)
        {
            evidence.Add(StallEvidence.NoMeaningfulImprovement);

            if (!hasEffortData)
            {
                evidence.Add(StallEvidence.NotEnoughEffortData);
            }
        }

        if (IsBelowBaseline(comparable, comparable.Count - 1, comparable.Count - 1, settings))
        {
            return new StallAssessment(StallTrend.Declining, comparable, evidence);
        }

        var isImproving = hasRecentBest || IsBetterThanPrevious(comparable, comparable.Count - 1, settings);

        return new StallAssessment(isImproving ? StallTrend.Progressing : StallTrend.Flat, comparable, evidence);
    }

    public static bool IsBetterThanAnyRecent(
        IReadOnlyList<TrendExposure> exposuresOldestFirst,
        int lookback,
        StallDetectionSettings settings)
    {
        if (exposuresOldestFirst.Count == 0)
        {
            return false;
        }

        var latest = exposuresOldestFirst[^1];

        return exposuresOldestFirst
            .SkipLast(1)
            .Where(exposure => IsComparable(exposure, latest, settings))
            .TakeLast(lookback)
            .Any(earlier => Compare(earlier, latest, settings) == ExposureChange.Better);
    }

    public static bool BeatsAll(
        IReadOnlyList<TrendExposure> earlierExposures,
        TrendExposure exposure,
        StallDetectionSettings settings) =>
        earlierExposures.All(earlier => Compare(earlier, exposure, settings) == ExposureChange.Better
            || IsStrongerAtALighterLoad(earlier, exposure, settings));

    public static bool HasRepeatedDeclines(IReadOnlyList<TrendExposure> exposuresOldestFirst, StallDetectionSettings settings)
    {
        if (exposuresOldestFirst.Count == 0)
        {
            return false;
        }

        var latest = exposuresOldestFirst[^1];
        var comparable = exposuresOldestFirst.Where(exposure => IsComparable(exposure, latest, settings)).ToList();

        return comparable.Count >= settings.MinimumComparableExposures && EndsInRepeatedDeclines(comparable, _ => true, settings);
    }

    public static bool IsClimbing(IReadOnlyList<TrendExposure> exposuresOldestFirst, StallDetectionSettings settings) =>
        exposuresOldestFirst.Count > settings.ConsecutiveRisesToClimb
        && Enumerable.Range(exposuresOldestFirst.Count - settings.ConsecutiveRisesToClimb, settings.ConsecutiveRisesToClimb)
            .All(index => IsBetterThanPrevious(exposuresOldestFirst, index, settings));

    private static bool WasStalledBefore(IReadOnlyList<TrendExposure> exposures, StallDetectionSettings settings)
    {
        var baseSettings = settings with { EarlierStalledReadingsForAFlatRun = 0 };

        return Enumerable.Range(1, settings.EarlierStalledReadingsForAFlatRun)
            .All(sessionsBack => IsStalledOrFlatWithoutEffort(Detect(exposures.SkipLast(sessionsBack).ToList(), baseSettings)));
    }

    private static bool IsStalledOrFlatWithoutEffort(StallAssessment assessment) =>
        assessment.Trend == StallTrend.Stalled || assessment.Evidence.Contains(StallEvidence.NotEnoughEffortData);

    private static bool IsComparable(TrendExposure exposure, TrendExposure latest, StallDetectionSettings settings)
    {
        if ((exposure.WeightKg == 0) != (latest.WeightKg == 0))
        {
            return false;
        }

        if (exposure.TypicalRepsInReserve is { } reserve
            && latest.TypicalRepsInReserve is { } latestReserve
            && Math.Abs(reserve - latestReserve) > settings.MaximumComparableRepsInReserveDifference)
        {
            return false;
        }

        return exposure.WeightKg == latest.WeightKg
            || Math.Abs(exposure.TypicalReps - latest.TypicalReps) <= settings.MaximumComparableRepDifference;
    }

    private static bool IsBelow(TrendExposure exposure, IReadOnlyList<TrendExposure> earlier, StallDetectionSettings settings) =>
        earlier.Count > 0
        && earlier
            .TakeLast(settings.DeclineBaselineExposures)
            .All(baseline => Compare(baseline, exposure, settings) == ExposureChange.Worse);

    private static (int Earlier, int Later) RepsToCompare(TrendExposure earlier, TrendExposure later)
    {
        var usesEffort = earlier.TypicalRepsInReserve is not null && later.TypicalRepsInReserve is not null;

        return (
            earlier.TypicalReps + (usesEffort ? earlier.TypicalRepsInReserve.GetValueOrDefault() : 0),
            later.TypicalReps + (usesEffort ? later.TypicalRepsInReserve.GetValueOrDefault() : 0));
    }

    private static bool IsStrongerAtALighterLoad(TrendExposure earlier, TrendExposure later, StallDetectionSettings settings)
    {
        if (later.WeightKg <= 0 || later.WeightKg >= earlier.WeightKg)
        {
            return false;
        }

        var (earlierReps, laterReps) = RepsToCompare(earlier, later);

        return OneRepMaxFormula.Estimate(later.WeightKg, laterReps)
            >= OneRepMaxFormula.Estimate(earlier.WeightKg, earlierReps) * (1 + settings.MeaningfulStrengthChangeFraction);
    }

    private static ExposureChange Compare(TrendExposure earlier, TrendExposure later, StallDetectionSettings settings)
    {
        var (earlierReps, laterReps) = RepsToCompare(earlier, later);

        if (later.WeightKg == earlier.WeightKg)
        {
            return CompareAtSameLoad(earlier, later, laterReps - earlierReps, settings);
        }

        if (later.WeightKg > earlier.WeightKg)
        {
            return ExposureChange.Better;
        }

        if (Math.Abs(later.TypicalReps - earlier.TypicalReps) > settings.MaximumComparableRepDifference)
        {
            return ExposureChange.Same;
        }

        if (IsStrongerAtALighterLoad(earlier, later, settings))
        {
            return ExposureChange.Better;
        }

        var earlierStrengthKg = OneRepMaxFormula.Estimate(earlier.WeightKg, earlierReps);
        var laterStrengthKg = OneRepMaxFormula.Estimate(later.WeightKg, laterReps);

        var isWeaker = laterStrengthKg <= earlierStrengthKg * (1 - settings.MeaningfulStrengthChangeFraction);

        return isWeaker || laterReps <= earlierReps ? ExposureChange.Worse : ExposureChange.Same;
    }

    private static ExposureChange CompareAtSameLoad(
        TrendExposure earlier,
        TrendExposure later,
        int repChange,
        StallDetectionSettings settings)
    {
        if (repChange >= settings.MinimumRepChange)
        {
            return ExposureChange.Better;
        }

        if (repChange <= -settings.MinimumRepChange)
        {
            return ExposureChange.Worse;
        }

        var hasMoreTotalReps = later.TypicalRepsInReserve == earlier.TypicalRepsInReserve
            && later.SetCount == earlier.SetCount
            && later.TotalReps - earlier.TotalReps >= settings.MinimumRepChange;

        return hasMoreTotalReps ? ExposureChange.Better : ExposureChange.Same;
    }

    private static bool IsBelowBaseline(
        IReadOnlyList<TrendExposure> exposures,
        int index,
        int firstDeclineIndex,
        StallDetectionSettings settings) =>
        IsBelow(exposures[index], exposures.Take(firstDeclineIndex).ToList(), settings);

    private static bool HasRepeatedHighEffortDeclines(IReadOnlyList<TrendExposure> exposures, StallDetectionSettings settings) =>
        EndsInRepeatedDeclines(exposures, exposure => IsHighEffort(exposure, settings), settings);

    private static bool EndsInRepeatedDeclines(
        IReadOnlyList<TrendExposure> exposures,
        Func<TrendExposure, bool> counts,
        StallDetectionSettings settings)
    {
        var firstDeclineIndex = exposures.Count - settings.RepeatedDeclineCount;

        return firstDeclineIndex > 0
            && Enumerable.Range(firstDeclineIndex, settings.RepeatedDeclineCount).All(index =>
                counts(exposures[index])
                && IsBelowBaseline(exposures, index, firstDeclineIndex, settings)
                && (index == firstDeclineIndex || Compare(exposures[index - 1], exposures[index], settings) != ExposureChange.Better))
            && IsMeaningfulDecline(exposures, firstDeclineIndex, settings);
    }

    private static bool IsMeaningfulDecline(IReadOnlyList<TrendExposure> exposures, int firstDeclineIndex, StallDetectionSettings settings)
    {
        var last = exposures[^1];

        return Compare(exposures[firstDeclineIndex], last, settings) == ExposureChange.Worse
            || exposures
                .Take(firstDeclineIndex)
                .TakeLast(settings.DeclineBaselineExposures)
                .All(baseline => IsMeaningfullyBelow(baseline, last, settings));
    }

    private static bool IsMeaningfullyBelow(TrendExposure earlier, TrendExposure later, StallDetectionSettings settings)
    {
        var (earlierReps, laterReps) = RepsToCompare(earlier, later);

        if (later.WeightKg <= 0 || earlier.WeightKg <= 0)
        {
            return earlierReps - laterReps >= settings.MeaningfulDeclineRepsWithoutWeight;
        }

        return OneRepMaxFormula.Estimate(later.WeightKg, laterReps)
            <= OneRepMaxFormula.Estimate(earlier.WeightKg, earlierReps) * (1 - settings.MeaningfulDeclineFraction);
    }

    private static bool IsHighEffort(TrendExposure exposure, StallDetectionSettings settings) =>
        exposure.TypicalRepsInReserve <= settings.HighEffortRepsInReserve;

    private static bool HasRecentBest(IReadOnlyList<TrendExposure> exposures, StallDetectionSettings settings)
    {
        var recent = settings.FlatExposures - 1;

        return Enumerable.Range(0, exposures.Count)
            .TakeLast(recent)
            .Any(index => IsNewBest(exposures, index, settings));
    }

    private static bool IsNewBest(IReadOnlyList<TrendExposure> exposures, int index, StallDetectionSettings settings) =>
        index > 0
        && exposures
            .Take(index)
            .TakeLast(settings.NewBestLookbackExposures)
            .All(earlier => Compare(earlier, exposures[index], settings) == ExposureChange.Better);

    private static List<TrendExposure>? FlatRun(
        IReadOnlyList<TrendExposure> exposures,
        bool hasRecentBest,
        StallDetectionSettings settings)
    {
        var latestWeightKg = exposures[^1].WeightKg;
        var sinceHeavierLoad = exposures.Reverse().TakeWhile(exposure => exposure.WeightKg <= latestWeightKg).Count();

        return exposures.Count >= settings.FlatExposures
            && !hasRecentBest
            && sinceHeavierLoad >= settings.MinimumExposuresSinceHeavierLoad
            && !IsClimbing(exposures, settings)
            && !IsFirstDrop(exposures, settings)
                ? exposures.TakeLast(settings.FlatExposures).ToList()
                : null;
    }

    private static bool IsFirstDrop(IReadOnlyList<TrendExposure> exposures, StallDetectionSettings settings) =>
        IsBelowBaseline(exposures, exposures.Count - 1, exposures.Count - 1, settings)
        && !IsBelowBaseline(exposures, exposures.Count - 2, exposures.Count - 2, settings);

    private static bool IsBetterThanPrevious(IReadOnlyList<TrendExposure> exposures, int index, StallDetectionSettings settings) =>
        Compare(exposures[index - 1], exposures[index], settings) == ExposureChange.Better;

    private static bool HasEnoughEffortData(IReadOnlyList<TrendExposure> run, StallDetectionSettings settings) =>
        IsInformative(run[^1], settings)
        && run.Count(exposure => IsInformative(exposure, settings)) >= settings.MinimumFlatExposuresWithEffort;

    private static bool IsInformative(TrendExposure exposure, StallDetectionSettings settings) =>
        exposure.TypicalRepsInReserve <= settings.MaximumInformativeRepsInReserve;
}
