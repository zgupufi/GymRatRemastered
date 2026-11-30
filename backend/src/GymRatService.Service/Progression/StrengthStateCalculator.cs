namespace GymRatService.Service.Progression;

public static class StrengthStateCalculator
{
    public static StrengthState Calculate(IReadOnlyList<ExerciseSession> sessions, StrengthStateSettings settings)
    {
        var newestFirst = sessions
            .Where(session => session.SetsInPerformedOrder.Count > 0)
            .OrderByDescending(session => session.StartedAt)
            .Take(settings.SessionWindow)
            .Select(session => Point(session, settings))
            .ToList();

        var maximumEffortSets = newestFirst.Sum(point => point.MaximumEffortSetCount);
        var pointsOldestFirst = Enumerable.Reverse(newestFirst).ToList();
        var estimable = newestFirst.Where(point => point.RepsAndLoad is not null).ToList();

        if (estimable.Count == 0)
        {
            return new StrengthState(null, StrengthConfidence.Low, [StrengthConfidenceReason.NoEstimate], pointsOldestFirst, newestFirst.Count, maximumEffortSets);
        }

        var basis = estimable.Take(settings.RecentSessionsForRirBasis).Any(point => point.RirAdjusted is not null)
            ? StrengthEstimateBasis.RirAdjusted
            : StrengthEstimateBasis.RepsAndLoad;

        var (rolling, isInconsistent) = Roll(newestFirst, basis, settings);
        var reasons = Reasons(estimable, rolling, basis, isInconsistent, settings);

        return new StrengthState(
            new RollingEstimate(rolling.ValueKg, basis, rolling.IsLowerBound),
            Confidence(reasons),
            reasons,
            pointsOldestFirst,
            newestFirst.Count,
            maximumEffortSets);
    }

    private static SessionStrengthPoint Point(ExerciseSession session, StrengthStateSettings settings)
    {
        var topSets = TopSets(SetScorer.Score(session.SetsInPerformedOrder, settings.SetScoring), settings);

        return new SessionStrengthPoint(
            session.StartedAt,
            topSets,
            Summarise(topSets.Where(set => set.Estimate is { IsLowConfidence: false }).Select(set => RirAdjustedValue(set, settings))),
            Summarise(topSets.Where(set => set.Set is { WeightKg: > 0, Reps: > 0 }).Select(set => RepsAndLoadValue(set, settings))),
            session.SetsInPerformedOrder.Count(set => set.RepsInReserve == settings.SetScoring.MinimumRepsInReserve));
    }

    private static List<ScoredSet> TopSets(IReadOnlyList<ScoredSet> scored, StrengthStateSettings settings)
    {
        var workingSets = scored.Where(set => set.Set.Reps >= settings.SetScoring.MinimumBackOffReferenceReps).ToList();
        var referenceKg = (workingSets.Count > 0 ? workingSets : scored).Max(set => set.Set.WeightKg);
        var thresholdKg = referenceKg * (1 - settings.SetScoring.BackOffLoadDropFraction);

        return scored.Where(set => referenceKg == 0 || set.Set.WeightKg > thresholdKg).ToList();
    }

    private static Value RirAdjustedValue(ScoredSet set, StrengthStateSettings settings) => new(
        set.Estimate?.ValueKg ?? 0,
        set.Estimate?.Kind == SetEstimateKind.RirAdjustedLowerBound,
        QualityWeight(set.Quality, settings),
        set.Quality == SetQuality.High);

    private static Value RepsAndLoadValue(ScoredSet set, StrengthStateSettings settings) => new(
        OneRepMaxFormula.Estimate(set.Set.WeightKg, set.Set.Reps),
        false,
        QualityWeight(set.Quality, settings),
        set.Quality == SetQuality.High);

    private static decimal QualityWeight(SetQuality quality, StrengthStateSettings settings) => quality switch
    {
        SetQuality.High => settings.HighQualityWeight,
        SetQuality.Medium => settings.MediumQualityWeight,
        _ => settings.LowQualityWeight,
    };

    private static SessionEstimate? Summarise(IEnumerable<Value> values)
    {
        var all = values.ToList();

        if (all.Count == 0)
        {
            return null;
        }

        var combined = Combine(all);

        return new SessionEstimate(
            combined.ValueKg,
            combined.IsLowerBound,
            combined.Used.Average(value => value.Weight),
            combined.Used.Any(value => value.IsHighQuality));
    }

