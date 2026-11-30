using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class RollingStrengthCalculatorTests
{
    [Fact]
    public void NoExposuresHaveNoEstimate()
    {
        var state = RollingStrengthCalculator.Calculate([]);

        Assert.Null(state.EstimateKg);
        Assert.Equal(StrengthConfidence.Low, state.Confidence);
        Assert.Equal(StrengthConfidenceReason.NoLoadEstimate, state.ConfidenceReason);
        Assert.Empty(state.Points);
        Assert.Equal(0, state.ExposureCount);
        Assert.Equal(0, state.RirZeroSetCount);
    }

    [Fact]
    public void IncludesAHeavyTopSetAndWeightsEachWorkingSetByQuality()
    {
        var state = RollingStrengthCalculator.Calculate([
            Session(1, new LoggedSet(5, 60m, 0), new LoggedSet(5, 100m, 0),
                new LoggedSet(10, 110m, 2), new LoggedSet(5, 112m, null), new LoggedSet(5, 80m, 0)),
        ]);

        var highSetTotal = OneRepMaxFormula.Estimate(100m, 5) + OneRepMaxFormula.Estimate(110m, 12);
        var lowSet = OneRepMaxFormula.Estimate(112m, 5);
        Assert.Equal((3 * highSetTotal + lowSet) / 7, state.EstimateKg);
        Assert.Equal(StrengthConfidence.Low, state.Confidence);
        Assert.Equal(StrengthConfidenceReason.LimitedHistory, state.ConfidenceReason);
        Assert.Equal(3, state.RirZeroSetCount);
    }

    [Fact]
    public void GivesMoreWeightToTheMoreRecentOfTwoSessions()
    {
        var state = RollingStrengthCalculator.Calculate([Session(2, 105m), Session(1, 90m)]);

        var recent = OneRepMaxFormula.Estimate(105m, 6);
        var earlier = OneRepMaxFormula.Estimate(90m, 6);
        Assert.Equal((recent + 0.8m * earlier) / 1.8m, state.EstimateKg);
        Assert.Equal(StrengthConfidence.Medium, state.Confidence);
        Assert.Equal([1, 2], state.Points.Select(point => point.StartedAt.Day));
    }

    [Theory]
    [InlineData(1, 6)]
    [InlineData(8, 8)]
    [InlineData(25, 10)]
    public void TakesOnlyTheMostRecentFinishedExposuresWithinTheConfiguredBounds(int requestedWindow, int expectedCount)
    {
        var history = Enumerable.Range(1, 12).Select(day => Session(day, 100m)).Reverse().ToArray();
        var state = RollingStrengthCalculator.Calculate(history, RollingStrengthSettings.Default with { WindowSize = requestedWindow });

        Assert.Equal(expectedCount, state.ExposureCount);
        Assert.Equal(12 - expectedCount + 1, state.Points[0].StartedAt.Day);
        Assert.Equal(12, state.Points[^1].StartedAt.Day);
        Assert.Equal(StrengthConfidence.High, state.Confidence);
    }

    [Fact]
    public void LimitsAnOutliersEffectAndPreservesTheOriginalTrendPoint()
    {
        var state = RollingStrengthCalculator.Calculate([Session(1, 100m), Session(2, 100m), Session(3, 300m)]);

        Assert.Equal(OneRepMaxFormula.Estimate(300m, 6), state.Points[^1].EstimateKg);
        Assert.InRange(state.EstimateKg!.Value, 120m, 134m);
    }

    [Fact]
    public void NoRirKeepsALowConfidenceLoadEstimate()
    {
        var history = Enumerable.Range(1, 6).Select(day => Session(day, new LoggedSet(5, 100m, null))).ToArray();
        var state = RollingStrengthCalculator.Calculate(history);

        Assert.Equal(OneRepMaxFormula.Estimate(100m, 5), state.EstimateKg);
        Assert.Equal(StrengthConfidence.Low, state.Confidence);
        Assert.Equal(StrengthConfidenceReason.NoRirEvidence, state.ConfidenceReason);
        Assert.Equal(6, state.ExposureCount);
        Assert.Equal(0, state.RirZeroSetCount);
    }

    [Fact]
    public void RirLowerBoundsAloneCannotProduceHighConfidence()
    {
        var history = Enumerable.Range(1, 6).Select(day => Session(day, new LoggedSet(5, 100m, 3))).ToArray();
        var state = RollingStrengthCalculator.Calculate(history);

        Assert.True(state.EstimateKg > 0);
        Assert.Equal(StrengthConfidence.Medium, state.Confidence);
        Assert.Equal(StrengthConfidenceReason.LimitedExactEvidence, state.ConfidenceReason);
    }

    [Fact]
    public void BodyweightExposuresAreKeptWithoutAWeightedEstimate()
    {
        var state = RollingStrengthCalculator.Calculate([Session(1, new LoggedSet(8, 0m, 0))]);

        Assert.Null(state.EstimateKg);
        Assert.Null(Assert.Single(state.Points).EstimateKg);
        Assert.Equal(1, state.ExposureCount);
        Assert.Equal(1, state.RirZeroSetCount);
    }

    private static StrengthSession Session(int day, decimal load) => Session(day, new LoggedSet(5, load, 1));

    private static StrengthSession Session(int day, params LoggedSet[] sets) =>
        new(new DateTimeOffset(2026, 11, day, 18, 0, 0, TimeSpan.Zero), sets);
}
