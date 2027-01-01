using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class SetAdjustmentCalculatorTests
{
    private const int Keep = 0;
    private const int Lighter = -1;
    private const int Heavier = 1;

    [Theory]
    [InlineData(2, 2, 10, 10, 2, Keep)]
    [InlineData(2, 2, 10, 8, 2, Keep)]
    [InlineData(2, 2, 10, 12, 2, Keep)]
    [InlineData(2, 2, 10, 13, 2, Heavier)]
    [InlineData(2, 2, 10, 10, 3, Heavier)]
    [InlineData(2, 2, 10, 9, 3, Keep)]
    [InlineData(2, 2, 10, 8, 3, Keep)]
    [InlineData(2, 2, 10, 7, 3, Keep)]
    [InlineData(2, 2, 10, 6, 3, Keep)]
    [InlineData(2, 2, 10, 10, 1, Keep)]
    [InlineData(2, 2, 10, 8, 1, Lighter)]
    [InlineData(2, 2, 10, 9, 1, Keep)]
    [InlineData(2, 2, 10, 12, 0, Keep)]
    [InlineData(2, 2, 10, 9, 0, Lighter)]
    [InlineData(2, 2, 10, 10, 0, Keep)]
    [InlineData(2, 2, 10, 7, 2, Lighter)]
    [InlineData(1, 3, 9, 12, 3, Heavier)]
    [InlineData(1, 3, 9, 10, 3, Heavier)]
    [InlineData(1, 3, 9, 9, 3, Heavier)]
    [InlineData(1, 3, 9, 8, 3, Keep)]
    [InlineData(1, 3, 8, 8, 3, Heavier)]
    [InlineData(1, 3, 8, 7, 3, Keep)]
    [InlineData(1, 3, 11, 9, 3, Keep)]
    [InlineData(1, 3, 11, 10, 3, Keep)]
    [InlineData(1, 3, 11, 11, 3, Heavier)]
    [InlineData(1, 3, 12, 12, 3, Heavier)]
    [InlineData(1, 3, 9, 10, 1, Keep)]
    [InlineData(1, 3, 9, 8, 1, Keep)]
    [InlineData(1, 3, 9, 7, 1, Lighter)]
    [InlineData(1, 3, 9, 6, 2, Lighter)]
    [InlineData(1, 3, 9, 7, 2, Keep)]
    [InlineData(1, 3, 9, 6, 3, Keep)]
    [InlineData(1, 3, 9, 5, 3, Keep)]
    [InlineData(1, 3, 9, 4, 3, Keep)]
    [InlineData(1, 3, 9, 8, 0, Lighter)]
    [InlineData(1, 3, 9, 9, 0, Keep)]
    [InlineData(1, 3, 9, 11, 0, Keep)]
    [InlineData(1, 3, 9, 12, 2, Keep)]
    [InlineData(1, 3, 9, 13, 2, Keep)]
    [InlineData(1, 3, 9, 14, 2, Heavier)]
    [InlineData(3, 3, 9, 9, 3, Keep)]
    [InlineData(3, 3, 9, 10, 3, Heavier)]
    [InlineData(2, 3, 9, 9, 3, Keep)]
    [InlineData(2, 3, 9, 10, 3, Heavier)]
    [InlineData(0, 0, 9, 9, 0, Keep)]
    [InlineData(0, 0, 9, 8, 0, Keep)]
    [InlineData(0, 0, 9, 13, 0, Heavier)]
    [InlineData(0, 0, 9, 7, 0, Lighter)]
    [InlineData(0, 0, 9, 9, 1, Heavier)]
    [InlineData(0, 0, 9, 8, 1, Keep)]
    [InlineData(0, 0, 9, 6, 1, Lighter)]
    [InlineData(0, 0, 9, 7, 1, Keep)]
    [InlineData(0, 2, 9, 7, 0, Lighter)]
    [InlineData(0, 2, 9, 8, 0, Keep)]
    public void Triggers_ClassifyASetByRepsPlusRepsInReserveAgainstTheTarget(
        int rirMin, int rirMax, int askedReps, int reps, int repsInReserve, int expected)
    {
        var plan = SetAdjustmentCalculator.Calculate(new ProgressionSettings(8, 12, 2.5m, rirMin, rirMax), 3, askedReps: askedReps);

        var trigger = plan.Triggers.Single(item => item.RepsInReserve == repsInReserve);
        var actual = reps <= trigger.LighterUpToReps ? Lighter : reps >= trigger.HeavierFromReps ? Heavier : Keep;

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(10, 15, 12, 3, 12)]
    [InlineData(10, 15, 12, 2, 17)]
    [InlineData(15, 20, 15, 3, 15)]
    [InlineData(15, 20, 18, 3, 18)]
    public void Triggers_LetRangesStartingAtTenOrMoreRaiseTheWeight(int repsMin, int repsMax, int askedReps, int repsInReserve, int expected)
    {
        var plan = SetAdjustmentCalculator.Calculate(new ProgressionSettings(repsMin, repsMax, 2.5m, 1, 3), 3, askedReps: askedReps);

        Assert.Equal(expected, plan.Triggers.Single(item => item.RepsInReserve == repsInReserve).HeavierFromReps);
    }

    [Fact]
    public void Triggers_CoverEveryEffortRatingOnce()
    {
        var plan = SetAdjustmentCalculator.Calculate(new ProgressionSettings(8, 12, 2.5m, 1, 2), 3);

        Assert.Equal(
            [
                new SetAdjustmentTrigger(0, 8, 15, true),
                new SetAdjustmentTrigger(1, 7, 14, false),
                new SetAdjustmentTrigger(2, 6, 13, false),
                new SetAdjustmentTrigger(3, null, 8, false),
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
