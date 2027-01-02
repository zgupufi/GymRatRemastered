using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class CoachProposalPolicyTests
{
    private static readonly CoachExerciseSettings Current = new(3, 8, 12, 2.5m, 1, 2);

    [Theory]
    [InlineData(CoachPattern.StalledAtLimit, new[] { CoachChangeType.FewerSets, CoachChangeType.WiderReps, CoachChangeType.RaiseEffortTarget, CoachChangeType.SwapVariant })]
    [InlineData(CoachPattern.Stalled, new[] { CoachChangeType.ShiftReps, CoachChangeType.SmallerStep, CoachChangeType.SwapVariant })]
    [InlineData(CoachPattern.DecliningAtLimit, new[] { CoachChangeType.FewerSets, CoachChangeType.RaiseEffortTarget })]
    [InlineData(CoachPattern.FrequentFailure, new[] { CoachChangeType.RaiseEffortTarget })]
    [InlineData(CoachPattern.DeloadOffered, new CoachChangeType[0])]
    [InlineData(CoachPattern.RepeatedJointAche, new[] { CoachChangeType.SwapVariant })]
    [InlineData(null, new CoachChangeType[0])]
    public void AllowedChanges_FollowsThePatternTable(CoachPattern? pattern, CoachChangeType[] expected)
    {
        // Act
        var changes = CoachProposalPolicy.AllowedChanges(pattern, Current, CoachProposalSettings.Default);

        // Assert
        Assert.Equal(expected, changes);
    }

    [Theory]
    [InlineData(CoachPattern.StalledAtLimit, 1, 1, 30, 1.0, 3, 3, new[] { CoachChangeType.SwapVariant })]
    [InlineData(CoachPattern.Stalled, 1, 1, 30, 0.5, 3, 3, new[] { CoachChangeType.ShiftReps, CoachChangeType.SwapVariant })]
    [InlineData(CoachPattern.StalledAtLimit, 2, 1, 12, 2.5, 3, 3, new[] { CoachChangeType.FewerSets, CoachChangeType.WiderReps, CoachChangeType.SwapVariant })]
    [InlineData(CoachPattern.StalledAtLimit, 1, 8, 30, 2.5, 2, 3, new[] { CoachChangeType.WiderReps, CoachChangeType.RaiseEffortTarget, CoachChangeType.SwapVariant })]
    public void AllowedChanges_LeavesOutWhatCannotChange(
        CoachPattern pattern, int sets, int repsMin, int repsMax, double step, int rirMin, int rirMax, CoachChangeType[] expected)
    {
        // Act
        var changes = CoachProposalPolicy.AllowedChanges(
            pattern, new CoachExerciseSettings(sets, repsMin, repsMax, (decimal)step, rirMin, rirMax), CoachProposalSettings.Default);

        // Assert
        Assert.Equal(expected, changes);
    }

    [Theory]
    [InlineData(CoachPattern.DecliningAtLimit, 2, 8, 12, 2.5, 1, 2, true)]
    [InlineData(CoachPattern.DecliningAtLimit, 4, 8, 12, 2.5, 1, 2, false)]
    [InlineData(CoachPattern.DecliningAtLimit, 1, 8, 12, 2.5, 1, 2, false)]
    [InlineData(CoachPattern.DecliningAtLimit, 2, 8, 12, 2.5, 2, 2, false)]
    [InlineData(CoachPattern.DecliningAtLimit, 3, 8, 12, 2.5, 1, 2, false)]
    [InlineData(CoachPattern.StalledAtLimit, 3, 4, 16, 2.5, 1, 2, true)]
    [InlineData(CoachPattern.StalledAtLimit, 3, 3, 12, 2.5, 1, 2, false)]
    [InlineData(CoachPattern.StalledAtLimit, 3, 8, 17, 2.5, 1, 2, false)]
    [InlineData(CoachPattern.StalledAtLimit, 3, 9, 14, 2.5, 1, 2, false)]
    [InlineData(CoachPattern.StalledAtLimit, 3, 6, 11, 2.5, 1, 2, false)]
    [InlineData(CoachPattern.Stalled, 3, 4, 8, 2.5, 1, 2, true)]
    [InlineData(CoachPattern.Stalled, 3, 12, 16, 2.5, 1, 2, true)]
    [InlineData(CoachPattern.Stalled, 3, 13, 17, 2.5, 1, 2, false)]
    [InlineData(CoachPattern.Stalled, 3, 9, 12, 2.5, 1, 2, false)]
    [InlineData(CoachPattern.Stalled, 2, 6, 10, 2.5, 1, 2, false)]
    [InlineData(CoachPattern.Stalled, 3, 8, 12, 2.0, 1, 2, true)]
    [InlineData(CoachPattern.Stalled, 3, 8, 12, 1.25, 1, 2, false)]
    [InlineData(CoachPattern.Stalled, 3, 8, 12, 5.0, 1, 2, false)]
    [InlineData(CoachPattern.FrequentFailure, 3, 8, 12, 2.5, 2, 2, true)]
    [InlineData(CoachPattern.FrequentFailure, 3, 8, 12, 2.5, 2, 3, true)]
    [InlineData(CoachPattern.FrequentFailure, 3, 8, 12, 2.5, 3, 3, false)]
    [InlineData(CoachPattern.FrequentFailure, 3, 8, 12, 2.5, 0, 3, false)]
    [InlineData(CoachPattern.FrequentFailure, 3, 8, 12, 2.0, 2, 2, false)]
    public void Allows_KeepsEachChangeInsideItsBounds(
        CoachPattern pattern, int sets, int repsMin, int repsMax, double step, int rirMin, int rirMax, bool expected)
    {
        // Act
        var allowed = CoachProposalPolicy.Allows(
            pattern, Current, new CoachExerciseSettings(sets, repsMin, repsMax, (decimal)step, rirMin, rirMax), CoachProposalSettings.Default);

        // Assert
        Assert.Equal(expected, allowed);
    }

    [Fact]
    public void Allows_RejectsEverything_WithoutAPattern()
    {
        // Act
        var allowed = CoachProposalPolicy.Allows(null, Current, Current with { Sets = 2 }, CoachProposalSettings.Default);

        // Assert
        Assert.False(allowed);
    }

    [Theory]
    [InlineData(1.13)]
    [InlineData(1.134)]
    public void NextSmallerStep_ReadsATwoAndAHalfPoundStepFromEitherPrecision(double stepKg)
    {
        // Act
        var step = CoachProposalPolicy.NextSmallerStep((decimal)stepKg, WeightUnit.Pounds);

        // Assert
        Assert.Equal(0.4536m, step);
    }

    [Fact]
    public void NextSmallerStep_ReturnsNothing_BelowOnePound()
    {
        // Act
        var step = CoachProposalPolicy.NextSmallerStep(0.4536m, WeightUnit.Pounds);

        // Assert
        Assert.Null(step);
    }
}
