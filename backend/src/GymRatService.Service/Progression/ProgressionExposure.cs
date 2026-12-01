namespace GymRatService.Service.Progression;

internal sealed record ProgressionExposure(decimal WeightKg, IReadOnlyList<LoggedSet> Sets, IReadOnlyList<LoggedSet> LaterLighterSets)
{
    public int TypicalReps => TypicalRepsOf(Sets);

    public int? TypicalRepsInReserve
    {
        get
        {
            var logged = Sets.Where(set => set.RepsInReserve is not null).Select(set => set.RepsInReserve.GetValueOrDefault()).ToList();

            return logged.Count == 0 ? null : LowerMedian(logged);
        }
    }

    public static int TypicalRepsOf(IEnumerable<LoggedSet> sets) => LowerMedian(sets.Select(set => set.Reps));

    private static int LowerMedian(IEnumerable<int> values)
    {
        var ordered = values.Order().ToList();

        return ordered[(ordered.Count - 1) / 2];
    }
}
