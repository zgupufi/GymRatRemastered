using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class ProgressEstimatorTests
{
    private static readonly StrengthStateSettings Settings = StrengthStateSettings.Default;

    private static ProgressEstimate? Estimate(params LoggedSet[][] sessions) => ProgressEstimator.Estimate(sessions, Settings);

    [Fact]
    public void Estimate_ReturnsNull_WhenThereAreNoSets()
    {
        // Act
        var estimate = Estimate([]);

        // Assert
        Assert.Null(estimate);
    }

    [Fact]
    public void Estimate_AddsTheRepsInReserveToTheRepsBeforeApplyingEpley()
    {
        // Act
        var estimate = Estimate([new LoggedSet(5, 100, 2)]);

        // Assert
        Assert.Equal(OneRepMaxFormula.Estimate(100, 7), estimate!.ValueKg);
        Assert.False(estimate.IsLowConfidence);
    }

    [Fact]
    public void Estimate_MatchesTheEnginesSetEstimate_ForEveryQualifyingSet()
    {
        // Arrange
        var sets = new[] { new LoggedSet(8, 70, 0), new LoggedSet(6, 80, 1), new LoggedSet(4, 90, 3) };
        var scored = SetScorer.Score(sets, Settings.SetScoring);

        // Act
        var estimate = Estimate(sets);

        // Assert
        Assert.Equal(scored.Max(set => set.Estimate!.ValueKg), estimate!.ValueKg);
    }

    [Fact]
    public void Estimate_IgnoresSetsAboveTwelveReps_WhenAQualifyingSetExists()
    {
        // Act
        var estimate = Estimate([new LoggedSet(20, 80, 0), new LoggedSet(8, 70, 1)]);

        // Assert
        Assert.Equal(new LoggedSet(8, 70, 1), estimate!.BestSet);
        Assert.False(estimate.IsLowConfidence);
    }

    [Fact]
    public void Estimate_IgnoresSetsWithoutRepsInReserve_WhenAQualifyingSetExists()
    {
        // Act
        var estimate = Estimate([new LoggedSet(10, 100, null), new LoggedSet(5, 60, 0)]);

        // Assert
        Assert.Equal(new LoggedSet(5, 60, 0), estimate!.BestSet);
        Assert.False(estimate.IsLowConfidence);
    }

    [Fact]
    public void Estimate_FallsBackToRepsAndLoadAsLowConfidence_WhenNoSetLogsRepsInReserve()
    {
        // Act
        var estimate = Estimate([new LoggedSet(5, 100, null), new LoggedSet(10, 80, null)]);

        // Assert
        Assert.Equal(new LoggedSet(5, 100, null), estimate!.BestSet);
        Assert.Equal(OneRepMaxFormula.Estimate(100, 5), estimate.ValueKg);
        Assert.True(estimate.IsLowConfidence);
    }

    [Fact]
    public void Estimate_ReturnsNull_WhenEverySetIsAboveTwelveReps()
    {
        // Act
        var estimate = Estimate([new LoggedSet(20, 50, 0), new LoggedSet(15, 60, null)]);

        // Assert
        Assert.Null(estimate);
    }

    [Fact]
    public void Estimate_ReturnsNull_WhenEverySetHasNoLoad()
    {
        // Act
        var estimate = Estimate([new LoggedSet(10, 0, 1)]);

        // Assert
        Assert.Null(estimate);
    }

    [Fact]
    public void Estimate_PicksTheBestSetAcrossSessionsOfTheSameDay()
    {
        // Act
        var estimate = Estimate([new LoggedSet(5, 100, 1)], [new LoggedSet(5, 105, 1)]);

        // Assert
        Assert.Equal(new LoggedSet(5, 105, 1), estimate!.BestSet);
    }

    [Fact]
    public void Estimate_PrefersAQualifyingSessionOverAHigherUnqualifiedOne()
    {
        // Act
        var estimate = Estimate([new LoggedSet(5, 200, null)], [new LoggedSet(5, 100, 1)]);

        // Assert
        Assert.Equal(new LoggedSet(5, 100, 1), estimate!.BestSet);
        Assert.False(estimate.IsLowConfidence);
    }

    [Fact]
    public void Estimate_RejectsAnImplausiblyHeavyLoad_TheWayTheEngineDoes()
    {
        // Act
        var estimate = Estimate([new LoggedSet(5, 1000, 0), new LoggedSet(5, 100, 1), new LoggedSet(5, 90, 1)]);

        // Assert
        Assert.Equal(new LoggedSet(5, 100, 1), estimate!.BestSet);
    }
}
