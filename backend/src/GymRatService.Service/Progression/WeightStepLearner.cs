using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class WeightStepLearner
{
    public static decimal Learn(
        Equipment equipment,
        WeightUnit unit,
        IReadOnlyList<ExerciseSession> sessions,
        ChosenWeightStep? chosen,
        WeightStepSettings settings)
    {
        var learnFrom = chosen is null || chosen.ChosenAt < settings.LearnFrom ? settings.LearnFrom : chosen.ChosenAt;
        var counted = sessions
            .Where(session => session.StartedAt >= learnFrom)
            .OrderByDescending(session => session.StartedAt)
            .Take(settings.SessionWindow)
            .OrderBy(session => session.StartedAt)
            .Select(session => session.SetsInPerformedOrder
                .Select(set => set.WeightKg)
                .Where(weightKg => weightKg > 0)
                .Select(weightKg => ToUnit(weightKg, unit, settings))
                .ToList())
            .Where(weights => weights.Count > 0)
            .ToList();

        var reference = LatestWorkingWeight(sessions, unit, settings);
        var seed = chosen is null
            ? settings.DefaultStep(equipment, reference, unit)
            : RoundDown(ToUnit(chosen.StepKg, unit, settings), settings.CandidatesFor(unit));
        var learned = Pick(Changes(counted), seed, chosen is not null, unit, settings);

        return ToKilograms(learned, unit, settings);
    }

    private static decimal LatestWorkingWeight(IReadOnlyList<ExerciseSession> sessions, WeightUnit unit, WeightStepSettings settings) =>
        sessions
            .OrderByDescending(session => session.StartedAt)
            .Select(session => session.SetsInPerformedOrder.Select(set => set.WeightKg).DefaultIfEmpty(0).Max())
            .Where(weightKg => weightKg > 0)
            .Select(weightKg => ToUnit(weightKg, unit, settings))
            .FirstOrDefault();

    private static List<(decimal Change, bool IsBetweenSessions)> Changes(IReadOnlyList<List<decimal>> sessions)
    {
        var withinSessions = sessions
            .SelectMany(weights => weights.Zip(weights.Skip(1), (first, second) => second - first))
            .Select(change => (change, false));
        var tops = sessions.Select(weights => weights.Max()).ToList();
        var betweenSessions = tops
            .Zip(tops.Skip(1), (first, second) => second - first)
            .Select(change => (change, true));

        return withinSessions.Concat(betweenSessions).Where(change => change.Item1 != 0).ToList();
    }

    private static decimal Pick(List<(decimal Change, bool IsBetweenSessions)> allChanges, decimal seed, bool isChosen, WeightUnit unit, WeightStepSettings settings)
    {
        if (allChanges.Count == 0)
        {
            return seed;
        }

        foreach (var candidate in settings.CandidatesFor(unit))
        {
            var changes = allChanges
                .Where(entry => candidate > seed
                    ? entry.IsBetweenSessions && entry.Change > 0 && entry.Change <= settings.MaximumLargerStepChangeInSteps * candidate
                    : Math.Abs(entry.Change) <= settings.MaximumChangeInSteps * seed)
                .Select(entry => Math.Abs(entry.Change))
                .ToList();

            if (changes.Count == 0)
            {
                continue;
            }

            var covered = changes.Count(change => IsMultiple(change, candidate, settings.Tolerance));
            var votes = candidate < seed
                ? changes.Count(change => IsMultiple(change, candidate, settings.Tolerance) && !IsMultiple(change, seed, settings.Tolerance))
                : covered;
            var neededVotes = candidate == seed ? 0
                : isChosen ? settings.VotesAgainstChosenStep
                : candidate < seed ? settings.VotesForSmallerStep
                : settings.VotesForLargerStep;

            if (votes >= neededVotes && covered >= changes.Count * settings.Coverage)
            {
                return candidate;
            }
        }

        return seed;
    }

    private static bool IsMultiple(decimal change, decimal candidate, decimal tolerance)
    {
        var remainder = change % candidate;

        return remainder <= tolerance || candidate - remainder <= tolerance;
    }

    private static decimal RoundDown(decimal step, IReadOnlyList<decimal> candidates) =>
        candidates.Where(candidate => candidate <= step).DefaultIfEmpty(candidates.Min()).Max();

    private static decimal ToUnit(decimal weightKg, WeightUnit unit, WeightStepSettings settings) =>
        unit == WeightUnit.Pounds
            ? Math.Round(weightKg * WeightStepSettings.PoundsPerKilogram / settings.PoundDisplayStep, MidpointRounding.AwayFromZero) * settings.PoundDisplayStep
            : weightKg;

    private static decimal ToKilograms(decimal step, WeightUnit unit, WeightStepSettings settings) =>
        unit == WeightUnit.Pounds ? Math.Round(step / WeightStepSettings.PoundsPerKilogram, 4) : step;
}
