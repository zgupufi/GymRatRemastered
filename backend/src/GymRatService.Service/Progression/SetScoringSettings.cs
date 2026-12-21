namespace GymRatService.Service.Progression;

public sealed record SetScoringSettings
{
    public static SetScoringSettings Default { get; } = new();

    public int MinimumRepsInReserve { get; init; }

    public int MaximumHighQualityRepsInReserve { get; init; } = 2;

    public int MaximumRepsInReserve { get; init; } = 3;

    public int MinimumHighQualityReps { get; init; } = 3;

    public int MaximumHighQualityReps { get; init; } = 10;

    public int MaximumMediumQualityReps { get; init; } = 12;

    public int MaximumRirEstimateReps { get; init; } = 12;

    public int MinimumBackOffReferenceReps { get; init; } = 3;

    public decimal BackOffLoadDropFraction { get; init; } = 0.10m;
}
