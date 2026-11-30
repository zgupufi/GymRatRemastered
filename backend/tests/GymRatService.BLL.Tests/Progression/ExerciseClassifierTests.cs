using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class ExerciseClassifierTests
{
    [Theory]
    [InlineData(MuscleGroup.Legs, MovementPattern.Squat, BodyRegion.Lower, ExerciseMechanic.Compound)]
    [InlineData(MuscleGroup.Legs, MovementPattern.Hinge, BodyRegion.Lower, ExerciseMechanic.Compound)]
    [InlineData(MuscleGroup.Back, MovementPattern.Hinge, BodyRegion.Lower, ExerciseMechanic.Compound)]
    [InlineData(MuscleGroup.Legs, MovementPattern.Isolation, BodyRegion.Lower, ExerciseMechanic.Isolation)]
    [InlineData(MuscleGroup.Legs, MovementPattern.Push, BodyRegion.Lower, ExerciseMechanic.Compound)]
    [InlineData(MuscleGroup.Legs, MovementPattern.Pull, BodyRegion.Lower, ExerciseMechanic.Compound)]
    [InlineData(MuscleGroup.Chest, MovementPattern.Push, BodyRegion.Upper, ExerciseMechanic.Compound)]
    [InlineData(MuscleGroup.Shoulders, MovementPattern.Push, BodyRegion.Upper, ExerciseMechanic.Compound)]
    [InlineData(MuscleGroup.Triceps, MovementPattern.Push, BodyRegion.Upper, ExerciseMechanic.Compound)]
    [InlineData(MuscleGroup.Back, MovementPattern.Pull, BodyRegion.Upper, ExerciseMechanic.Compound)]
    [InlineData(MuscleGroup.Shoulders, MovementPattern.Pull, BodyRegion.Upper, ExerciseMechanic.Compound)]
    [InlineData(MuscleGroup.Back, MovementPattern.Isolation, BodyRegion.Upper, ExerciseMechanic.Isolation)]
    [InlineData(MuscleGroup.Chest, MovementPattern.Isolation, BodyRegion.Upper, ExerciseMechanic.Isolation)]
    [InlineData(MuscleGroup.Biceps, MovementPattern.Isolation, BodyRegion.Upper, ExerciseMechanic.Isolation)]
    [InlineData(MuscleGroup.Triceps, MovementPattern.Isolation, BodyRegion.Upper, ExerciseMechanic.Isolation)]
    [InlineData(MuscleGroup.Shoulders, MovementPattern.Isolation, BodyRegion.Upper, ExerciseMechanic.Isolation)]
    public void Classify_KnownPattern_ReturnsRegionAndMechanic(
        MuscleGroup mainMuscle, MovementPattern movementPattern, BodyRegion region, ExerciseMechanic mechanic)
    {
        var profile = ExerciseClassifier.Classify(mainMuscle, movementPattern);

        Assert.Equal(new ExerciseClassProfile(region, mechanic), profile);
    }

    [Theory]
    [InlineData(MuscleGroup.Core, MovementPattern.Core)]
    [InlineData(MuscleGroup.Core, MovementPattern.Isolation)]
    [InlineData(MuscleGroup.Core, MovementPattern.Push)]
    [InlineData(MuscleGroup.Core, MovementPattern.Squat)]
    [InlineData(MuscleGroup.Back, MovementPattern.Core)]
    [InlineData(MuscleGroup.Legs, null)]
    [InlineData(MuscleGroup.Back, null)]
    [InlineData(MuscleGroup.Core, null)]
    [InlineData(MuscleGroup.Chest, (MovementPattern)99)]
    [InlineData((MuscleGroup)99, MovementPattern.Push)]
    public void Classify_CoreCustomOrUnrecognised_ReturnsNeutral(MuscleGroup mainMuscle, MovementPattern? movementPattern)
    {
        var profile = ExerciseClassifier.Classify(mainMuscle, movementPattern);

        Assert.Equal(ExerciseClassProfile.Neutral, profile);
    }
}
