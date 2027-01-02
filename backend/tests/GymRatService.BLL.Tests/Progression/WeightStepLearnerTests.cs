using GymRatService.Common.Constants;
using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class WeightStepLearnerTests
{
    private static readonly DateTimeOffset FirstDay = new(2026, 12, 10, 18, 0, 0, TimeSpan.Zero);

    private static readonly WeightStepSettings Settings = WeightStepSettings.Default;

    [Theory]
    [InlineData(Equipment.Barbell)]
    [InlineData(Equipment.Dumbbells)]
    [InlineData(Equipment.Machine)]
    [InlineData(Equipment.Cable)]
    [InlineData(Equipment.Bodyweight)]
    [InlineData(Equipment.Bench)]
    public void DefaultStep_AgreesWithTheSharedWeightStepTable(Equipment equipment)
    {
        // Act
        var step = Settings.DefaultStep(equipment, 100, WeightUnit.Kilograms);

        // Assert
        Assert.Equal(WeightSteps.ForEquipment(equipment), step);
    }

    [Theory]
    [InlineData(Equipment.Machine, 110, 5)]
    [InlineData(Equipment.Cable, 40, 5)]
    [InlineData(Equipment.Barbell, 100, 2.5)]
    [InlineData(Equipment.Dumbbells, 8, 1)]
    [InlineData(Equipment.Dumbbells, 10, 2)]
    [InlineData(Equipment.Bodyweight, 10, 1.25)]
    [InlineData(Equipment.Bench, 10, 1.25)]
    public void Learn_UsesTheEquipmentDefault_WithoutChanges(Equipment equipment, double weightKg, double expectedKg)
    {
        // Arrange
        var sessions = Sessions((decimal)weightKg);

        // Act
        var step = WeightStepLearner.Learn(equipment, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal((decimal)expectedKg, step);
    }

    [Fact]
    public void Learn_UsesTheEquipmentDefault_WithoutHistory()
    {
        // Act
        var step = WeightStepLearner.Learn(Equipment.Dumbbells, WeightUnit.Kilograms, [], null, Settings);

        // Assert
        Assert.Equal(2m, step);
    }

    [Fact]
    public void Learn_KeepsTheSmallerJump_WhenChangesMixSingleAndDoubleSteps()
    {
        // Arrange
        var sessions = Sessions(40, 45, 55, 60, 70);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Cable, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(5m, step);
    }

    [Fact]
    public void Learn_LearnsTwoKilograms_FromSteadyDumbbellJumps()
    {
        // Arrange
        var sessions = Sessions(8, 10, 12, 14, 16);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Dumbbells, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(2m, step);
    }

    [Fact]
    public void Learn_LearnsASmallerStep_AfterThreeAgreeingChanges()
    {
        // Arrange
        var sessions = Sessions(100, 102.5m, 105, 107.5m);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Machine, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(2.5m, step);
    }

    [Fact]
    public void Learn_KeepsTheDefault_WhenTwoChangesPointToASmallerStep()
    {
        // Arrange
        var sessions = Sessions(100, 102.5m, 105);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Machine, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(5m, step);
    }

    [Fact]
    public void Learn_LearnsALargerStep_AfterTwoAgreeingChanges()
    {
        // Arrange
        var sessions = Sessions(100, 105, 110);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Barbell, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(5m, step);
    }

    [Fact]
    public void Learn_IgnoresATypo_BetweenEqualSets()
    {
        // Arrange
        var sessions = new[] { Session(FirstDay, 110, 108, 110), Session(FirstDay.AddDays(2), 110, 110, 110) };

        // Act
        var step = WeightStepLearner.Learn(Equipment.Machine, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(5m, step);
    }

    [Fact]
    public void Learn_KeepsTheStep_WhenOneOddChangeIsAmongManyRegularOnes()
    {
        // Arrange
        var sessions = Sessions(20, 25, 30, 35, 40, 45, 47.5m);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Cable, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(5m, step);
    }

    [Fact]
    public void Learn_IgnoresSessionsBeforeTheCutover()
    {
        // Arrange
        var before = Settings.LearnFrom.AddDays(-10);
        var sessions = Enumerable.Range(0, 5).Select(index => Session(before.AddDays(index), 100 + index * 1.25m)).ToArray();

        // Act
        var step = WeightStepLearner.Learn(Equipment.Machine, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(5m, step);
    }

    [Fact]
    public void Learn_OnlyCountsTheLatestSessionWindow()
    {
        // Arrange
        var old = Enumerable.Range(0, 4).Select(index => Session(FirstDay.AddDays(index), 100 + index * 2.5m));
        var recent = Enumerable.Range(0, 8).Select(index => Session(FirstDay.AddDays(10 + index), 110 + index * 5m));
        var sessions = old.Concat(recent).ToArray();

        // Act
        var step = WeightStepLearner.Learn(Equipment.Machine, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(5m, step);
    }

    [Fact]
    public void Learn_KeepsAChosenStep_UntilThreeLaterChangesDisagree()
    {
        // Arrange
        var chosen = new ChosenWeightStep(2.5m, FirstDay.AddDays(3));
        var sessions = Sessions(100, 105, 110, 115, 120);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Machine, WeightUnit.Kilograms, sessions, chosen, Settings);

        // Assert
        Assert.Equal(2.5m, step);
    }

    [Fact]
    public void Learn_ReplacesAChosenStep_WhenThreeLaterChangesDisagree()
    {
        // Arrange
        var chosen = new ChosenWeightStep(2.5m, FirstDay);
        var sessions = Sessions(100, 105, 110, 115);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Machine, WeightUnit.Kilograms, sessions, chosen, Settings);

        // Assert
        Assert.Equal(5m, step);
    }

    [Fact]
    public void Learn_LearnsInPounds_AndReturnsTheExactKilograms()
    {
        // Arrange
        var sessions = Sessions(Kilograms(100), Kilograms(110), Kilograms(120));

        // Act
        var step = WeightStepLearner.Learn(Equipment.Barbell, WeightUnit.Pounds, sessions, null, Settings);

        // Assert
        Assert.Equal(4.5359m, step);
    }

    [Theory]
    [InlineData(Equipment.Machine, 100, 4.5359)]
    [InlineData(Equipment.Barbell, 100, 2.2680)]
    [InlineData(Equipment.Dumbbells, 15, 1.1340)]
    [InlineData(Equipment.Dumbbells, 30, 2.2680)]
    [InlineData(Equipment.Bench, 30, 1.1340)]
    public void Learn_UsesPoundDefaults_ForPoundUsers(Equipment equipment, double pounds, double expectedKg)
    {
        // Arrange
        var sessions = Sessions(Kilograms((decimal)pounds));

        // Act
        var step = WeightStepLearner.Learn(equipment, WeightUnit.Pounds, sessions, null, Settings);

        // Assert
        Assert.Equal((decimal)expectedKg, step);
    }

    [Fact]
    public void Learn_KeepsTheDefault_WhenATypoSitsBetweenRegularJumps()
    {
        // Arrange
        var sessions = new[]
        {
            Session(FirstDay, 105),
            Session(FirstDay.AddDays(2), 110, 108, 110),
            Session(FirstDay.AddDays(4), 115),
            Session(FirstDay.AddDays(6), 120),
            Session(FirstDay.AddDays(8), 125),
        };

        // Act
        var step = WeightStepLearner.Learn(Equipment.Machine, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(5m, step);
    }

    [Fact]
    public void Learn_KeepsTheDefault_WhenOneOddJumpFollowsRegularOnes()
    {
        // Arrange
        var sessions = Sessions(100, 102.5m, 105, 107.5m, 109.5m);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Barbell, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(2.5m, step);
    }

    [Theory]
    [InlineData(2, 1.1340)]
    [InlineData(1, 0.4536)]
    public void Learn_RoundsAChosenSmallerStep_DownToAPoundStep(double chosenKg, double expectedKg)
    {
        // Arrange
        var chosen = new ChosenWeightStep((decimal)chosenKg, FirstDay);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Barbell, WeightUnit.Pounds, [], chosen, Settings);

        // Assert
        Assert.Equal((decimal)expectedKg, step);
    }

    [Fact]
    public void Learn_SnapsAChosenKilogramStep_ToAPoundCandidate()
    {
        // Arrange
        var chosen = new ChosenWeightStep(2.5m, FirstDay);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Barbell, WeightUnit.Pounds, [], chosen, Settings);

        // Assert
        Assert.Equal(2.2680m, step);
    }

    [Fact]
    public void Learn_IgnoresWarmUpsLoggedBeforeTheWorkingSets_ForABarbell()
    {
        // Arrange
        ExerciseSession[] sessions = [Session(FirstDay, 20, 40, 60, 60, 60)];

        // Act
        var step = WeightStepLearner.Learn(Equipment.Barbell, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(2.5m, step);
    }

    [Fact]
    public void Learn_IgnoresWarmUpsLoggedBeforeTheWorkingSets_ForDumbbells()
    {
        // Arrange
        ExerciseSession[] sessions = [Session(FirstDay, 10, 15, 20, 20, 20)];

        // Act
        var step = WeightStepLearner.Learn(Equipment.Dumbbells, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(2m, step);
    }

    [Fact]
    public void Learn_KeepsTheChosenStep_WhenOneSessionHasAWarmUpRamp()
    {
        // Arrange
        ExerciseSession[] sessions = [Session(FirstDay, 40, 60, 80, 100, 100, 100)];
        var chosen = new ChosenWeightStep(1.25m, Settings.LearnFrom);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Barbell, WeightUnit.Kilograms, sessions, chosen, Settings);

        // Assert
        Assert.Equal(1.25m, step);
    }

    [Fact]
    public void Learn_KeepsTheDefault_WhenAHeavyAndALightDayAlternate()
    {
        // Arrange
        var sessions = Sessions(100, 80, 100, 80, 100);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Barbell, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(2.5m, step);
    }

    [Fact]
    public void Learn_StillLearnsFiveKilograms_FromSteadyJumpsOfFive()
    {
        // Arrange
        var sessions = Sessions(60, 65, 70);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Barbell, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(5m, step);
    }

    [Fact]
    public void Learn_KeepsTheDefault_WhenAHeavyAndALightDayAreOnlyTenKilogramsApart()
    {
        // Arrange
        var sessions = Sessions(100, 90, 100, 90);

        // Act
        var step = WeightStepLearner.Learn(Equipment.Barbell, WeightUnit.Kilograms, sessions, null, Settings);

        // Assert
        Assert.Equal(2.5m, step);
    }

    [Fact]
    public void Learn_KeepsTheDefaultInPounds_WhenAHeavyAndALightDayAreFortyPoundsApart()
    {
        // Arrange
        var sessions = Sessions(Kilograms(225), Kilograms(185), Kilograms(225), Kilograms(185));

        // Act
        var step = WeightStepLearner.Learn(Equipment.Barbell, WeightUnit.Pounds, sessions, null, Settings);

        // Assert
        Assert.Equal(Math.Round(5m / WeightStepSettings.PoundsPerKilogram, 4), step);
    }

    private static decimal Kilograms(decimal pounds) => Math.Round(pounds / WeightStepSettings.PoundsPerKilogram / 0.25m) * 0.25m;

    private static ExerciseSession[] Sessions(params decimal[] topWeights) =>
        topWeights.Select((weightKg, index) => Session(FirstDay.AddDays(index * 2), weightKg, weightKg)).ToArray();

    private static ExerciseSession Session(DateTimeOffset startedAt, params decimal[] weights) =>
        new(startedAt, weights.Select(weightKg => new LoggedSet(8, weightKg, 2)).ToArray());
}
