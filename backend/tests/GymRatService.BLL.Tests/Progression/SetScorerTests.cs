using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class SetScorerTests
{
    [Theory]
    [InlineData(1, 0, SetQuality.Medium)]
    [InlineData(2, 0, SetQuality.Medium)]
    [InlineData(3, 0, SetQuality.High)]
    [InlineData(3, 2, SetQuality.High)]
    [InlineData(10, 0, SetQuality.High)]
    [InlineData(10, 2, SetQuality.High)]
    [InlineData(8, 1, SetQuality.High)]
    [InlineData(8, 3, SetQuality.Medium)]
    [InlineData(11, 2, SetQuality.Medium)]
    [InlineData(12, 2, SetQuality.Medium)]
    [InlineData(13, 2, SetQuality.Low)]
    [InlineData(13, 3, SetQuality.Low)]
    [InlineData(2, 3, SetQuality.Medium)]
    [InlineData(3, 3, SetQuality.Medium)]
    [InlineData(12, 3, SetQuality.Medium)]
    [InlineData(13, null, SetQuality.Low)]
    [InlineData(8, null, SetQuality.Low)]
    [InlineData(2, null, SetQuality.Low)]
    [InlineData(11, null, SetQuality.Low)]
    [InlineData(8, -1, SetQuality.Low)]
    [InlineData(8, 4, SetQuality.Low)]
    public void Score_GivesTheLowestQualityThatAppliesToTheRepsAndEffort(int reps, int? repsInReserve, SetQuality expected)
    {
        // Act
        var scored = SetScorer.Score([new LoggedSet(reps, 100m, repsInReserve)], SetScoringSettings.Default);

        // Assert
        Assert.Equal(expected, Assert.Single(scored).Quality);
    }

    [Theory]
    [InlineData(100, 100, false)]
    [InlineData(100, 97.5, false)]
    [InlineData(100, 90.01, false)]
    [InlineData(100, 90, true)]
    [InlineData(100, 60, true)]
    [InlineData(100, 0, true)]
    [InlineData(100, 105, false)]
    [InlineData(60, 100, false)]
    [InlineData(0, 0, false)]
    [InlineData(0, 20, false)]
    [InlineData(20, 17.5, true)]
    [InlineData(10, 9, true)]
    public void Score_MarksALaterSetAsBackOffOrDrop_WhenItsLoadFallsTenPercentOrMore(double firstKg, double secondKg, bool expected)
    {
        // Act
        var scored = SetScorer.Score([Set(8, (decimal)firstKg, 1), Set(8, (decimal)secondKg, 1)], SetScoringSettings.Default);

        // Assert
        Assert.False(scored[0].IsBackOffOrDrop);
        Assert.Equal(expected, scored[1].IsBackOffOrDrop);
        Assert.Equal(expected ? SetQuality.Low : SetQuality.High, scored[1].Quality);
    }

    [Fact]
    public void Score_ComparesEachSetWithTheHeaviestEarlierSet_NotOnlyThePreviousOne()
    {
        // Act
        var scored = SetScorer.Score([Set(5, 100, 1), Set(6, 95, 1), Set(8, 90, 1), Set(5, 100, 1)], SetScoringSettings.Default);

        // Assert
        Assert.Equal([false, false, true, false], scored.Select(set => set.IsBackOffOrDrop));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Score_DoesNotMeasureBackOffsAgainstAHeavySingleOrDouble(int heavyReps)
    {
        // Act
        var scored = SetScorer.Score([Set(heavyReps, 120, 0), Set(5, 100, 1), Set(5, 100, 1), Set(5, 100, 1)], SetScoringSettings.Default);

        // Assert
        Assert.All(scored, set => Assert.False(set.IsBackOffOrDrop));
        Assert.Equal([SetQuality.Medium, SetQuality.High, SetQuality.High, SetQuality.High], scored.Select(set => set.Quality));
    }

    [Fact]
    public void Score_MeasuresBackOffsAgainstAHeavySet_OnceItHasThreeReps()
    {
        // Act
        var scored = SetScorer.Score([Set(3, 120, 0), Set(5, 100, 1)], SetScoringSettings.Default);

        // Assert
        Assert.True(scored[1].IsBackOffOrDrop);
    }

    [Fact]
    public void Score_UsesTheBackOffThresholdFromTheSettings()
    {
        // Arrange
        var settings = SetScoringSettings.Default with { BackOffLoadDropFraction = 0.2m };

        // Act
        var scored = SetScorer.Score([Set(8, 100, 1), Set(8, 85, 1), Set(8, 80, 1)], settings);

        // Assert
        Assert.Equal([false, false, true], scored.Select(set => set.IsBackOffOrDrop));
    }

    [Theory]
    [InlineData(5, 0, 5, SetEstimateKind.RirAdjusted)]
    [InlineData(5, 1, 6, SetEstimateKind.RirAdjusted)]
    [InlineData(5, 2, 7, SetEstimateKind.RirAdjusted)]
    [InlineData(5, 3, 8, SetEstimateKind.RirAdjustedLowerBound)]
    [InlineData(12, 1, 13, SetEstimateKind.RirAdjusted)]
    public void Score_EstimatesAMaxFromRepsPlusRepsInReserve_WhenEffortWasLogged(int reps, int repsInReserve, int repsToFailure, SetEstimateKind kind)
    {
        // Act
        var estimate = Assert.Single(SetScorer.Score([Set(reps, 90, repsInReserve)], SetScoringSettings.Default)).Estimate;

        // Assert
        Assert.NotNull(estimate);
        Assert.Equal(90m * (30 + repsToFailure) / 30, estimate.ValueKg);
        Assert.Equal(kind, estimate.Kind);
        Assert.False(estimate.IsLowConfidence);
    }

    [Fact]
    public void Score_KeepsASetAboveTwelveRepsRirAdjusted_WhenTheRepLimitIsRaised()
    {
        // Act
        var estimate = Assert.Single(SetScorer.Score([Set(15, 90, 1)], SetScoringSettings.Default with { MaximumRirEstimateReps = 15 })).Estimate;

        // Assert
        Assert.Equal(new SetEstimate(90m * (30 + 16) / 30, SetEstimateKind.RirAdjusted), estimate);
    }

    [Fact]
    public void Score_ReturnsTheWeightItself_WhenRepsPlusRepsInReserveIsOne()
    {
        // Act
        var estimate = Assert.Single(SetScorer.Score([Set(1, 140, 0)], SetScoringSettings.Default)).Estimate;

        // Assert
        Assert.Equal(new SetEstimate(140m, SetEstimateKind.RirAdjusted), estimate);
    }

    [Theory]
    [InlineData(6, null, 108)]
    [InlineData(1, null, 90)]
    [InlineData(6, 4, 108)]
    [InlineData(13, 1, 129)]
    [InlineData(20, 0, 150)]
    public void Score_GivesALowConfidenceRepsAndLoadScore_WhenNoUsableEffortWasLogged(int reps, int? repsInReserve, int expectedKg)
    {
        // Act
        var estimate = Assert.Single(SetScorer.Score([new LoggedSet(reps, 90m, repsInReserve)], SetScoringSettings.Default)).Estimate;

        // Assert
        Assert.NotNull(estimate);
        Assert.Equal((decimal)expectedKg, estimate.ValueKg);
        Assert.Equal(SetEstimateKind.RepsAndLoad, estimate.Kind);
        Assert.True(estimate.IsLowConfidence);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(3)]
    public void Score_GivesNoEstimate_ForASetAtZeroKilograms(int? repsInReserve)
    {
        // Act
        var scored = SetScorer.Score([new LoggedSet(8, 0m, repsInReserve)], SetScoringSettings.Default);

        // Assert
        Assert.Null(Assert.Single(scored).Estimate);
    }

    [Fact]
    public void Score_KeepsTheEstimateOfABackOffSet()
    {
        // Act
        var scored = SetScorer.Score([Set(5, 100, 1), Set(8, 80, 2)], SetScoringSettings.Default);

        // Assert
        Assert.Equal(new SetEstimate(80m * 40 / 30, SetEstimateKind.RirAdjusted), scored[1].Estimate);
    }

    [Fact]
    public void Score_ReturnsEverySetInTheOrderGiven()
    {
        // Arrange
        LoggedSet[] sets = [Set(10, 40, 3), Set(5, 100, 0), Set(12, 70, 2)];

        // Act
        var scored = SetScorer.Score(sets, SetScoringSettings.Default);

        // Assert
        Assert.Equal(sets, scored.Select(set => set.Set));
    }

    [Fact]
    public void Score_ReturnsNothing_WhenThereAreNoSets()
    {
        // Act
        var scored = SetScorer.Score([], SetScoringSettings.Default);

        // Assert
        Assert.Empty(scored);
    }

    private static LoggedSet Set(int reps, decimal weightKg, int repsInReserve) => new(reps, weightKg, repsInReserve);
}
