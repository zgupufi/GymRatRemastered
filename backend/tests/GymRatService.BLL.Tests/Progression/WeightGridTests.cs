using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class WeightGridTests
{
    [Theory]
    [InlineData(56.25, 62.5, 2.5, 57.5)]
    [InlineData(68.75, 62.5, 2.5, 67.5)]
    [InlineData(91.08, 101.2, 2.5, 91.2)]
    [InlineData(100, 107.5, 5, 102.5)]
    [InlineData(65, 63.498, 2.268, 65.766)]
    public void Round_SnapsToTheGridOfTheLastWeight_WithTiesTowardIt(double weightKg, double anchorKg, double stepKg, double expectedKg)
    {
        // Act
        var rounded = WeightGrid.Round((decimal)weightKg, (decimal)anchorKg, (decimal)stepKg);

        // Assert
        Assert.Equal((decimal)expectedKg, rounded);
    }

    [Theory]
    [InlineData(97.5, 107.5, 5, 97.5)]
    [InlineData(96, 107.5, 5, 97.5)]
    [InlineData(59, 63.498, 2.268, 61.230)]
    public void Ceiling_RoundsUpOnTheGridOfTheLastWeight(double weightKg, double anchorKg, double stepKg, double expectedKg)
    {
        // Act
        var rounded = WeightGrid.Ceiling((decimal)weightKg, (decimal)anchorKg, (decimal)stepKg);

        // Assert
        Assert.Equal((decimal)expectedKg, rounded);
    }
}
