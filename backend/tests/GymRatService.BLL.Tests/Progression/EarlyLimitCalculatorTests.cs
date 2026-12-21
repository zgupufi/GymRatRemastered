using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class EarlyLimitCalculatorTests
{
    private static readonly EarlyLimitSnapshot Snapshot = new(3, 8, 1);

    [Theory]
    [InlineData(1, 5, 0, true)]
    [InlineData(2, 8, 0, true)]
    [InlineData(2, 9, 0, false)]
    [InlineData(3, 5, 0, false)]
    [InlineData(1, 5, 1, false)]
    [InlineData(1, 5, null, false)]
    [InlineData(1, 12, 0, false)]
    public void Reached_FlagsAnEarlySetThatHitZeroLeftBelowTheTarget(int setNumber, int reps, int? repsInReserve, bool expected)
    {
        // Act
        var reached = EarlyLimitCalculator.Reached(Snapshot, setNumber, reps, repsInReserve);

        // Assert
        Assert.Equal(expected, reached);
    }

    [Fact]
    public void Reached_NeverFlagsASingleSetExercise()
    {
        // Act
        var reached = EarlyLimitCalculator.Reached(new EarlyLimitSnapshot(1, 8, 1), 1, 3, 0);

        // Assert
        Assert.False(reached);
    }

    [Theory]
    [InlineData(1, 8, 0)]
    [InlineData(2, 12, 0)]
    public void Reached_FollowsTheSameLighterRuleAsTheInWorkoutAdvice(int setNumber, int reps, int repsInReserve)
    {
        // Arrange
        var settings = new ProgressionSettings(Snapshot.RepsMin, Snapshot.RepsMin, 1m, Snapshot.RirMin, Snapshot.RirMin);
        var trigger = SetAdjustmentCalculator.Calculate(settings, Snapshot.PlannedSets).Triggers.Single(item => item.RepsInReserve == repsInReserve);
        var expected = trigger.FlagsEarlyLimit && reps <= trigger.LighterUpToReps;

        // Act
        var reached = EarlyLimitCalculator.Reached(Snapshot, setNumber, reps, repsInReserve);

        // Assert
        Assert.Equal(expected, reached);
    }
}
