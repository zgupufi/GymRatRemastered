using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class MistypedSetFilterTests
{
    private static readonly DateTimeOffset FirstDay = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(new[] { 60, 160, 60 })]
    [InlineData(new[] { 60, 600 })]
    public void Clean_DropsASetThatIsFarAboveEverythingElse_SoTheNextTargetAndStepStayRight(int[] weights)
    {
        // Arrange
        var sessions = Normal(4).Append(Session(10, weights.Select(weight => Set(10, weight, 2)).ToArray())).ToList();

        // Act
        var cleaned = MistypedSetFilter.Clean(sessions, StrengthStateSettings.Default);
        var target = Target(cleaned);
        var step = WeightStepLearner.Learn(Equipment.Barbell, WeightUnit.Kilograms, cleaned, null, WeightStepSettings.Default);

        // Assert
        Assert.Equal((60m, 11), (target.WeightKg!.Value, target.Reps));
        Assert.Equal(2.5m, step);
        Assert.Equal(weights.Length, sessions[^1].SetsInPerformedOrder.Count);
    }

    [Fact]
    public void Clean_DropsASessionWhereEverySetIsFarAboveTheEarlierOnes()
    {
        // Arrange
        var sessions = Normal(4).Append(Session(10, Set(12, 600, 2), Set(12, 600, 2), Set(12, 600, 2))).ToList();

        // Act
        var cleaned = MistypedSetFilter.Clean(sessions, StrengthStateSettings.Default);
        var target = Target(cleaned);

        // Assert
        Assert.Equal((60m, 11), (target.WeightKg!.Value, target.Reps));
        Assert.Empty(cleaned[^1].SetsInPerformedOrder);
        Assert.Equal(3, sessions[^1].SetsInPerformedOrder.Count);
    }

    [Fact]
    public void Clean_KeepsTheTopOfAWarmUpRamp()
    {
        // Arrange
        var ramp = new[] { Set(5, 40, null), Set(5, 60, null), Set(5, 80, null), Set(8, 100, 2) };
        var sessions = Enumerable.Range(0, 5).Select(index => Session(index * 2, ramp)).ToList();

        // Act
        var cleaned = MistypedSetFilter.Clean(sessions, StrengthStateSettings.Default);

        // Assert
        Assert.All(cleaned, session => Assert.Equal(4, session.SetsInPerformedOrder.Count));
    }

    [Fact]
    public void Clean_BelievesARealJump_WhenItIsLoggedOnAllSetsOfAnEarlySession()
    {
        // Arrange
        var sessions = new[]
        {
            Session(0, Set(10, 20, 2), Set(10, 20, 2), Set(10, 20, 2)),
            Session(2, Set(10, 60, 2), Set(10, 60, 2), Set(10, 60, 2)),
        };

        // Act
        var cleaned = MistypedSetFilter.Clean(sessions, StrengthStateSettings.Default);

        // Assert
        Assert.Equal(3, cleaned[1].SetsInPerformedOrder.Count);
    }

    [Theory]
    [InlineData(2, 3)]
    [InlineData(3, 0)]
    public void Clean_DropsAWholeSession_OnlyWithThreeEarlierSessions(int earlierSessions, int expectedSets)
    {
        // Arrange
        var sessions = Normal(earlierSessions).Append(Session(20, Set(12, 600, 2), Set(12, 600, 2), Set(12, 600, 2))).ToList();

        // Act
        var cleaned = MistypedSetFilter.Clean(sessions, StrengthStateSettings.Default);

        // Assert
        Assert.Equal(expectedSets, cleaned[^1].SetsInPerformedOrder.Count);
    }

    [Fact]
    public void Clean_BelievesARealJumpTheSecondTime_EvenWhenItWasLoggedAsASingleSet()
    {
        // Arrange
        var sessions = Normal(4)
            .Append(Session(10, Set(10, 140, 2)))
            .Append(Session(12, Set(10, 140, 2)))
            .ToList();

        // Act
        var cleaned = MistypedSetFilter.Clean(sessions, StrengthStateSettings.Default);
        var target = Target(cleaned);

        // Assert
        Assert.Empty(cleaned[4].SetsInPerformedOrder);
        Assert.Single(cleaned[5].SetsInPerformedOrder);
        Assert.Equal((140m, 11), (target.WeightKg!.Value, target.Reps));
    }

    [Fact]
    public void Clean_BelievesATypoThatIsCopiedIntoTheNextSession()
    {
        // Arrange
        var sessions = Normal(4)
            .Append(Session(10, Set(10, 60, 2), Set(10, 160, 2), Set(10, 60, 2)))
            .Append(Session(12, Set(10, 60, 2), Set(10, 160, 2), Set(10, 60, 2)))
            .ToList();

        // Act
        var cleaned = MistypedSetFilter.Clean(sessions, StrengthStateSettings.Default);

        // Assert
        Assert.Equal(2, cleaned[4].SetsInPerformedOrder.Count);
        Assert.Equal(3, cleaned[5].SetsInPerformedOrder.Count);
    }

    [Fact]
    public void Clean_KeepsTheOrderOfTheInput()
    {
        // Arrange
        var sessions = Normal(3).Reverse().ToList();

        // Act
        var cleaned = MistypedSetFilter.Clean(sessions, StrengthStateSettings.Default);

        // Assert
        Assert.Equal(sessions.Select(session => session.StartedAt), cleaned.Select(session => session.StartedAt));
    }

    private static ProgressionTarget Target(IReadOnlyList<ExerciseSession> sessions) =>
        ProgressionCalculator.Calculate(new ProgressionSettings(8, 12, 2.5m), StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default));

    private static IEnumerable<ExerciseSession> Normal(int count) =>
        Enumerable.Range(0, count).Select(index => Session(index * 2, Set(10, 60, 2), Set(10, 60, 2), Set(10, 60, 2)));

    private static ExerciseSession Session(int dayOffset, params LoggedSet[] sets) => new(FirstDay.AddDays(dayOffset), sets);

    private static LoggedSet Set(int reps, decimal weightKg, int? repsInReserve) => new(reps, weightKg, repsInReserve);
}
