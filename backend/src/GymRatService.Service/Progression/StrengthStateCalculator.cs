using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class StrengthStateCalculator
{
    public static StrengthState Calculate(
        IReadOnlyList<ExerciseSession> sessions,
        StrengthStateSettings settings,
        DateTimeOffset? trendRestartsAt = null)
    {
        var ordered = sessions
            .Where(session => session.SetsInPerformedOrder.Count > 0)
            .OrderByDescending(session => session.StartedAt)
            .ToList();
        var newestFirst = ordered
            .Take(settings.SessionWindow)
            .Select(session => Point(session, settings))
            .ToList();
        trendRestartsAt = LaterOf(trendRestartsAt, LastBreakEndedAt(ordered, settings));
        var trendWindow = TrendWindow(ordered, newestFirst, settings);
        var served = Enumerable.Reverse(ordered).Select(session => new ServedSession(session.StartedAt, session.ServedReason)).ToList();

        var maximumEffortSets = newestFirst.Sum(point => point.MaximumEffortSetCount);
        var pointsOldestFirst = Enumerable.Reverse(newestFirst).ToList();
        var estimable = newestFirst.Where(point => point.RepsAndLoad is not null).ToList();

        if (estimable.Count == 0)
        {
            return new StrengthState(null, StrengthConfidence.Low, [StrengthConfidenceReason.NoEstimate], pointsOldestFirst, newestFirst.Count, maximumEffortSets, trendRestartsAt, trendWindow, served, ordered.FirstOrDefault()?.StartedAt);
        }

        var (basis, rolling, isInconsistent) = SelectRolling(newestFirst, estimable, settings);
        var reasons = Reasons(estimable, rolling, basis, isInconsistent, settings);

        return new StrengthState(
            new RollingEstimate(rolling.ValueKg, basis, rolling.IsLowerBound),
            Confidence(reasons),
            reasons,
            pointsOldestFirst,
            newestFirst.Count,
            maximumEffortSets,
            trendRestartsAt,
            trendWindow,
            served,
            ordered.FirstOrDefault()?.StartedAt);
    }

    private static DateTimeOffset? LaterOf(DateTimeOffset? first, DateTimeOffset? second) =>
        first is null ? second : second is null ? first : first > second ? first : second;

    private static DateTimeOffset? LastBreakEndedAt(IReadOnlyList<ExerciseSession> orderedNewestFirst, StrengthStateSettings settings)
    {
        for (var index = 0; index < orderedNewestFirst.Count - 1; index++)
        {
            if ((orderedNewestFirst[index].StartedAt - orderedNewestFirst[index + 1].StartedAt).TotalDays >= settings.BreakDaysRestartingTheTrend)
            {
                return orderedNewestFirst[index].StartedAt;
            }
        }

        return null;
    }

    private static List<SessionStrengthPoint>? TrendWindow(
        IReadOnlyList<ExerciseSession> orderedNewestFirst,
        IReadOnlyList<SessionStrengthPoint> newestFirst,
        StrengthStateSettings settings)
    {
        if (orderedNewestFirst.Count <= settings.SessionWindow || !orderedNewestFirst.Any(session => ReliefReasons.Contains(session.ServedReason)))
        {
            return null;
        }

        var window = new List<SessionStrengthPoint>();
        var normalSessions = 0;

        for (var index = 0; index < orderedNewestFirst.Count && normalSessions < settings.SessionWindow; index++)
        {
            var point = index < newestFirst.Count ? newestFirst[index] : Point(orderedNewestFirst[index], settings);
            window.Add(point);
            normalSessions += point.IsRelief ? 0 : 1;
        }

        window.Reverse();

        return window;
    }

    private static SessionStrengthPoint Point(ExerciseSession session, StrengthStateSettings settings)
    {
        var scored = SetScorer.Score(PlausibleSets(session.SetsInPerformedOrder, settings), settings.SetScoring);
        var topSets = TopSets(scored, settings);

        return new SessionStrengthPoint(
            session.StartedAt,
            scored,
            topSets,
            Summarise(topSets.Where(set => set.Estimate is { IsLowConfidence: false }).Select(set => RirAdjustedValue(set, settings))),
            Summarise(topSets.Where(set => set.Set is { WeightKg: > 0, Reps: > 0 }).Select(set => RepsAndLoadValue(set, settings))),
            session.SetsInPerformedOrder.Count(set => set.RepsInReserve == settings.MaximumEffortRepsInReserve),
            session.ServedReason,
            session.PlannedRepsMin);
    }

    public static IReadOnlyList<LoggedSet> PlausibleSets(IReadOnlyList<LoggedSet> sets, StrengthStateSettings settings) =>
        sets.Where(set =>
        {
            var others = sets.Where(other => other.WeightKg > 0 && other.WeightKg != set.WeightKg).ToList();

            return others.Count < settings.MinimumOtherSetsToRejectALoad
                || sets.Count(other => other.WeightKg == set.WeightKg) > 1
                || set.WeightKg <= others.Max(other => other.WeightKg) * settings.ImplausibleLoadRatio;
        }).ToList();

    private static List<ScoredSet> TopSets(IReadOnlyList<ScoredSet> scored, StrengthStateSettings settings)
    {
        var workingSets = scored.Where(set => set.Set.Reps >= settings.SetScoring.MinimumBackOffReferenceReps).ToList();
        var heaviestKg = scored.Max(set => set.Set.WeightKg);
        var heaviestWorkingKg = workingSets.Count > 0 ? workingSets.Max(set => set.Set.WeightKg) : 0;
        var referenceKg = workingSets.Count > 0 && heaviestWorkingKg >= heaviestKg * settings.MinimumWorkingLoadFraction
            ? heaviestWorkingKg
            : heaviestKg;
        var thresholdKg = referenceKg * (1 - settings.SetScoring.BackOffLoadDropFraction);

        return scored.Where(set => referenceKg == 0 || set.Set.WeightKg > thresholdKg).ToList();
    }

    private static WeightedEstimate RirAdjustedValue(ScoredSet set, StrengthStateSettings settings) => new(
        set.Estimate?.ValueKg ?? 0,
        set.Estimate?.Kind == SetEstimateKind.RirAdjustedLowerBound,
        QualityWeight(set.Quality, settings),
        set.Quality == SetQuality.High);

    private static WeightedEstimate RepsAndLoadValue(ScoredSet set, StrengthStateSettings settings) => new(
        OneRepMaxFormula.Estimate(set.Set.WeightKg, set.Set.Reps),
        set.Estimate?.Kind == SetEstimateKind.RirAdjustedLowerBound,
        QualityWeight(set.Quality, settings),
        set.Quality == SetQuality.High);

    private static decimal QualityWeight(SetQuality quality, StrengthStateSettings settings) => quality switch
    {
        SetQuality.High => settings.HighQualityWeight,
        SetQuality.Medium => settings.MediumQualityWeight,
        _ => settings.LowQualityWeight,
    };

    private static SessionEstimate? Summarise(IEnumerable<WeightedEstimate> values)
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

    private static CombinedEstimate Combine(IReadOnlyList<WeightedEstimate> values)
    {
        var exact = values.Where(value => !value.IsLowerBound).ToList();

        if (exact.Count == 0)
        {
            return new CombinedEstimate(WeightedMean(values), true, values);
        }

        var exactMean = WeightedMean(exact);
        var used = values.Where(value => !value.IsLowerBound || value.Kg > exactMean).ToList();

        return new CombinedEstimate(WeightedMean(used), false, used);
    }

    private static decimal WeightedMean(IReadOnlyList<WeightedEstimate> values) =>
        values.Sum(value => value.Kg * value.Weight) / values.Sum(value => value.Weight);

    private static (StrengthEstimateBasis Basis, CombinedEstimate Rolling, bool IsInconsistent) SelectRolling(
        IReadOnlyList<SessionStrengthPoint> newestFirst,
        IReadOnlyList<SessionStrengthPoint> estimable,
        StrengthStateSettings settings)
    {
        var repsAndLoad = Roll(newestFirst, StrengthEstimateBasis.RepsAndLoad, settings);

        if (estimable.Take(settings.RecentSessionsForRirBasis).Any(point => point.RirAdjusted is not null))
        {
            var rirAdjusted = Roll(newestFirst, StrengthEstimateBasis.RirAdjusted, settings);

            if (!rirAdjusted.Rolling.IsLowerBound || rirAdjusted.Rolling.ValueKg >= repsAndLoad.Rolling.ValueKg)
            {
                return (StrengthEstimateBasis.RirAdjusted, rirAdjusted.Rolling, rirAdjusted.IsInconsistent);
            }
        }

        return (StrengthEstimateBasis.RepsAndLoad, repsAndLoad.Rolling, repsAndLoad.IsInconsistent);
    }

    private static (CombinedEstimate Rolling, bool IsInconsistent) Roll(
        IReadOnlyList<SessionStrengthPoint> newestFirst,
        StrengthEstimateBasis basis,
        StrengthStateSettings settings)
    {
        var values = new List<WeightedEstimate>();
        var recencyWeight = 1m;

        foreach (var point in newestFirst)
        {
            var estimate = basis == StrengthEstimateBasis.RirAdjusted ? point.RirAdjusted : point.RepsAndLoad;

            if (estimate is not null)
            {
                values.Add(new WeightedEstimate(estimate.ValueKg, estimate.IsLowerBound, recencyWeight * estimate.QualityWeight, estimate.HasHighQualitySet));
            }

            recencyWeight *= settings.RecencyDecay;
        }

        var counted = Combine(values);

        if (counted.Used.Count < settings.MinimumSessionsForOutlierLimit)
        {
            return (counted, false);
        }

        var median = WeightedMedian(counted.Used);
        var lowestKg = median * (1 - settings.OutlierBandFraction);
        var highestKg = median * (1 + settings.OutlierBandFraction);
        var isInconsistent = counted.Used.Any(value => value.Kg > highestKg || (!value.IsLowerBound && value.Kg < lowestKg));
        var limited = counted.Used.Select(value => value with { Kg = Math.Clamp(value.Kg, lowestKg, highestKg) }).ToList();

        return (new CombinedEstimate(WeightedMean(limited), counted.IsLowerBound, limited), isInconsistent);
    }

    private static decimal WeightedMedian(IReadOnlyList<WeightedEstimate> values)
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
        CombinedEstimate rolling,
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
            reasons.Add(StrengthConfidenceReason.EffortDataNotUsed);
        }

        if (!isRirAdjusted && HasRatingsOnlyAboveTheLimit(estimable, settings))
        {
            reasons.Add(StrengthConfidenceReason.RepsTooHighForEffort);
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

    private static bool HasRatingsOnlyAboveTheLimit(IReadOnlyList<SessionStrengthPoint> estimable, StrengthStateSettings settings)
    {
        var rated = estimable.Take(1).SelectMany(point => point.Sets).Where(scored => scored.Set.RepsInReserve is not null).ToList();

        return rated.Count > 0 && rated.All(scored => scored.Set.Reps > settings.SetScoring.MaximumRirEstimateReps);
    }

    private static StrengthConfidence Confidence(IReadOnlyList<StrengthConfidenceReason> reasons)
    {
        if (reasons.Contains(StrengthConfidenceReason.FewSessions) || reasons.Contains(StrengthConfidenceReason.EffortDataNotUsed))
        {
            return StrengthConfidence.Low;
        }

        return reasons.Count > 0 ? StrengthConfidence.Medium : StrengthConfidence.High;
    }
}
