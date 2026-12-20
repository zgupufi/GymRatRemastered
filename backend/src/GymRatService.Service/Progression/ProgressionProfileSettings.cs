using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record ProgressionProfileSettings
{
    public static ProgressionProfileSettings Default { get; } = new();

    public ProgressionProfile Standard { get; init; } = new(1, 0m, 0);

    public ProgressionProfile Patient { get; init; } = new(1, 0m, 1);

    public ProgressionProfile BeginnerUpperCompound { get; init; } = new(2, 0.05m, 0);

    public ProgressionProfile BeginnerLowerCompound { get; init; } = new(2, 0.10m, 1);

    public decimal BeginnerMeaningfulStrengthChangeFraction { get; init; } = 0.02m;

    public ProgressionProfile For(TrainingLevel level, ExerciseClassProfile exerciseClass) =>
        (level, exerciseClass.Region, exerciseClass.Mechanic) switch
        {
            (TrainingLevel.Beginner, BodyRegion.Lower, ExerciseMechanic.Compound) => BeginnerLowerCompound,
            (TrainingLevel.Beginner, BodyRegion.Upper, ExerciseMechanic.Compound) => BeginnerUpperCompound,
            (TrainingLevel.Advanced, _, _) => Patient,
            (_, BodyRegion.Lower, ExerciseMechanic.Compound) => Patient,
            _ => Standard,
        };
}
