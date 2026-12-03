using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class TrendSummarizerTests
{
    private static readonly DateTimeOffset FirstDay = new(2026, 1, 1, 18, 0, 0, TimeSpan.Zero);

    private static readonly ProgressionSettings Settings = new(8, 12, 2.5m);

    [Fact]
    public void Summarize_ReturnsNotEnoughData_WithoutHistory()
    {
        // Act
        var summary = Summarize([], ProgressionReason.NoHistory);

        // Assert
        Assert.Equal((StallTrend.NotEnoughData, 0), (summary.Trend, summary.ComparableExposureCount));
        Assert.Empty(summary.Evidence);
        Assert.Empty(summary.EvidenceExposuresOldestFirst);
    }

    [Fact]
    public void Summarize_DatesTheLatestComparedSessionsOfAStall_LeavingOutLighterOnes()
    {
        // Arrange
        ExerciseSession[] history =
        [
            Session(0, 10), Session(1, 10), Session(2, 10), Session(3, 10),
            Session(4, 6, ProgressionReason.ReducedVolume), Session(5, 10), Session(6, 10),
        ];

        // Act
        var summary = Summarize(history, ProgressionReason.Stalled);

        // Assert
        Assert.Equal((StallTrend.Stalled, 6), (summary.Trend, summary.ComparableExposureCount));
        Assert.Equal([StallEvidence.NoMeaningfulImprovement], summary.Evidence);
        Assert.Equal(
            [FirstDay.AddDays(2), FirstDay.AddDays(3), FirstDay.AddDays(5), FirstDay.AddDays(6)],
            summary.EvidenceExposuresOldestFirst.Select(entry => entry.StartedAt));
    }

    [Fact]
    public void Summarize_DatesOnlyComparableSessions()
    {
        // Arrange
        ExerciseSession[] history =
        [
            Session(0, 10), Session(1, 10), Session(2, 3, weightKg: 120), Session(3, 10), Session(4, 10), Session(5, 10),
        ];

        // Act
        var summary = Summarize(history, ProgressionReason.Stalled);

        // Assert
        Assert.DoesNotContain(FirstDay.AddDays(2), summary.EvidenceExposuresOldestFirst.Select(entry => entry.StartedAt));
        Assert.All(summary.EvidenceExposuresOldestFirst, entry => Assert.Equal(100m, entry.Exposure.WeightKg));
    }

    [Fact]
    public void Summarize_ReportsAFlatRunInsteadOfAStall_WhenTheTargetRaisesTheWeight()
    {
        // Arrange
        ExerciseSession[] history = [.. Enumerable.Range(0, 5).Select(day => Session(day, 12))];

        // Act
        var summary = Summarize(history, ProgressionReason.IncreaseWeight);

        // Assert
        Assert.Equal(StallTrend.Flat, summary.Trend);
        Assert.Equal(4, summary.EvidenceExposuresOldestFirst.Count);
    }

    [Fact]
    public void Summarize_StartsAgainAfterADeload()
    {
        // Arrange
        ExerciseSession[] history = [.. Enumerable.Range(0, 6).Select(day => Session(day, 10))];

        // Act
        var summary = Summarize(history, ProgressionReason.AddRep, FirstDay.AddDays(4));

        // Assert
        Assert.Equal((StallTrend.NotEnoughData, 2), (summary.Trend, summary.ComparableExposureCount));
        Assert.Empty(summary.EvidenceExposuresOldestFirst);
        Assert.Equal(FirstDay.AddDays(4), summary.RestartedAt);
    }

    [Fact]
    public void Summarize_LeavesTheRestartOut_OnceEnoughSessionsFollowIt()
    {
        // Arrange
        ExerciseSession[] history = [.. Enumerable.Range(0, 8).Select(day => Session(day, 10))];

        // Act
        var summary = Summarize(history, ProgressionReason.Stalled, FirstDay.AddDays(2));

        // Assert
        Assert.Equal(StallTrend.Stalled, summary.Trend);
        Assert.Null(summary.RestartedAt);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void Summarize_NamesTheRestart_OnlyWhileTooFewSessionsFollowIt(int sessionsAfterTheRestart, bool isNamed)
    {
        // Arrange
        ExerciseSession[] history = [.. Enumerable.Range(0, 4 + sessionsAfterTheRestart).Select(day => Session(day, 10))];

        // Act
        var summary = Summarize(history, ProgressionReason.AddRep, FirstDay.AddDays(4));

        // Assert
        Assert.Equal(isNamed ? FirstDay.AddDays(4) : null, summary.RestartedAt);
    }

    [Fact]
    public void Summarize_LeavesTheRestartOut_WhenALaterLoadChangeLeavesTooFewComparableSessions()
    {
        // Arrange
        ExerciseSession[] history =
        [
            .. Enumerable.Range(0, 7).Select(day => Session(day, 10)),
            Session(7, 5, weightKg: 110),
        ];

        // Act
        var summary = Summarize(history, ProgressionReason.Hold, FirstDay.AddDays(1));

        // Assert
        Assert.Equal((StallTrend.NotEnoughData, 1), (summary.Trend, summary.ComparableExposureCount));
        Assert.Null(summary.RestartedAt);
    }

    private static ExerciseSession Session(int day, int reps, ProgressionReason? served = null, decimal weightKg = 100) =>
        new(FirstDay.AddDays(day), Enumerable.Repeat(new LoggedSet(reps, weightKg, 2), 3).ToArray(), served);

    private static TrendSummary Summarize(
        ExerciseSession[] history, ProgressionReason reason, DateTimeOffset? trendRestartsAt = null) => TrendSummarizer.Summarize(
        Settings, StrengthStateCalculator.Calculate(history, StrengthStateSettings.Default, trendRestartsAt), reason);
}