    private static Combined Combine(IReadOnlyList<Value> values)
    {
        var exact = values.Where(value => !value.IsLowerBound).ToList();

        if (exact.Count == 0)
        {
            return new Combined(WeightedMean(values), true, values);
        }

        var exactMean = WeightedMean(exact);
        var used = values.Where(value => !value.IsLowerBound || value.Kg > exactMean).ToList();

        return new Combined(WeightedMean(used), false, used);
    }

    private static decimal WeightedMean(IReadOnlyList<Value> values) =>
        values.Sum(value => value.Kg * value.Weight) / values.Sum(value => value.Weight);

    private static (Combined Rolling, bool IsInconsistent) Roll(
        IReadOnlyList<SessionStrengthPoint> newestFirst,
        StrengthEstimateBasis basis,
        StrengthStateSettings settings)
    {
        var values = new List<Value>();
        var recencyWeight = 1m;

        foreach (var point in newestFirst)
        {
            var estimate = basis == StrengthEstimateBasis.RirAdjusted ? point.RirAdjusted : point.RepsAndLoad;

            if (estimate is not null)
            {
                values.Add(new Value(estimate.ValueKg, estimate.IsLowerBound, recencyWeight * estimate.QualityWeight, estimate.HasHighQualitySet));
            }

            recencyWeight *= settings.RecencyDecay;
        }

        if (values.Count < settings.MinimumSessionsForOutlierLimit)
        {
            return (Combine(values), false);
        }

        var median = WeightedMedian(values);
        var lowestKg = median * (1 - settings.OutlierBandFraction);
        var highestKg = median * (1 + settings.OutlierBandFraction);
        var isInconsistent = values.Any(value => value.Kg > highestKg || (!value.IsLowerBound && value.Kg < lowestKg));
        var limited = values.Select(value => value with { Kg = Math.Clamp(value.Kg, lowestKg, highestKg) }).ToList();

        return (Combine(limited), isInconsistent);
    }

    private static decimal WeightedMedian(IReadOnlyList<Value> values)
    {
        var halfWeight = values.Sum(value => value.Weight) / 2;
        var cumulativeWeight = 0m;
        var ordered = values.OrderBy(value => value.Kg).ToList();

        foreach (var value in ordered)
        {
            cumulativeWeight += value.Weight;

            if (cumulativeWeight >= halfWeight)
            {
                return value.Kg;
            }
        }

        return ordered[^1].Kg;
    }

    private static List<StrengthConfidenceReason> Reasons(
        IReadOnlyList<SessionStrengthPoint> estimable,
        Combined rolling,
        StrengthEstimateBasis basis,
        bool isInconsistent,
        StrengthStateSettings settings)
    {
        var reasons = new List<StrengthConfidenceReason>();
        var sessionCount = rolling.Used.Count;
        var isRirAdjusted = basis == StrengthEstimateBasis.RirAdjusted;

        if (sessionCount < settings.MinimumSessionsForMediumConfidence)
        {
            reasons.Add(StrengthConfidenceReason.FewSessions);
        }

        if (!isRirAdjusted)
        {
            reasons.Add(StrengthConfidenceReason.NoEffortData);
        }

        if (sessionCount >= settings.MinimumSessionsForMediumConfidence && sessionCount < settings.MinimumSessionsForHighConfidence)
        {
            reasons.Add(StrengthConfidenceReason.LimitedSessions);
        }

        if (isRirAdjusted && estimable.Count(point => point.RirAdjusted is not null) < estimable.Count * settings.MinimumEffortSessionShare)
        {
            reasons.Add(StrengthConfidenceReason.SparseEffortData);
        }

        if (rolling.IsLowerBound)
        {
            reasons.Add(StrengthConfidenceReason.LowerBoundOnly);
        }

        if (isRirAdjusted && !rolling.Used.Any(value => value.IsHighQuality))
        {
            reasons.Add(StrengthConfidenceReason.NoHighQualitySets);
        }

        if (isInconsistent)
        {
            reasons.Add(StrengthConfidenceReason.InconsistentSessions);
        }

        return reasons;
    }

    private static StrengthConfidence Confidence(IReadOnlyList<StrengthConfidenceReason> reasons)
    {
        if (reasons.Contains(StrengthConfidenceReason.FewSessions) || reasons.Contains(StrengthConfidenceReason.NoEffortData))
        {
            return StrengthConfidence.Low;
        }

        return reasons.Count > 0 ? StrengthConfidence.Medium : StrengthConfidence.High;
    }

    private sealed record Value(decimal Kg, bool IsLowerBound, decimal Weight, bool IsHighQuality);

    private sealed record Combined(decimal ValueKg, bool IsLowerBound, IReadOnlyList<Value> Used);
}
