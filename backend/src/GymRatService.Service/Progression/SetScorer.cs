namespace GymRatService.Service.Progression;

public static class SetScorer
{
    public static IReadOnlyList<ScoredSet> Score(IReadOnlyList<LoggedSet> setsInPerformedOrder, SetScoringSettings settings)
    {
        var scored = new List<ScoredSet>(setsInPerformedOrder.Count);
        var heaviestEarlierKg = 0m;

        foreach (var set in setsInPerformedOrder)
        {
            var isBackOffOrDrop = IsBackOffOrDrop(set.WeightKg, heaviestEarlierKg, settings);
            var repsInReserve = UsableRepsInReserve(set, settings);

            scored.Add(new ScoredSet(set, Quality(set.Reps, repsInReserve, isBackOffOrDrop, settings), isBackOffOrDrop, Estimate(set, repsInReserve, settings)));

            if (set.Reps >= settings.MinimumBackOffReferenceReps)
            {
                heaviestEarlierKg = Math.Max(heaviestEarlierKg, set.WeightKg);
            }
        }

        return scored;
    }

    private static bool IsBackOffOrDrop(decimal weightKg, decimal heaviestEarlierKg, SetScoringSettings settings) =>
        heaviestEarlierKg > 0 && weightKg <= heaviestEarlierKg * (1 - settings.BackOffLoadDropFraction);

    private static int? UsableRepsInReserve(LoggedSet set, SetScoringSettings settings) =>
        set.RepsInReserve is { } value && value >= settings.MinimumRepsInReserve && value <= settings.MaximumRepsInReserve
            ? value
            : null;

    private static SetQuality Quality(int reps, int? repsInReserve, bool isBackOffOrDrop, SetScoringSettings settings)
    {
        if (isBackOffOrDrop || repsInReserve is null)
        {
            return SetQuality.Low;
        }

        var effortQuality = repsInReserve <= settings.MaximumHighQualityRepsInReserve ? SetQuality.High : SetQuality.Medium;
        var repsQuality = RepsQuality(reps, settings);

        return effortQuality < repsQuality ? effortQuality : repsQuality;
    }

    private static SetQuality RepsQuality(int reps, SetScoringSettings settings)
    {
        if (reps > settings.MaximumMediumQualityReps)
        {
            return SetQuality.Low;
        }

        return reps >= settings.MinimumHighQualityReps && reps <= settings.MaximumHighQualityReps
            ? SetQuality.High
            : SetQuality.Medium;
    }

    private static SetEstimate? Estimate(LoggedSet set, int? repsInReserve, SetScoringSettings settings)
    {
        if (set.WeightKg <= 0)
        {
            return null;
        }

        if (repsInReserve is not { } reserve || set.Reps > settings.MaximumRirEstimateReps)
        {
            return new SetEstimate(OneRepMaxFormula.Estimate(set.WeightKg, set.Reps), SetEstimateKind.RepsAndLoad);
        }

        var kind = reserve == settings.MaximumRepsInReserve ? SetEstimateKind.RirAdjustedLowerBound : SetEstimateKind.RirAdjusted;

        return new SetEstimate(OneRepMaxFormula.Estimate(set.WeightKg, set.Reps + reserve), kind);
    }
}
