using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class OneRepMaxFormulaTests
{
    [Theory]
    [InlineData(100, 1, 100)]
    [InlineData(100, 3, 110)]
    [InlineData(100, 6, 120)]
    [InlineData(60, 15, 90)]
    public void Estimate_AppliesEpley_AndReturnsTheWeightForASingleRep(int weightKg, int repsToFailure, int expectedKg)
    {
        // Act
        var oneRepMax = OneRepMaxFormula.Estimate(weightKg, repsToFailure);

        // Assert
        Assert.Equal((decimal)expectedKg, oneRepMax);
    }

    [Theory]
    [InlineData(120, 5, 1, 100)]
    [InlineData(110, 3, 0, 100)]
    [InlineData(100, 1, 0, 100)]
    [InlineData(90, 12, 3, 60)]
    public void LoadFor_ReturnsTheLoadForTheTargetRepsAndRepsInReserve(int oneRepMaxKg, int reps, int repsInReserve, int expectedKg)
    {
        // Act
        var load = OneRepMaxFormula.LoadFor(oneRepMaxKg, reps, repsInReserve);

        // Assert
        Assert.Equal((decimal)expectedKg, load);
    }

    [Theory]
    [InlineData(2.5)]
    [InlineData(57.5)]
    [InlineData(101.25)]
    [InlineData(2000)]
    public void LoadFor_ReversesTheEstimate_ForEveryRepAndEffortCombination(double weight)
    {
        // Arrange
        var weightKg = (decimal)weight;

        foreach (var reps in Enumerable.Range(1, 30))
        {
            foreach (var repsInReserve in Enumerable.Range(0, 4))
            {
                // Act
                var load = OneRepMaxFormula.LoadFor(OneRepMaxFormula.Estimate(weightKg, reps + repsInReserve), reps, repsInReserve);

                // Assert
                Assert.Equal(weightKg, Math.Round(load, 10));
            }
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, -5)]
    [InlineData(-1, 0)]
    [InlineData(0, 1)]
    [InlineData(10, -5)]
    [InlineData(5, -1)]
    public void LoadFor_Throws_WhenThereAreNoRepsOrTheRepsInReserveAreNegative(int reps, int repsInReserve)
    {
        // Act and Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => OneRepMaxFormula.LoadFor(100m, reps, repsInReserve));
    }

    [Fact]
    public void Estimate_Throws_WhenThereIsLessThanOneRepToFailure()
    {
        // Act and Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => OneRepMaxFormula.Estimate(100m, 0));
    }
}
