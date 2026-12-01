using System.Globalization;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class StallDetectorTests
{
    private static readonly DateTimeOffset FirstDay = new(2026, 1, 1, 18, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("", StallTrend.NotEnoughData)]
    [InlineData("100x10@2", StallTrend.NotEnoughData)]
    [InlineData("100x10@2 100x10@2", StallTrend.NotEnoughData)]
    [InlineData("100x10@2 100x10@2 100x10@2", StallTrend.Flat)]
    [InlineData("100x10@2 100x10@2 100x10@2 100x10@2", StallTrend.Stalled)]
    [InlineData("100x10@2 100x11@2 100x11@2 100x11@2", StallTrend.Progressing)]
    [InlineData("100x10@2 100x11@2 100x11@2 100x11@2 100x11@2", StallTrend.Stalled)]
    [InlineData("100x10@1 100x10@2 100x10@2", StallTrend.Progressing)]
    [InlineData("100x10@2 100x10@2 100x10@2 100x11@2", StallTrend.Progressing)]
    [InlineData("100x10@2 102.5x10@2 102.5x10@2", StallTrend.Progressing)]
    [InlineData("100x10@2 100x10@2 100x10@2 102.5x10@2", StallTrend.Progressing)]
    [InlineData("100x12@2 100x12@2 100x12@2 102.5x8@2", StallTrend.NotEnoughData)]
    [InlineData("100x10@1 100x10@1 100x9@1", StallTrend.Declining)]
    [InlineData("100x10@1 100x9@1 100x8@1", StallTrend.Stalled)]
    [InlineData("100x10@1 100x8@0 100x8@0", StallTrend.Stalled)]
    [InlineData("100x10@2 100x10@2 100x10@2 100x8@0", StallTrend.Declining)]
    [InlineData("100x10@2 100x9@2 100x8@2", StallTrend.Declining)]
    [InlineData("100x10@2 100x9@2 100x8@2 100x8@2", StallTrend.Stalled)]
    [InlineData("100x10@1 100x8@1 100x9@1", StallTrend.Progressing)]
    [InlineData("100x10@1 100x12@1 100x10@1 100x10@1", StallTrend.Progressing)]
    [InlineData("100x10 100x9 100x8", StallTrend.Declining)]
    [InlineData("100x10@3 100x10@3 100x10@3 100x10@3 100x10@3", StallTrend.Flat)]
    [InlineData("100x10 100x10 100x10 100x10 100x10", StallTrend.Flat)]
    [InlineData("100x10 100x10 100x10 100x10@2", StallTrend.Flat)]
    [InlineData("100x10@2 100x10@2 100x10@2 100x10", StallTrend.Flat)]
    [InlineData("100x10 100x10@2 100x10@2 100x10@2", StallTrend.Stalled)]
    [InlineData("0x15@1 0x15@1 0x15@1 0x15@1", StallTrend.Stalled)]
    [InlineData("0x15@1 0x15@1 0x15@1 0x16@1", StallTrend.Progressing)]
    [InlineData("0x15@1 0x15@1 0x15@1 10x15@1", StallTrend.NotEnoughData)]
    [InlineData("100x5@2 100x5@2 80x12@2", StallTrend.NotEnoughData)]
    [InlineData("105x10@2 105x10@2 100x10@2 100x10@2 100x10@2", StallTrend.Flat)]
    [InlineData("100x10@0 100x10@0 100x10@3 100x10@3", StallTrend.NotEnoughData)]
    [InlineData("100x10@2 102.5x9@2 102.5x9@2 102.5x9@2", StallTrend.Stalled)]
    public void Detect_ClassifiesTheTrend(string history, StallTrend trend)
    {
        // Act
        var assessment = StallDetector.Detect(Exposures(history), StallDetectionSettings.Default);

        // Assert
        Assert.Equal(trend, assessment.Trend);
    }

    [Theory]
    [InlineData("100x10@2 100x10@2 100x10@2 100x10@2", new[] { StallEvidence.NoMeaningfulImprovement })]
    [InlineData("100x10@1 100x9@1 100x8@1", new[] { StallEvidence.RepeatedHighEffortDeclines })]
    [InlineData("100x10 100x10 100x10 100x10", new[] { StallEvidence.NoMeaningfulImprovement, StallEvidence.NotEnoughEffortData })]
    [InlineData("100x10@2 100x11@2 100x12@2", new StallEvidence[0])]
    public void Detect_ExplainsTheTrend(string history, StallEvidence[] evidence)
    {
        // Act
        var assessment = StallDetector.Detect(Exposures(history), StallDetectionSettings.Default);

        // Assert
        Assert.Equal(evidence, assessment.Evidence);
    }

    [Fact]
    public void Detect_ReturnsOnlyTheExposuresComparableToTheLatest()
    {
        // Act
        var assessment = StallDetector.Detect(Exposures("100x5@2 100x10@2 80x15@2 100x10@2"), StallDetectionSettings.Default);

        // Assert
        Assert.Equal([5, 10, 10], assessment.ComparableExposuresOldestFirst.Select(exposure => exposure.TypicalReps));
    }

    [Theory]
    [InlineData(31, StallTrend.Progressing)]
    [InlineData(30, StallTrend.Stalled)]
    public void Detect_CountsOneMoreRepInAnySetAsProgress_WhenTheTypicalSetIsUnchanged(int latestTotalReps, StallTrend trend)
    {
        // Arrange
        var flat = Exposures("100x10@2 100x10@2 100x10@2 100x10@2");
        TrendExposure[] exposures = [.. flat.Take(3), flat[3] with { TotalReps = latestTotalReps }];

        // Act
        var assessment = StallDetector.Detect(exposures, StallDetectionSettings.Default);

        // Assert
        Assert.Equal(trend, assessment.Trend);
    }

    [Fact]
    public void Detect_FollowsTheConfiguredNumberOfFlatExposures()
    {
        // Arrange
        var settings = StallDetectionSettings.Default with { FlatExposures = 3 };

        // Act
        var assessment = StallDetector.Detect(Exposures("100x10@2 100x10@2 100x10@2"), settings);

        // Assert
        Assert.Equal(StallTrend.Stalled, assessment.Trend);
    }

    private static TrendExposure[] Exposures(string history) =>
        history.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select((text, index) =>
            {
                var parts = text.Split('x', '@');
                var weightKg = decimal.Parse(parts[0], CultureInfo.InvariantCulture);
                var reps = int.Parse(parts[1], CultureInfo.InvariantCulture);
                int? repsInReserve = parts.Length > 2 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : null;

                return new TrendExposure(FirstDay.AddDays(index * 3), weightKg, reps, repsInReserve, 3, reps * 3);
            })
            .ToArray();
}
