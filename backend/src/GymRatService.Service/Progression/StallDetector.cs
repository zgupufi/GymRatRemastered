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
        var trendline = WithoutRecoveredDips(comparable, settings);

        if (trendline.Count < settings.MinimumComparableExposures)
        {
            return new StallAssessment(StallTrend.NotEnoughData, comparable, []);
        }

        if (HasRepeatedHighEffortDeclines(trendline, settings))
        {
            return new StallAssessment(StallTrend.Stalled, comparable, [StallEvidence.RepeatedHighEffortDeclines]);
        }

        var flatRun = FlatRun(trendline, settings);
        var isFlat = flatRun is not null;

        if (flatRun is not null && HasEnoughEffortData(flatRun, settings))
        {
            return new StallAssessment(StallTrend.Stalled, comparable, [StallEvidence.NoMeaningfulImprovement]);
        }

        IReadOnlyList<StallEvidence> evidence = isFlat
            ? [StallEvidence.NoMeaningfulImprovement, StallEvidence.NotEnoughEffortData]
            : [];

        if (IsBelowBaseline(trendline, trendline.Count - 1, trendline.Count - 1, settings))
        {
            return new StallAssessment(StallTrend.Declining, comparable, evidence);
        }

        var window = trendline.TakeLast(settings.FlatExposures).ToList();
        var isImproving = HasImprovement(window, settings) || IsBetterThanPrevious(window, settings);

        return new StallAssessment(isImproving ? StallTrend.Progressing : StallTrend.Flat, comparable, evidence);
    }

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

    private static List<TrendExposure> WithoutRecoveredDips(IReadOnlyList<TrendExposure> exposures, StallDetectionSettings settings)
    {
        var kept = new List<TrendExposure>(exposures.Count);

        for (var index = 0; index < exposures.Count; index++)
        {
            var exposure = exposures[index];
            var isRecoveredDip = IsBelow(exposure, kept, settings)
                && exposures
                    .Skip(index + 1)
                    .Any(later => Compare(exposure, later, settings) == ExposureChange.Better && !IsBelow(later, kept, settings));

            if (!isRecoveredDip)
            {
                kept.Add(exposure);
            }
        }

        return kept;
    }

    private static bool IsBelow(TrendExposure exposure, IReadOnlyList<TrendExposure> earlier, StallDetectionSettings settings) =>
        earlier.Count > 0
        && earlier
            .TakeLast(settings.DeclineBaselineExposures)
            .All(baseline => Compare(baseline, exposure, settings) == ExposureChange.Worse);

    private static ExposureChange Compare(TrendExposure earlier, TrendExposure later, StallDetectionSettings settings)
    {
        var usesEffort = earlier.TypicalRepsInReserve is not null && later.TypicalRepsInReserve is not null;
        var earlierReps = earlier.TypicalReps + (usesEffort ? earlier.TypicalRepsInReserve.GetValueOrDefault() : 0);
        var laterReps = later.TypicalReps + (usesEffort ? later.TypicalRepsInReserve.GetValueOrDefault() : 0);

        if (later.WeightKg == earlier.WeightKg)
        {
            return CompareAtSameLoad(earlier, later, laterReps - earlierReps, settings);
        }

        if (Math.Abs(later.TypicalReps - earlier.TypicalReps) > settings.MaximumComparableRepDifference)
        {
            return ExposureChange.Same;
        }

        var earlierStrengthKg = OneRepMaxFormula.Estimate(earlier.WeightKg, earlierReps);
        var laterStrengthKg = OneRepMaxFormula.Estimate(later.WeightKg, laterReps);
        var isStronger = laterStrengthKg >= earlierStrengthKg * (1 + settings.MeaningfulStrengthChangeFraction);

        if (later.WeightKg > earlier.WeightKg)
        {
            return isStronger || laterReps >= earlierReps ? ExposureChange.Better : ExposureChange.Same;
        }

        if (isStronger)
        {
            return ExposureChange.Better;
        }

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

    private static bool HasRepeatedHighEffortDeclines(IReadOnlyList<TrendExposure> exposures, StallDetectionSettings settings)
    {
        var firstDeclineIndex = exposures.Count - settings.RepeatedDeclineCount;

        return firstDeclineIndex > 0
            && Enumerable.Range(firstDeclineIndex, settings.RepeatedDeclineCount).All(index =>
                IsHighEffort(exposures[index], settings)
                && IsBelowBaseline(exposures, index, firstDeclineIndex, settings)
                && (index == firstDeclineIndex || Compare(exposures[index - 1], exposures[index], settings) != ExposureChange.Better));
    }

    private static bool IsHighEffort(TrendExposure exposure, StallDetectionSettings settings) =>
        exposure.TypicalRepsInReserve <= settings.HighEffortRepsInReserve;

    private static List<TrendExposure>? FlatRun(IReadOnlyList<TrendExposure> comparable, StallDetectionSettings settings)
    {
        var latestWeightKg = comparable[^1].WeightKg;
        var run = comparable
            .Reverse()
            .TakeWhile(exposure => exposure.WeightKg <= latestWeightKg)
            .Take(settings.FlatExposures)
            .Reverse()
            .ToList();

        return run.Count == settings.FlatExposures
            && !HasImprovement(run, settings)
            && !IsBetterThanPrevious(run, settings)
            && !IsFirstDrop(run, settings)
                ? run
                : null;
    }

    private static bool IsFirstDrop(IReadOnlyList<TrendExposure> run, StallDetectionSettings settings) =>
        IsBelowBaseline(run, run.Count - 1, run.Count - 1, settings)
        && !IsBelowBaseline(run, run.Count - 2, run.Count - 2, settings);

    private static bool IsBetterThanPrevious(IReadOnlyList<TrendExposure> exposures, StallDetectionSettings settings) =>
        Compare(exposures[^2], exposures[^1], settings) == ExposureChange.Better;

    private static bool HasImprovement(IReadOnlyList<TrendExposure> exposures, StallDetectionSettings settings) =>
        exposures.Skip(1).Any(exposure => Compare(exposures[0], exposure, settings) == ExposureChange.Better);

    private static bool HasEnoughEffortData(IReadOnlyList<TrendExposure> run, StallDetectionSettings settings) =>
        IsInformative(run[^1], settings)
        && run.Count(exposure => IsInformative(exposure, settings)) >= settings.MinimumFlatExposuresWithEffort;

    private static bool IsInformative(TrendExposure exposure, StallDetectionSettings settings) =>
        exposure.TypicalRepsInReserve <= settings.MaximumInformativeRepsInReserve;
}
