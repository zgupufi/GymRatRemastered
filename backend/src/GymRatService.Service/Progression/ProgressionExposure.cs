namespace GymRatService.Service.Progression;

internal sealed record ProgressionExposure(decimal WeightKg, IReadOnlyList<LoggedSet> Sets)
{
    public int TypicalReps => LowerMedian(Sets.Select(set => set.Reps));

    public int? TypicalRepsInReserve
    {
        get
        {
            var logged = Sets.Where(set => set.RepsInReserve is not null).Select(set => set.RepsInReserve.GetValueOrDefault()).ToList();

            return logged.Count == 0 ? null : LowerMedian(logged);
        }
    }

    private static int LowerMedian(IEnumerable<int> values)
    {
        var ordered = values.Order().ToList();

        return ordered[(ordered.Count - 1) / 2];
    }
}
