using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class ExerciseClassifier
{
    public static ExerciseClassProfile Classify(MuscleGroup mainMuscle, MovementPattern? movementPattern)
    {
        if (mainMuscle == MuscleGroup.Core || !Enum.IsDefined(mainMuscle))
        {
            return ExerciseClassProfile.Neutral;
        }

        return movementPattern switch
        {
            MovementPattern.Squat or MovementPattern.Hinge => new(BodyRegion.Lower, ExerciseMechanic.Compound),
            MovementPattern.Push or MovementPattern.Pull => new(RegionOf(mainMuscle), ExerciseMechanic.Compound),
            MovementPattern.Isolation => new(RegionOf(mainMuscle), ExerciseMechanic.Isolation),
            _ => ExerciseClassProfile.Neutral,
        };
    }

    private static BodyRegion RegionOf(MuscleGroup mainMuscle) =>
        mainMuscle == MuscleGroup.Legs ? BodyRegion.Lower : BodyRegion.Upper;
}
