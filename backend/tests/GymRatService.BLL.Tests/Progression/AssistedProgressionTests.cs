using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class AssistedProgressionTests
{
    private static readonly DateTimeOffset FirstDay = new(2026, 1, 10, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(40, 12, 12, 12, 35, 8)]
    [InlineData(35, 12, 12, 12, 30, 8)]
    [InlineData(2.5, 12, 12, 12, 0, 8)]
    [InlineData(40, 10, 10, 9, 40, 11)]
    public void Calculate_TakesOneStepOffTheHelp_WhenEverySetReachedTheTopOfTheRange(
        double helpKg, int first, int second, int third, double expectedKg, int expectedReps)
    {
        // Arrange
        var help = (decimal)helpKg;
        var state = State([new ExerciseSession(FirstDay, [Set(first, help), Set(second, help), Set(third, help)])]);

        // Act
        var target = AssistedProgression.Calculate(new ProgressionSettings(8, 12, 5m, IsAssisted: true), state);

        // Assert
        Assert.Equal(((decimal)expectedKg, expectedReps), (target.WeightKg!.Value, target.Reps));
    }

    [Fact]
    public void Calculate_KeepsTheHelpOnce_ThenAddsAStepOfHelp_WhenTwoSessionsInARowStayBelowTheRange()
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 5m, IsAssisted: true);
        var one = State([new ExerciseSession(FirstDay, [Set(7, 30, 1), Set(6, 30, 1), Set(6, 30, 1)])]);
        var two = State([
            new ExerciseSession(FirstDay, [Set(7, 30, 1), Set(6, 30, 1), Set(6, 30, 1)]),
            new ExerciseSession(FirstDay.AddDays(-3), [Set(7, 30, 1), Set(6, 30, 1), Set(6, 30, 1)]),
        ]);

        // Act
        var first = AssistedProgression.Calculate(settings, one);
        var second = AssistedProgression.Calculate(settings, two);

        // Assert
        Assert.Equal((30m, 8, ProgressionReason.Hold), (first.WeightKg!.Value, first.Reps, first.Reason));
        Assert.Equal((35m, 8, ProgressionReason.Hold), (second.WeightKg!.Value, second.Reps, second.Reason));
    }

    [Fact]
    public void Calculate_AsksForOneMoreRep_WhenTheRangeIsReachedButNotTheTop()
    {
        // Arrange
        var state = State([new ExerciseSession(FirstDay, [Set(9, 30, 2), Set(9, 30, 2), Set(9, 30, 2)])]);

        // Act
        var target = AssistedProgression.Calculate(new ProgressionSettings(8, 12, 5m, IsAssisted: true), state);

        // Assert
        Assert.Equal((30m, 10, ProgressionReason.AddRep), (target.WeightKg!.Value, target.Reps, target.Reason));
    }

    [Fact]
    public void Calculate_UsesTheWeightWithTheMostSets_AsTheWorkingHelp()
    {
        // Arrange
        var state = State([new ExerciseSession(FirstDay, [Set(12, 40, 2), Set(12, 40, 2), Set(12, 40, 2), Set(12, 45, 2)])]);

        // Act
        var target = AssistedProgression.Calculate(new ProgressionSettings(8, 12, 5m, IsAssisted: true), state);

        // Assert
        Assert.Equal(35m, target.WeightKg);
    }

    [Theory]
    [InlineData(27, 35, 8, ProgressionReason.IncreaseWeight)]
    [InlineData(28, 40, 8, ProgressionReason.Hold)]
    [InlineData(55, 40, 8, ProgressionReason.Hold)]
    [InlineData(56, 45, 8, ProgressionReason.Hold)]
    [InlineData(181, 45, 8, ProgressionReason.Hold)]
    [InlineData(182, 50, 8, ProgressionReason.Hold)]
    public void Calculate_NeverTakesHelpAwayAfterABreak_AndAddsHelpForLongBreaks(int daysAway, double expectedKg, int expectedReps, ProgressionReason expectedReason)
    {
        // Arrange
        var state = State([new ExerciseSession(FirstDay, [Set(12, 40, 2), Set(12, 40, 2), Set(12, 40, 2)])]);

        // Act
        var target = AssistedProgression.Calculate(
            new ProgressionSettings(8, 12, 5m, IsAssisted: true), state, ProgressionRules.Default, FirstDay.AddDays(daysAway));

        // Assert
        Assert.Equal(((decimal)expectedKg, expectedReps, expectedReason), (target.WeightKg!.Value, target.Reps, target.Reason));
    }

    [Fact]
    public void Calculate_KeepsTheExtraHelpOfTheNormalTarget_AfterABreak()
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 5m, IsAssisted: true);
        var state = State([
            new ExerciseSession(FirstDay, [Set(6, 30, 1), Set(6, 30, 1), Set(6, 30, 1)]),
            new ExerciseSession(FirstDay.AddDays(-3), [Set(6, 30, 1), Set(6, 30, 1), Set(6, 30, 1)]),
        ]);

        // Act
        var target = AssistedProgression.Calculate(settings, state, ProgressionRules.Default, FirstDay.AddDays(40));

        // Assert
        Assert.Equal((35m, 8), (target.WeightKg!.Value, target.Reps));
    }

    [Fact]
    public void Calculate_LowersTheRepsAfterALongBreak_WhenThereIsNoHelpLeft()
    {
        // Arrange
        var state = State([new ExerciseSession(FirstDay, [Set(12, 0, 2), Set(12, 0, 2), Set(12, 0, 2)])]);

        // Act
        var target = AssistedProgression.Calculate(
            new ProgressionSettings(8, 12, 5m, IsAssisted: true), state, ProgressionRules.Default, FirstDay.AddDays(60));

        // Assert
        Assert.Equal((0m, 10), (target.WeightKg!.Value, target.Reps));
    }

    [Fact]
    public void Calculate_PrefersTheSmallerHelp_WhenTwoWeightsHaveTheSameNumberOfSets()
    {
        // Arrange
        var state = State([new ExerciseSession(FirstDay, [Set(9, 40, 2), Set(9, 40, 2), Set(7, 45, 1), Set(7, 45, 1)])]);

        // Act
        var target = AssistedProgression.Calculate(new ProgressionSettings(8, 12, 5m, IsAssisted: true), state);

        // Assert
        Assert.Equal((40m, 10), (target.WeightKg!.Value, target.Reps));
    }

    [Fact]
    public void Calculate_KeepsZeroHelpAtTheTopOfTheRange_WithoutAnotherStep()
    {
        // Arrange
        var state = State([new ExerciseSession(FirstDay, [Set(12, 0, 2), Set(12, 0, 2), Set(12, 0, 2)])]);

        // Act
        var target = AssistedProgression.Calculate(new ProgressionSettings(8, 12, 5m, IsAssisted: true), state);

        // Assert
        Assert.Equal((0m, 12), (target.WeightKg!.Value, target.Reps));
    }

    [Fact]
    public void Calculate_ReturnsNoHistory_WithoutSessions()
    {
        // Act
        var target = AssistedProgression.Calculate(new ProgressionSettings(8, 12, 5m, IsAssisted: true), State([]));

        // Assert
        Assert.Equal(ProgressionReason.NoHistory, target.Reason);
    }

    private static StrengthState State(IReadOnlyList<ExerciseSession> newestFirst) =>
        StrengthStateCalculator.Calculate(newestFirst, StrengthStateSettings.Default);

    private static LoggedSet Set(int reps, decimal weightKg, int? repsInReserve = null) => new(reps, weightKg, repsInReserve);
}
