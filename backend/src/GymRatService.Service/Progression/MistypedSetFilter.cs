namespace GymRatService.Service.Progression;

public static class MistypedSetFilter
{
    public static IReadOnlyList<ExerciseSession> Clean(IReadOnlyList<ExerciseSession> sessions, StrengthStateSettings settings)
    {
        var oldestFirst = sessions.OrderBy(session => session.StartedAt).ToList();
        var cleaned = new Dictionary<ExerciseSession, ExerciseSession>(ReferenceEqualityComparer.Instance);

        for (var index = 0; index < oldestFirst.Count; index++)
        {
            var earlier = oldestFirst
                .Take(index)
                .Where(session => session.SetsInPerformedOrder.Any(set => set.WeightKg > 0 && set.Reps > 0))
                .TakeLast(settings.SessionWindow)
                .ToList();
            var bestEarlierKg = earlier.Select(BestStrength).DefaultIfEmpty(0).Max();
            var session = oldestFirst[index];

            cleaned[session] = bestEarlierKg > 0 ? session with { SetsInPerformedOrder = Keep(session, earlier.Count, bestEarlierKg, settings) } : session;
        }

        return sessions.Select(session => cleaned[session]).ToList();
    }

    private static IReadOnlyList<LoggedSet> Keep(ExerciseSession session, int earlierCount, decimal bestEarlierKg, StrengthStateSettings settings)
    {
        var sets = session.SetsInPerformedOrder;

        if (earlierCount >= settings.MinimumEarlierSessionsToDropASession
            && BestStrength(session) > bestEarlierKg * settings.SessionStrengthRatioLimit)
        {
            return [];
        }

        return sets.Where(set => !IsMistyped(set, sets, bestEarlierKg, settings)).ToList();
    }

    private static bool IsMistyped(LoggedSet set, IReadOnlyList<LoggedSet> sets, decimal bestEarlierKg, StrengthStateSettings settings) =>
        set.WeightKg > 0
        && set.Reps > 0
        && sets.Count(other => other.WeightKg == set.WeightKg) == 1
        && !sets.Any(other => other.WeightKg > 0 && other.WeightKg != set.WeightKg && other.WeightKg >= set.WeightKg * settings.MinimumWorkingLoadFraction)
        && Strength(set) > bestEarlierKg * settings.SetStrengthRatioLimit;

    private static decimal BestStrength(ExerciseSession session) =>
        session.SetsInPerformedOrder.Where(set => set.WeightKg > 0 && set.Reps > 0).Select(Strength).DefaultIfEmpty(0).Max();

    private static decimal Strength(LoggedSet set) => OneRepMaxFormula.Estimate(set.WeightKg, set.Reps);
}
