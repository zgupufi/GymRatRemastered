using GymRatService.Common.Constants;
using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record WeightStepSettings
{
    public static WeightStepSettings Default { get; } = new();

    public const decimal PoundsPerKilogram = 2.20462m;

    public DateTimeOffset LearnFrom { get; init; } = new(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);

    public int SessionWindow { get; init; } = 8;

    public decimal Coverage { get; init; } = 0.8m;

    public int VotesForSmallerStep { get; init; } = 3;

    public int VotesForLargerStep { get; init; } = 2;

    public int VotesAgainstChosenStep { get; init; } = 3;

    public decimal Tolerance { get; init; } = 0.01m;

    public int MaximumChangeInSteps { get; init; } = 2;

    public int MaximumLargerStepChangeInSteps { get; init; } = 1;

    public IReadOnlyList<decimal> KilogramCandidates { get; init; } = [5m, 2.5m, 2m, 1.25m, 1m, 0.5m];

    public IReadOnlyList<decimal> PoundCandidates { get; init; } = [10m, 5m, 2.5m, 1m];

    public decimal LightDumbbellKg { get; init; } = WeightSteps.LightDumbbellKg;

    public decimal LightDumbbellLb { get; init; } = 20m;

    public decimal PoundDisplayStep { get; init; } = 0.5m;

    public IReadOnlyList<decimal> CandidatesFor(WeightUnit unit) => unit == WeightUnit.Pounds ? PoundCandidates : KilogramCandidates;

    public decimal DefaultStep(Equipment equipment, decimal referenceWeight, WeightUnit unit) => (equipment, unit) switch
    {
        (Equipment.Machine or Equipment.Cable, WeightUnit.Pounds) => 10m,
        (Equipment.Machine or Equipment.Cable, _) => WeightSteps.Stack,
        (Equipment.Barbell, WeightUnit.Pounds) => 5m,
        (Equipment.Barbell, _) => WeightSteps.Barbell,
        (Equipment.Dumbbells, WeightUnit.Pounds) => IsLight(referenceWeight, LightDumbbellLb) ? 2.5m : 5m,
        (Equipment.Dumbbells, _) => IsLight(referenceWeight, LightDumbbellKg) ? WeightSteps.LightDumbbell : WeightSteps.Dumbbell,
        (_, WeightUnit.Pounds) => 2.5m,
        _ => WeightSteps.Other,
    };

    private static bool IsLight(decimal referenceWeight, decimal limit) => referenceWeight > 0 && referenceWeight < limit;
}
