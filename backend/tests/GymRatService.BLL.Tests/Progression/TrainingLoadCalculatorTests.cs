using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class TrainingLoadCalculatorTests
{
    private static readonly DateTimeOffset AsOf = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid Bench = new("00000000-0000-0000-0000-00000000000a");

    private static readonly Guid Squat = new("00000000-0000-0000-0000-00000000000b");

    [Theory]
    [InlineData(5, 3600, null, 300)]
    [InlineData(7, 2700, null, 315)]
    [InlineData(5, 90, null, 7.5)]
    [InlineData(0, 3600, null, 0)]
    [InlineData(6, 3600, 1800, 180)]
    [InlineData(6, 20000, 3600, 360)]
    public void Calculate_MultipliesTheRatingByTheEffectiveMinutes(int rpe, int recorded, int? corrected, double expected)
    {
        // Act
        var state = Calculate([Session(1, rpe, recorded, corrected)]);

        // Assert
        var session = Assert.Single(state.SessionsOldestFirst);
        Assert.Equal((decimal)expected, session.Load);
        Assert.Equal((decimal)expected, state.Recent.KnownLoad);
        Assert.Equal((decimal)expected, state.Baseline.KnownLoad);
    }

    [Fact]
    public void Calculate_CountsSessionsWithoutRatingOrTrustedDurationAsUnknown()
    {
        // Act
        var state = Calculate(
        [
            Session(1, 5),
            Session(2, null),
            Session(3, 5, 14401),
            Session(4, null, 14401),
        ]);

        // Assert
        Assert.Equal(4, state.Recent.SessionCount);
        Assert.Equal(2, state.Recent.SessionsWithoutRpe);
        Assert.Equal(2, state.Recent.SessionsWithoutDuration);
        Assert.Equal(1, state.Recent.SessionsWithLoad);
        Assert.Equal(300m, state.Recent.KnownLoad);
        Assert.Equal([null, null, null, 300m], state.SessionsOldestFirst.Select(session => session.Load));
    }

    [Fact]
    public void Calculate_ReportsNoLoadInsteadOfZeroWhenNoSessionHasOne()
    {
        // Act
        var state = Calculate([Session(1, null)]);

        // Assert
        Assert.Null(state.Recent.KnownLoad);
        Assert.Null(state.Baseline.KnownLoad);
    }

    [Fact]
    public void Calculate_ReportsEmptyWindowsWithZeroLoadWithoutSessions()
    {
        // Act
        var state = TrainingLoadCalculator.Calculate([], false, AsOf, TrainingLoadSettings.Default);

        // Assert
        var empty = new LoadWindow(0, 0, 0, 0, 0m, new FailureCount(0, 0, 0));
        Assert.Equal(AsOf, state.AsOf);
        Assert.Equal(empty, state.Recent);
        Assert.Equal(empty, state.Baseline);
        Assert.Empty(state.SessionsOldestFirst);
        Assert.Empty(state.ExerciseFailures);
        Assert.Equal(Unavailable(TrainingLoadComparisonStatus.ShortHistory), state.Comparison);
    }

    [Fact]
    public void Calculate_PlacesSessionsInTheWindowsByTheirStartTime()
    {
        // Arrange
        var sessions = new[]
        {
            Session(TimeSpan.FromDays(28), 1),
            Session(TimeSpan.FromDays(28) - TimeSpan.FromSeconds(1), 2),
            Session(TimeSpan.FromDays(7), 3),
            Session(TimeSpan.FromDays(7) - TimeSpan.FromSeconds(1), 4),
            Session(TimeSpan.Zero, 5),
            Session(TimeSpan.FromSeconds(-1), 6),
        };

        // Act
        var state = Calculate(sessions);

        // Assert
        Assert.Equal([2, 3, 4, 5], state.SessionsOldestFirst.Select(session => session.SessionRpe!.Value));
        Assert.Equal(2, state.Recent.SessionCount);
        Assert.Equal(540m, state.Recent.KnownLoad);
        Assert.Equal(4, state.Baseline.SessionCount);
        Assert.Equal(840m, state.Baseline.KnownLoad);
    }

    [Fact]
    public void Calculate_ComparesTheLastSevenDaysWithTheWeeklyAverageOfTwentyEight()
    {
        // Act
        var state = Calculate([Session(1, 10), Session(3, 10), Session(10, 5), Session(17, 5), Session(24, 5)]);

        // Assert
        Assert.Equal(
            new LoadComparison(TrainingLoadComparisonStatus.Available, 1200m, 525m, 1200m / 525m),
            state.Comparison);
    }

    [Fact]
    public void Calculate_ComparesAWeekOfRestAsZeroLoad_AgainstTheAverageOfTheActiveWeeks()
    {
        // Act
        var state = Calculate([Session(8, 5), Session(15, 5), Session(22, 5)]);

        // Assert
        Assert.Equal(new LoadComparison(TrainingLoadComparisonStatus.Available, 0m, 300m, 0m), state.Comparison);
    }

    [Theory]
    [InlineData(new[] { 3, 0, 3, 3 }, 1.0)]
    [InlineData(new[] { 5, 3, 0, 3 }, 1.3636)]
    [InlineData(new[] { 3, 3, 3, 3 }, 1.0)]
    public void Calculate_ComparesAWeekWithTheAverageOfTheWeeksThatHadTraining(int[] sessionsPerWeekNewestFirst, double expectedRatio)
    {
        // Arrange
        var sessions = sessionsPerWeekNewestFirst
            .SelectMany((count, week) => Enumerable.Range(0, count).Select(index => Session((week * 7) + index + 1, 5)))
            .ToList();

        // Act
        var state = Calculate(sessions);

        // Assert
        Assert.Equal(expectedRatio, (double)state.Comparison.RecentToBaselineRatio!.Value, 3);
    }

    [Theory]
    [InlineData(new[] { 1, 2, 3, 4 }, 3)]
    [InlineData(new[] { 1, 3, 4, 5 }, 2)]
    [InlineData(new[] { 3, 4, 5, 6 }, 1)]
    [InlineData(new[] { 5, 6, 7, 8 }, 0)]
    public void Calculate_CountsTheEarlyLimitOnlyInTheLatestThreeSessionsOfTheExercise(int[] flaggedDaysAgo, int expected)
    {
        // Arrange
        var sessions = new[] { 1, 2, 3, 4, 5, 6, 7, 8 }
            .Select(daysAgo => Session(daysAgo, 5) with { Sets = [flaggedDaysAgo.Contains(daysAgo) ? EarlyLimit(Bench) : Set(Bench, 2)] })
            .Append(Session(0, 5) with { Sets = [EarlyLimit(Squat)] })
            .ToList();

        // Act
        var state = Calculate(sessions);

        // Assert
        Assert.Equal(expected, Assert.Single(state.ExerciseFailures, failures => failures.ExerciseId == Bench).EarlyLimitInLatestSessions);
    }

    [Fact]
    public void Calculate_CountsOneSessionWithTwoEarlyLimitExercisesOnce()
    {
        // Arrange
        var session = Session(1, 5) with { Sets = [EarlyLimit(Bench), EarlyLimit(Squat)] };

        // Act
        var state = Calculate([session]);

        // Assert
        Assert.Equal(1, state.Recent.Failures.EarlyLimitSessionCount);
        Assert.Equal(1, state.Baseline.Failures.EarlyLimitSessionCount);
    }

    [Fact]
    public void Calculate_FillsAnUnknownSessionWithTheAverageOfTheKnownOnesInTheComparison()
    {
        // Act
        var state = Calculate(
        [
            Session(1, 5), Session(2, 5), Session(3, 5), Session(4, 5), Session(5, null),
            Session(10, 5), Session(17, 5), Session(24, 5),
        ]);

        // Assert
        Assert.Equal(1200m, state.Recent.KnownLoad);
        Assert.Equal(
            new LoadComparison(TrainingLoadComparisonStatus.Available, 1500m, 600m, 2.5m),
            state.Comparison);
    }

    [Fact]
    public void Calculate_FillsAnOlderUnknownSessionWithTheAverageOfAllKnownOnes()
    {
        // Act
        var state = Calculate(
        [
            Session(1, 5), Session(8, 10), Session(15, null),
            Session(16, 5), Session(22, 5), Session(23, 10),
        ]);

        // Assert
        Assert.Equal(
            new LoadComparison(TrainingLoadComparisonStatus.Available, 300m, 630m, 300m / 630m),
            state.Comparison);
    }

    [Fact]
    public void Calculate_CountsARecentUnknownSessionTheSameInBothEstimates()
    {
        // Act
        var state = Calculate(
        [
            Session(1, 10, 6000), Session(2, 10, 6000), Session(3, 10, 6000), Session(4, 10, 6000), Session(5, null),
            Session(10, 1, 600), Session(17, 1, 600), Session(24, 1, 600),
        ]);

        // Assert
        Assert.Equal(
            new LoadComparison(TrainingLoadComparisonStatus.Available, 5000m, 1257.5m, 5000m / 1257.5m),
            state.Comparison);
    }

    [Fact]
    public void Calculate_DoesNotCompareWithoutHistoryOlderThanTheBaseline()
    {
        // Act
        var state = TrainingLoadCalculator.Calculate(
            [Session(1, 5), Session(10, 5), Session(17, 5), Session(24, 5)], false, AsOf, TrainingLoadSettings.Default);

        // Assert
        Assert.Equal(Unavailable(TrainingLoadComparisonStatus.ShortHistory), state.Comparison);
        Assert.Equal(300m, state.Recent.KnownLoad);
    }

    [Theory]
    [InlineData(new[] { 1, 2, 3, 10, 11 }, TrainingLoadComparisonStatus.TooFewActiveWeeks)]
    [InlineData(new[] { 1, 10, 24 }, TrainingLoadComparisonStatus.Available)]
    public void Calculate_NeedsSessionsInThreeOfTheFourWeeks(int[] daysAgo, TrainingLoadComparisonStatus expected)
    {
        // Act
        var state = Calculate(daysAgo.Select(days => Session(days, 5)).ToArray());

        // Assert
        Assert.Equal(expected, state.Comparison.Status);
    }

    [Theory]
    [InlineData(4, 1, TrainingLoadComparisonStatus.Available)]
    [InlineData(3, 1, TrainingLoadComparisonStatus.LowRecentCoverage)]
    [InlineData(0, 1, TrainingLoadComparisonStatus.LowRecentCoverage)]
    public void Calculate_NeedsAKnownLoadForEightyPercentOfTheRecentSessions(
        int known, int unknown, TrainingLoadComparisonStatus expected)
    {
        // Arrange
        var recent = Enumerable.Range(0, known + unknown).Select(index => Session(1, index < known ? 5 : null));
        var older = new[] { 8, 9, 10, 15, 16, 17, 22, 23, 24 }.Select(days => Session(days, 5));

        // Act
        var state = Calculate(recent.Concat(older).ToArray());

        // Assert
        Assert.Equal(expected, state.Comparison.Status);
    }

    [Fact]
    public void Calculate_NeedsAKnownLoadForEightyPercentOfTheBaselineSessions()
    {
        // Act
        var state = Calculate([Session(1, 5), Session(10, null), Session(17, 5), Session(24, 5)]);

        // Assert
        Assert.Equal(Unavailable(TrainingLoadComparisonStatus.LowBaselineCoverage), state.Comparison);
    }

    [Fact]
    public void Calculate_HasNoRatioWhenEveryRatingIsZero()
    {
        // Act
        var state = Calculate([Session(1, 0), Session(10, 0), Session(17, 0)]);

        // Assert
        Assert.Equal(Unavailable(TrainingLoadComparisonStatus.NoBaselineLoad), state.Comparison);
    }

    [Fact]
    public void Calculate_CountsFailureSetsPerSessionAndPerExercise()
    {
        // Arrange
        var recent = Session(1, null) with { Sets = [Set(Squat, 0), Set(Bench, 0), Set(Bench, 1), Set(Bench, null)] };
        var older = Session(10, 5) with { Sets = [Set(Squat, 2), Set(Bench, 0), Set(Bench, 0), Set(Bench, 3)] };
        var outside = Session(30, 5) with { Sets = [Set(Bench, 0)] };

        // Act
        var state = Calculate([recent, older, outside]);

        // Assert
        Assert.Equal([new FailureCount(4, 2, 0), new FailureCount(4, 2, 1)], state.SessionsOldestFirst.Select(session => session.Failures));
        Assert.Equal(new FailureCount(4, 2, 1), state.Recent.Failures);
        Assert.Equal(new FailureCount(8, 4, 1), state.Baseline.Failures);
        Assert.Equal(
            [
                new ExerciseFailureCount(Bench, new FailureCount(3, 1, 1), new FailureCount(6, 3, 1)),
                new ExerciseFailureCount(Squat, new FailureCount(1, 1, 0), new FailureCount(2, 1, 0)),
            ],
            state.ExerciseFailures);
    }

    [Fact]
    public void Calculate_CountsSessionsWithAnEarlyLimitOnceAndOncePerExercise()
    {
        // Arrange
        var recent = Session(1, null) with { Sets = [EarlyLimit(Bench), EarlyLimit(Bench), Set(Bench, 0), EarlyLimit(Squat)] };
        var older = Session(10, 5) with { Sets = [EarlyLimit(Bench), Set(Squat, 0)] };
        var outside = Session(30, 5) with { Sets = [EarlyLimit(Bench)] };

        // Act
        var state = Calculate([recent, older, outside]);

        // Assert
        Assert.Equal([1, 1], state.SessionsOldestFirst.Select(session => session.Failures.EarlyLimitSessionCount).Order());
        Assert.Equal(1, state.Recent.Failures.EarlyLimitSessionCount);
        Assert.Equal(2, state.Baseline.Failures.EarlyLimitSessionCount);
        Assert.Equal(
            [
                new ExerciseFailureCount(Bench, new FailureCount(3, 3, 0, 1), new FailureCount(4, 4, 0, 2), 2),
                new ExerciseFailureCount(Squat, new FailureCount(1, 1, 0, 1), new FailureCount(2, 2, 0, 1), 1),
            ],
            state.ExerciseFailures);
    }

    private static TrainingLoadState Calculate(IReadOnlyList<TrainingLoadSession> sessions) =>
        TrainingLoadCalculator.Calculate(sessions, true, AsOf, TrainingLoadSettings.Default);

    private static TrainingLoadSession Session(int daysAgo, int? rpe, int recordedSeconds = 3600, int? correctedSeconds = null) =>
        Session(TimeSpan.FromDays(daysAgo), rpe, recordedSeconds, correctedSeconds);

    private static TrainingLoadSession Session(TimeSpan age, int? rpe, int recordedSeconds = 3600, int? correctedSeconds = null) =>
        new(Guid.CreateVersion7(), AsOf - age, rpe, recordedSeconds, correctedSeconds, []);

    private static TrainingLoadSet Set(Guid exerciseId, int? repsInReserve) => new(exerciseId, repsInReserve);

    private static TrainingLoadSet EarlyLimit(Guid exerciseId) => new(exerciseId, 0, true);

    private static LoadComparison Unavailable(TrainingLoadComparisonStatus status) => new(status, null, null, null);
}
