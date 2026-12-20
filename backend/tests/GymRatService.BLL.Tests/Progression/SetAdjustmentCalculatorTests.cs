using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class SetAdjustmentCalculatorTests
{
    private const int Keep = 0;
    private const int Lighter = -1;
    private const int Heavier = 1;

    [Theory]
    [InlineData(2, 2, 10, 2, Heavier)]
    [InlineData(2, 2, 8, 2, Heavier)]
    [InlineData(2, 2, 12, 2, Heavier)]
    [InlineData(2, 2, 10, 3, Heavier)]
    [InlineData(2, 2, 8, 3, Heavier)]
    [InlineData(2, 2, 7, 3, Keep)]
    [InlineData(2, 2, 6, 3, Lighter)]
    [InlineData(2, 2, 10, 1, Keep)]
    [InlineData(2, 2, 8, 1, Lighter)]
    [InlineData(2, 2, 9, 1, Keep)]
    [InlineData(2, 2, 12, 0, Keep)]
    [InlineData(2, 2, 9, 0, Lighter)]
    [InlineData(2, 2, 10, 0, Keep)]
    [InlineData(2, 2, 7, 2, Lighter)]
    [InlineData(1, 3, 10, 3, Heavier)]
    [InlineData(1, 3, 8, 3, Heavier)]
    [InlineData(1, 3, 7, 3, Keep)]
    [InlineData(1, 3, 10, 1, Keep)]
    [InlineData(1, 3, 8, 1, Keep)]
    [InlineData(1, 3, 7, 1, Lighter)]
    [InlineData(1, 3, 6, 2, Lighter)]
    [InlineData(1, 3, 7, 2, Keep)]
    [InlineData(1, 3, 6, 3, Keep)]
    [InlineData(1, 3, 5, 3, Lighter)]
    [InlineData(0, 0, 8, 0, Heavier)]
    [InlineData(0, 0, 13, 0, Heavier)]
    [InlineData(0, 0, 7, 0, Lighter)]
    [InlineData(0, 0, 8, 1, Heavier)]
    [InlineData(0, 0, 6, 1, Lighter)]
    [InlineData(0, 0, 7, 1, Keep)]
    [InlineData(0, 2, 7, 0, Lighter)]
    [InlineData(0, 2, 8, 0, Keep)]
    [InlineData(1, 3, 8, 0, Lighter)]
    [InlineData(1, 3, 9, 0, Keep)]
    [InlineData(1, 3, 11, 0, Keep)]
    public void Triggers_ClassifyASetByRepsPlusRepsInReserveAgainstTheTarget(int rirMin, int rirMax, int reps, int repsInReserve, int expected)
    {
        var plan = SetAdjustmentCalculator.Calculate(new ProgressionSettings(8, 12, 2.5m, rirMin, rirMax), 3);

        var trigger = plan.Triggers.Single(item => item.RepsInReserve == repsInReserve);
        var actual = reps <= trigger.LighterUpToReps ? Lighter : reps >= trigger.HeavierFromReps ? Heavier : Keep;

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Triggers_CoverEveryEffortRatingOnce()
    {
        var plan = SetAdjustmentCalculator.Calculate(new ProgressionSettings(8, 12, 2.5m, 1, 2), 3);

        Assert.Equal(
            [
                new SetAdjustmentTrigger(0, 8, null, true),
                new SetAdjustmentTrigger(1, 7, null, false),
                new SetAdjustmentTrigger(2, 6, 8, false),
                new SetAdjustmentTrigger(3, 5, 8, false),
            ],
            plan.Triggers);
    }

    [Fact]
    public void Triggers_UseTheShortfall_WhenItReachesPastANarrowRepRange()
    {
        var plan = SetAdjustmentCalculator.Calculate(new ProgressionSettings(5, 5, 2.5m, 2, 3), 3);

        Assert.Equal(6, plan.Triggers.Single(item => item.RepsInReserve == 0).LighterUpToReps);
    }

    [Fact]
    public void Triggers_HaveNoLighterRule_WhenNoRepCountCouldFallShort()
    {
        var plan = SetAdjustmentCalculator.Calculate(new ProgressionSettings(1, 5, 2.5m, 0, 0), 3);

        Assert.Equal([null, null, null, null], plan.Triggers.Select(item => item.LighterUpToReps));
        Assert.DoesNotContain(plan.Triggers, item => item.FlagsEarlyLimit);
    }

    [Fact]
    public void EarlyLimit_FollowsTheFailureEffortSetting()
    {
        var plan = SetAdjustmentCalculator.Calculate(
            new ProgressionSettings(8, 12, 2.5m, 2, 2), 3, new SetAdjustmentSettings { FailureRepsInReserve = 1 });

        Assert.Equal([true, true, false, false], plan.Triggers.Select(item => item.FlagsEarlyLimit));
    }

    [Fact]
    public void RatingsAndStepCount_FollowTheirSettings()
    {
        var plan = SetAdjustmentCalculator.Calculate(
            new ProgressionSettings(8, 12, 2.5m),
            3,
            new SetAdjustmentSettings { MinimumRepsInReserve = 1, MaximumRepsInReserve = 2, StepsPerAdjustment = 2, MaximumSingleStepDropFraction = 0.5m });

        Assert.Equal([1, 2], plan.Triggers.Select(item => item.RepsInReserve));
        Assert.Equal((5m, 10m), (plan.LoadChangeKg, plan.LighterFromWeightKg));
    }

    [Fact]
    public void Triggers_HaveNoHeavierRule_WhenTheLoadMayNotRise()
    {
        var plan = SetAdjustmentCalculator.Calculate(new ProgressionSettings(8, 12, 2.5m, 1, 3), 3, allowsHeavier: false);

        Assert.All(plan.Triggers, trigger => Assert.Null(trigger.HeavierFromReps));
    }

    [Fact]
    public void FittedLoad_UsesTheRepsToFailureOfTheTargetAndTheTenPercentDropLimit()
    {
        var settings = new ProgressionSettings(8, 12, 2.5m, 1, 3);

        var plan = SetAdjustmentCalculator.Calculate(settings, 3);

        Assert.Equal((10, 12, 0.10m), (plan.TargetRepsToFailure, plan.MaximumFittedRepsToFailure, plan.MaximumLoadDropFraction));
        Assert.Equal((0.05m, 0.15m), (plan.MaximumLoadRaiseFraction, plan.MaximumSessionChangeFraction));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(4, 3)]
    [InlineData(0, 0)]
    public void EarlySetCount_IsEveryPlannedSetButTheLast(int plannedSets, int expected)
    {
        var plan = SetAdjustmentCalculator.Calculate(new ProgressionSettings(8, 12, 2.5m), plannedSets);

        Assert.Equal(expected, plan.EarlySetCount);
    }

    [Theory]
    [InlineData(2.5, 10)]
    [InlineData(2, 8)]
    [InlineData(1.25, 5)]
    public void Load_ChangesByOneStep_AndGoesLighterOnlyWhenTheStepIsAtMostAQuarterOfIt(decimal stepKg, decimal lighterFromKg)
    {
        var plan = SetAdjustmentCalculator.Calculate(new ProgressionSettings(8, 12, stepKg), 3);

        Assert.Equal((stepKg, lighterFromKg), (plan.LoadChangeKg, plan.LighterFromWeightKg));
    }
}
