namespace GymRatService.Service.Progression;

public static class ProgressEstimator
{
    public static ProgressEstimate? Estimate(IReadOnlyList<IReadOnlyList<LoggedSet>> sessions, StrengthStateSettings settings)
    {
        var candidates = sessions
            .SelectMany(sets => SetScorer.Score(StrengthStateCalculator.PlausibleSets(sets, settings), settings.SetScoring))
            .Where(scored => scored.Estimate is not null && scored.Set.Reps <= settings.SetScoring.MaximumMediumQualityReps)
            .ToList();

        var informative = candidates.Where(scored => !scored.Estimate!.IsLowConfidence).ToList();
        var pool = informative.Count > 0 ? informative : candidates;

        if (pool.Count == 0)
        {
            return null;
        }

        var best = pool
            .OrderByDescending(scored => scored.Estimate!.ValueKg)
            .ThenByDescending(scored => scored.Set.WeightKg)
            .ThenByDescending(scored => scored.Set.Reps)
            .First();

        return new ProgressEstimate(best.Set, best.Estimate!.ValueKg, informative.Count == 0);
    }
}
