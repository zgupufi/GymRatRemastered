namespace GymRatService.Service.Progression;

public static class RollingStrengthCalculator
{
    public static RollingStrengthState Calculate(
        IReadOnlyList<StrengthSession> sessions,
        RollingStrengthSettings? settings = null)
    {
        settings ??= RollingStrengthSettings.Default;
        var latestFirst = sessions.OrderByDescending(session => session.StartedAt)
            .Take(settings.EffectiveWindowSize)
            .Select(session => EstimateSession(session, settings))
            .ToArray();

        var estimate = EstimateRolling(latestFirst, settings);
        var (confidence, reason) = ClassifyConfidence(latestFirst, estimate, settings);
        return new RollingStrengthState(estimate, confidence, reason, latestFirst.Reverse().ToArray());
    }

    private static StrengthSessionPoint EstimateSession(StrengthSession session, RollingStrengthSettings settings)
    {
        var scoring = SetScoringSettings.Default;
        var referenceKg = session.Sets
            .Where(set => set.Reps >= scoring.MinimumBackOffReferenceReps)
            .Select(set => set.WeightKg)
            .DefaultIfEmpty(0m)
            .Max();
        var minimumLoad = referenceKg * settings.WorkingLoadFraction;
        var weightedSum = 0m;
        var totalWeight = 0m;
        var hasRirEvidence = false;
        var hasHighQualityExactEstimate = false;

        foreach (var scored in SetScorer.Score(session.Sets, scoring))
        {
            if (scored.IsBackOffOrDrop || scored.Set.WeightKg < minimumLoad || scored.Estimate is not { } estimate)
            {
                continue;
            }

            var weight = scored.Quality switch
            {
                SetQuality.High => settings.HighQualityWeight,
                SetQuality.Medium => settings.MediumQualityWeight,
                _ => settings.LowQualityWeight,
            };
            weightedSum += weight * estimate.ValueKg;
            totalWeight += weight;
            hasRirEvidence |= !estimate.IsLowConfidence;
            hasHighQualityExactEstimate |= scored.Quality == SetQuality.High && estimate.Kind == SetEstimateKind.RirAdjusted;
        }

        return new StrengthSessionPoint(
            session.StartedAt,
            totalWeight == 0m ? null : weightedSum / totalWeight,
            hasRirEvidence,
            hasHighQualityExactEstimate,
            session.Sets.Count(set => set.RepsInReserve == 0));
    }

    private static decimal? EstimateRolling(IReadOnlyList<StrengthSessionPoint> latestFirst, RollingStrengthSettings settings)
    {
        var estimates = latestFirst.Where(point => point.EstimateKg.HasValue)
            .Select(point => point.EstimateKg!.Value)
            .Order()
            .ToArray();
        if (estimates.Length == 0)
        {
            return null;
        }

        var lower = estimates[0];
        var upper = estimates[^1];
        if (estimates.Length >= settings.MinimumOutlierSampleSize)
        {
            var middle = estimates.Length / 2;
            var median = (estimates[(estimates.Length - 1) / 2] + estimates[middle]) / 2m;
            lower = median * (1m - settings.MaximumOutlierDeviation);
            upper = median * (1m + settings.MaximumOutlierDeviation);
        }

        var weight = 1m;
        var totalWeight = 0m;
        var weightedSum = 0m;
        foreach (var point in latestFirst)
        {
            if (point.EstimateKg is { } estimate)
            {
                weightedSum += weight * Math.Clamp(estimate, lower, upper);
                totalWeight += weight;
            }

            weight *= settings.RecencyDecay;
        }

        return weightedSum / totalWeight;
    }

    private static (StrengthConfidence, StrengthConfidenceReason) ClassifyConfidence(
        IReadOnlyList<StrengthSessionPoint> points,
        decimal? estimate,
        RollingStrengthSettings settings)
    {
        if (estimate is null)
        {
            return (StrengthConfidence.Low, StrengthConfidenceReason.NoLoadEstimate);
        }

        var rirSessions = points.Count(point => point.HasRirEvidence);
        if (rirSessions == 0)
        {
            return (StrengthConfidence.Low, StrengthConfidenceReason.NoRirEvidence);
        }

        if (rirSessions < settings.MinimumEvidenceSessions)
        {
            return (StrengthConfidence.Low, StrengthConfidenceReason.LimitedHistory);
        }

        return points.Count(point => point.HasHighQualityExactEstimate) >= settings.HighConfidenceSessions
            ? (StrengthConfidence.High, StrengthConfidenceReason.RepeatedHighQualityEvidence)
            : (StrengthConfidence.Medium, StrengthConfidenceReason.LimitedExactEvidence);
    }
}
