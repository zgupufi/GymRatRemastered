using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class TargetModifierCalculatorTests
{
    private static readonly DateTimeOffset FirstDay = new(2026, 1, 1, 18, 0, 0, TimeSpan.Zero);

    private static readonly ProgressionSettings Settings = new(8, 12, 2.5m);

    private static readonly ProgressionSettings Narrow = new(5, 5, 2.5m);

    private static readonly FatigueContext Fatigued = new(true, true);

    [Theory]
    [InlineData(null)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Apply_ChangesNothing_WithoutLowReadiness(int? readiness)
    {
        // Arrange
        var state = State(Session(Sets(100, 2, 12, 12, 12)));
        var target = ProgressionCalculator.Calculate(Settings, state);

        // Act
        var modified = Apply(state, target, readiness);

        // Assert
        Assert.Equal(target, modified.Target);
        Assert.Equal(Settings, modified.Settings);
        Assert.Empty(modified.Modifiers);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Apply_HoldsTheWeightJumpAndRaisesTheTargetEffort_WithLowReadiness(int readiness)
    {
        // Arrange
        var state = State(Session(Sets(100, 2, 5, 5, 5)));
        var target = ProgressionCalculator.Calculate(Narrow, state);

        // Act
        var modified = Apply(state, target, readiness, settings: Narrow);

        // Assert
        Assert.Equal(ProgressionReason.IncreaseWeight, target.Reason);
        Assert.Equal((100m, 5, ProgressionReason.Hold), (modified.Target.WeightKg!.Value, modified.Target.Reps, modified.Target.Reason));
        Assert.Empty(modified.Target.Details);
        Assert.Equal((2, 3), (modified.Settings.RirMin, modified.Settings.RirMax));
        Assert.Equal([TargetModifier.ReadinessHeldWeight, TargetModifier.ReadinessRaisedEffort], modified.Modifiers);
    }

    [Fact]
    public void Apply_KeepsTheWeightJump_WhenThePreviousSessionEarnedItToo()
    {
        // Arrange
        var state = State(Session(Sets(100, 2, 12, 12, 12)), Session(Sets(100, 2, 12, 12, 12)));
        var target = ProgressionCalculator.Calculate(Settings, state);

        // Act
        var modified = Apply(state, target, 1);

        // Assert
        Assert.Equal(ProgressionReason.IncreaseWeight, modified.Target.Reason);
        Assert.Equal(target, modified.Target);
        Assert.Equal([TargetModifier.ReadinessKeptStep, TargetModifier.ReadinessRaisedEffort], modified.Modifiers);
    }

    [Fact]
    public void Apply_HoldsAStrongWeightJump_UnderRecentFatigue()
    {
        // Arrange
        var state = State(Session(Sets(100, 2, 5, 5, 5)), Session(Sets(100, 2, 5, 5, 5)));

        // Act
        var modified = Apply(state, ProgressionCalculator.Calculate(Narrow, state), 2, Fatigued, settings: Narrow);

        // Assert
        Assert.Equal(100m, modified.Target.WeightKg);
        Assert.Equal(
            [TargetModifier.ReadinessHeldWeight, TargetModifier.ReadinessRaisedEffort, TargetModifier.RisingLoad, TargetModifier.RepeatedFailures],
            modified.Modifiers);
    }

    [Fact]
    public void Apply_DoesNotTreatAnEarlierJumpAtAnotherWeightAsAStrongTrend()
    {
        // Arrange
        var state = State(Session(Sets(97.5m, 2, 5, 5, 5)), Session(Sets(100, 2, 5, 5, 5)));

        // Act
        var modified = Apply(state, ProgressionCalculator.Calculate(Narrow, state), 2, settings: Narrow);

        // Assert
        Assert.Contains(TargetModifier.ReadinessHeldWeight, modified.Modifiers);
    }

    [Fact]
    public void Apply_HoldsTheExtraRep_WithLowReadiness()
    {
        // Arrange
        var state = State(Session(Sets(100, 2, 10, 10, 10)));
        var target = ProgressionCalculator.Calculate(Settings, state);

        // Act
        var modified = Apply(state, target, 2, Fatigued);

        // Assert
        Assert.Equal((ProgressionReason.AddRep, 11), (target.Reason, target.Reps));
        Assert.Equal((100m, 10, ProgressionReason.Hold), (modified.Target.WeightKg!.Value, modified.Target.Reps, modified.Target.Reason));
        Assert.Equal([TargetModifier.ReadinessHeldReps, TargetModifier.ReadinessRaisedEffort], modified.Modifiers);
    }

    [Fact]
    public void Apply_KeepsTheExtraRep_WhenTheLifterIsClimbing()
    {
        // Arrange
        var state = State(Session(Sets(100, 2, 8, 8, 8)), Session(Sets(100, 2, 9, 9, 9)), Session(Sets(100, 2, 10, 10, 10)));
        var target = ProgressionCalculator.Calculate(Settings, state);

        // Act
        var modified = Apply(state, target, 2);

        // Assert
        Assert.Equal(11, modified.Target.Reps);
        Assert.Equal([TargetModifier.ReadinessKeptStep, TargetModifier.ReadinessRaisedEffort], modified.Modifiers);
    }

    [Fact]
    public void Apply_HoldsTheExtraRep_WhenTheLatestSessionOnlyRepeated()
    {
        // Arrange
        var state = State(
            Session(Sets(100, 2, 8, 8, 8)),
            Session(Sets(100, 2, 9, 9, 9)),
            Session(Sets(100, 2, 10, 10, 10)),
            Session(Sets(100, 2, 10, 10, 10)));

        // Act
        var modified = Apply(state, ProgressionCalculator.Calculate(Settings, state), 1);

        // Assert
        Assert.Equal(10, modified.Target.Reps);
        Assert.Contains(TargetModifier.ReadinessHeldReps, modified.Modifiers);
    }

    [Fact]
    public void Apply_HoldsTheExtraRep_WhenALighterSessionIsAmongTheLatest()
    {
        // Arrange
        var state = State(
            Session(Sets(100, 2, 8, 8, 8)),
            new SessionSpec(Sets(100, 2, 9, 9), ProgressionReason.ReducedVolume),
            Session(Sets(100, 2, 10, 10, 10)));

        // Act
        var modified = Apply(state, ProgressionCalculator.Calculate(Settings, state), 1);

        // Assert
        Assert.Contains(TargetModifier.ReadinessHeldReps, modified.Modifiers);
    }

    [Theory]
    [InlineData(0, 5, null)]
    [InlineData(2, 5, ProgressionReason.ReducedVolume)]
    public void Apply_HoldsTheJump_WhenTheSessionBeforeWasAHoldOrALighterOne(int repsInReserve, int reps, ProgressionReason? served)
    {
        // Arrange
        var state = State(
            new SessionSpec(Sets(100, repsInReserve, reps, reps, reps), served),
            Session(Sets(100, 2, 5, 5, 5)));
        var target = ProgressionCalculator.Calculate(Narrow, state);

        // Act
        var modified = Apply(state, target, 1, settings: Narrow);

        // Assert
        Assert.Equal(ProgressionReason.IncreaseWeight, target.Reason);
        Assert.Equal(100m, modified.Target.WeightKg);
        Assert.Contains(TargetModifier.ReadinessHeldWeight, modified.Modifiers);
    }

    [Fact]
    public void Apply_HoldsTheExtraRepOfABodyweightExercise()
    {
        // Arrange
        var state = State(Session(Sets(0, 2, 15, 15, 15)));

        // Act
        var modified = Apply(state, ProgressionCalculator.Calculate(Settings, state), 1);

        // Assert
        Assert.Equal((0m, 15), (modified.Target.WeightKg!.Value, modified.Target.Reps));
        Assert.Contains(TargetModifier.ReadinessHeldReps, modified.Modifiers);
    }

    [Fact]
    public void Apply_HoldsTheJump_RightAfterALighterSession()
    {
        // Arrange
        var state = State(
            Session(Sets(100, null, 5, 5, 5)),
            new SessionSpec(Sets(100, 3, 5, 5), ProgressionReason.ReducedVolume));
        var target = ProgressionCalculator.Calculate(Narrow, state);

        // Act
        var modified = Apply(state, target, 1, settings: Narrow);

        // Assert
        Assert.Equal(ProgressionReason.IncreaseWeight, target.Reason);
        Assert.Equal(100m, modified.Target.WeightKg);
        Assert.DoesNotContain(TargetModifier.ReadinessKeptStep, modified.Modifiers);
    }

    [Fact]
    public void Apply_NeverKeepsTheStepOfAStalledTarget()
    {
        // Arrange
        var state = State(Session(Sets(100, 2, 8, 8, 8)), Session(Sets(100, 2, 9, 9, 9)), Session(Sets(100, 2, 10, 10, 10)));
        var target = ProgressionCalculator.Calculate(Settings, state) with { Reason = ProgressionReason.Stalled };

        // Act
        var modified = Apply(state, target, 1);

        // Assert
        Assert.Equal(10, modified.Target.Reps);
        Assert.Equal([TargetModifier.ReadinessHeldReps, TargetModifier.ReadinessRaisedEffort], modified.Modifiers);
    }

    [Fact]
    public void Apply_HoldsTheJump_WhenTheSessionBeforeOnlyFeltEasy()
    {
        // Arrange
        var settings = Narrow with { RirMax = 2 };
        var state = State(Session(Sets(100, 3, 4, 4, 4)), Session(Sets(100, 3, 5, 5, 5)));
        var target = ProgressionCalculator.Calculate(settings, state);

        // Act
        var modified = TargetModifierCalculator.Apply(settings, state, target, 1, FatigueContext.None, false);

        // Assert
        Assert.Equal(ProgressionReason.IncreaseWeight, target.Reason);
        Assert.Equal(100m, modified.Target.WeightKg);
        Assert.Contains(TargetModifier.ReadinessHeldWeight, modified.Modifiers);
    }

    [Fact]
    public void Apply_KeepsTheStalledReason_WhenItHoldsTheExtraRep()
    {
        // Arrange
        var state = State(Session(Sets(100, 2, 10, 10, 10)));
        var target = ProgressionCalculator.Calculate(Settings, state) with { Reason = ProgressionReason.Stalled };

        // Act
        var modified = Apply(state, target, 2);

        // Assert
        Assert.Equal((10, ProgressionReason.Stalled), (modified.Target.Reps, modified.Target.Reason));
    }

    [Fact]
    public void Apply_OnlyRaisesTheEffort_OnATargetThatAlreadyHolds()
    {
        // Arrange
        var state = State(Session(Sets(100, 0, 7, 7, 6)));
        var target = ProgressionCalculator.Calculate(Settings, state);

        // Act
        var modified = Apply(state, target, 1);

        // Assert
        Assert.Equal(ProgressionReason.Hold, target.Reason);
        Assert.Equal(target, modified.Target);
        Assert.Equal([TargetModifier.ReadinessRaisedEffort], modified.Modifiers);
    }

    [Fact]
    public void Apply_ReportsNoRaisedEffort_WhenTheZoneIsAlreadyAtItsEasiest()
    {
        // Arrange
        var settings = Settings with { RirMin = 3, RirMax = 3 };
        var state = State(Session(Sets(100, 0, 7, 7, 6)));

        // Act
        var modified = TargetModifierCalculator.Apply(
            settings, state, ProgressionCalculator.Calculate(settings, state), 1, FatigueContext.None, false);

        // Assert
        Assert.Equal(settings, modified.Settings);
        Assert.Empty(modified.Modifiers);
    }

    [Theory]
    [InlineData(ProgressionReason.NoHistory)]
    [InlineData(ProgressionReason.Deload)]
    public void Apply_LeavesFirstTimeAndDeloadTargetsAlone(ProgressionReason reason)
    {
        // Arrange
        var state = State(Session(Sets(100, 2, 10, 10, 10)));
        var target = ProgressionCalculator.Calculate(Settings, state) with { Reason = reason };

        // Act
        var modified = Apply(state, target, 1, Fatigued);

        // Assert
        Assert.Equal(target, modified.Target);
        Assert.Empty(modified.Modifiers);
    }

    [Theory]
    [InlineData(ProgressionReason.Stalled, false)]
    [InlineData(ProgressionReason.ReducedVolume, false)]
    [InlineData(ProgressionReason.ReducedLoadAndVolume, false)]
    [InlineData(ProgressionReason.Hold, true)]
    public void Apply_ReportsRecentFatigueAsStallContext_WithoutChangingTheTarget(ProgressionReason reason, bool hasOffer)
    {
        // Arrange
        var state = State(Session(Sets(100, 2, 10, 10, 10)));
        var target = ProgressionCalculator.Calculate(Settings, state) with { Reason = reason };

        // Act
        var modified = TargetModifierCalculator.Apply(Settings, state, target, null, Fatigued, hasOffer);

        // Assert
        Assert.Equal(target, modified.Target);
        Assert.Equal([TargetModifier.RisingLoad, TargetModifier.RepeatedFailures], modified.Modifiers);
    }

    [Fact]
    public void Apply_IgnoresRecentFatigue_OnAProgressingTarget()
    {
        // Arrange
        var state = State(Session(Sets(100, 2, 10, 10, 10)));

        // Act
        var modified = Apply(state, ProgressionCalculator.Calculate(Settings, state), null, Fatigued);

        // Assert
        Assert.Empty(modified.Modifiers);
    }

    [Theory]
    [InlineData(100, 2, 12, 8, 12, 102.5, 8, ProgressionReason.IncreaseWeight)]
    [InlineData(100, 2, 5, 5, 5, 100, 5, ProgressionReason.Hold)]
    [InlineData(100, 2, 10, 8, 12, 100, 10, ProgressionReason.Hold)]
    [InlineData(55, 3, 8, 8, 12, 55, 9, ProgressionReason.AddRep)]
    public void Apply_KeepsTheNextStepOnlyWhenItIsNotHarderThanTheHeldTarget(
        double weightKg, int repsInReserve, int reps, int repsMin, int repsMax, double expectedKg, int expectedReps, ProgressionReason expectedReason)
    {
        // Arrange
        var settings = new ProgressionSettings(repsMin, repsMax, 2.5m);
        var state = State(Session(Sets((decimal)weightKg, repsInReserve, reps, reps, reps)));
        var target = ProgressionCalculator.Calculate(settings, state);

        // Act
        var modified = Apply(state, target, 1, settings: settings);

        // Assert
        Assert.Equal(((decimal)expectedKg, expectedReps, expectedReason), (modified.Target.WeightKg!.Value, modified.Target.Reps, modified.Target.Reason));
    }

    [Theory]
    [InlineData(2, 102.5, 8, ProgressionReason.IncreaseWeight)]
    [InlineData(0, 100, 12, ProgressionReason.Hold)]
    public void Apply_KeepsAWeightRaiseOnlyWhenItLeavesFourReps(
        int repsInReserve, double expectedKg, int expectedReps, ProgressionReason expectedReason)
    {
        // Arrange
        var state = State(Session(Sets(100, repsInReserve, 12, 12, 12)));
        var target = ProgressionCalculator.Calculate(Settings, state);

        // Act
        var modified = Apply(state, target, 1);

        // Assert
        Assert.Equal(ProgressionReason.IncreaseWeight, target.Reason);
        Assert.Equal(((decimal)expectedKg, expectedReps, expectedReason), (modified.Target.WeightKg!.Value, modified.Target.Reps, modified.Target.Reason));
    }

    [Fact]
    public void Apply_NeverLeavesFewerRepsAtTheStrengthOfTheLastSession_ThanTheNormalTarget_WhenTheNormalTargetLeavesFourOrMore()
    {
        // Arrange
        var ranges = new[] { (8, 12), (5, 5), (3, 6), (10, 15), (1, 3) };
        var weights = new[] { 20m, 55m, 100m, 140m };
        var checkedCases = 0;

        foreach (var (repsMin, repsMax) in ranges)
        {
            var settings = new ProgressionSettings(repsMin, repsMax, 2.5m);

            foreach (var weightKg in weights)
            {
                for (var reps = repsMin; reps <= repsMax + 2; reps++)
                {
                    foreach (int? repsInReserve in new int?[] { null, 0, 1, 2, 3 })
                    {
                        var state = State(Session(Sets(weightKg, repsInReserve, reps, reps, reps)));
                        var target = ProgressionCalculator.Calculate(settings, state);

                        // Act
                        var modified = Apply(state, target, 1, settings: settings);

                        // Assert
                        var strengthKg = OneRepMaxFormula.Estimate(weightKg, reps + (repsInReserve ?? 0));
                        Assert.True(
                            RepsLeft(strengthKg, modified.Target) >= RepsLeft(strengthKg, target) - 0.01m || RepsLeft(strengthKg, target) < 4m, $"{weightKg}x{reps} in {repsMin}-{repsMax}");
                        checkedCases++;
                    }
                }
            }
        }

        Assert.True(checkedCases > 100);
    }

    private static decimal RepsLeft(decimal strengthKg, ProgressionTarget target) =>
        30m * (strengthKg / target.WeightKg!.Value - 1) - target.Reps;

    [Theory]
    [InlineData(1.29, 2, 0, false, false)]
    [InlineData(1.3, 3, 0, true, true)]
    [InlineData(null, 0, 0, false, false)]
    [InlineData(null, 0, 1, false, false)]
    [InlineData(null, 1, 2, false, true)]
    public void FatigueContext_ReadsARisingLoadAndRepeatedFailuresOfTheExercise(
        double? ratio, int failureSets, int earlyLimitSessions, bool isRising, bool hasFailures)
    {
        // Arrange
        var exerciseId = Guid.CreateVersion7();
        var empty = new FailureCount(0, 0, 0);
        var window = new LoadWindow(0, 0, 0, 0, null, empty);
        var load = new TrainingLoadState(
            FirstDay,
            window,
            window,
            new LoadComparison(TrainingLoadComparisonStatus.Available, null, null, (decimal?)ratio),
            [],
            [
                new ExerciseFailureCount(exerciseId, new FailureCount(failureSets, failureSets, 0, earlyLimitSessions), empty),
                new ExerciseFailureCount(Guid.CreateVersion7(), new FailureCount(9, 9, 0, 9), empty),
            ]);

        // Act
        var context = FatigueContext.From(load, exerciseId, 1);

        // Assert
        Assert.Equal(new FatigueContext(isRising, hasFailures), context);
    }

    [Theory]
    [InlineData(0, 0, 2, true)]
    [InlineData(0, 1, 1, false)]
    [InlineData(3, 0, 0, true)]
    [InlineData(3, 0, 0, false, 0)]
    [InlineData(3, 1, 0, false, 0)]
    public void FatigueContext_JudgesTheEarlyLimitOverTheLatestSessions_AndIgnoresFailureSetsInAZoneThatReachesZero(
        int failureSets, int earlyLimitSessions, int latestSessions, bool hasFailures, int repsInReserveMin = 1)
    {
        // Arrange
        var exerciseId = Guid.CreateVersion7();
        var empty = new FailureCount(0, 0, 0);
        var window = new LoadWindow(0, 0, 0, 0, null, empty);
        var load = new TrainingLoadState(
            FirstDay,
            window,
            window,
            new LoadComparison(TrainingLoadComparisonStatus.Available, null, null, null),
            [],
            [new ExerciseFailureCount(exerciseId, new FailureCount(failureSets, failureSets, 0, earlyLimitSessions), empty, latestSessions)]);

        // Act
        var context = FatigueContext.From(load, exerciseId, repsInReserveMin);

        // Assert
        Assert.Equal(hasFailures, context.HasRepeatedFailures);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(null)]
    public void Offer_KeepsARepeatedDecline(int? readiness)
    {
        // Arrange
        var state = State(new[] { 10, 10, 10, 8, 8 }.Select(reps => Session(Sets(100, reps == 8 ? 0 : 1, reps, reps, reps))).ToArray());

        // Act
        var offer = DeloadCalculator.Offer(
            Settings, state, ProgressionCalculator.Calculate(Settings, state), null, FirstDay.AddDays(5), readiness);

        // Assert
        Assert.Equal(DeloadTrigger.RepeatedDeclines, offer);
    }

    [Fact]
    public void Offer_KeepsARepeatedDeclineWithoutEffort_WithLowReadiness()
    {
        // Act
        var offer = Offer(1, 10, 10, 10, 8, 8);

        // Assert
        Assert.Equal(DeloadTrigger.DeclinesWithLowReadiness, offer);
    }

    [Theory]
    [InlineData(1, DeloadTrigger.DeclinesWithLowReadiness)]
    [InlineData(2, DeloadTrigger.DeclinesWithLowReadiness)]
    [InlineData(3, null)]
    [InlineData(null, null)]
    public void Offer_NeedsLowReadiness_ForDeclinesWithoutEffort(int? readiness, DeloadTrigger? expected)
    {
        // Act
        var offer = Offer(readiness, 10, 10, 10, 9, 8);

        // Assert
        Assert.Equal(expected, offer);
    }

    [Theory]
    [InlineData(10, 10, 10, 10, 9)]
    [InlineData(10, 10, 10, 9, 10)]
    [InlineData(10, 10, 10, 8, 9)]
    [InlineData(10, 9)]
    public void Offer_NeedsTwoDeclinesInARow_WithLowReadiness(params int[] reps)
    {
        // Act
        var offer = Offer(1, reps);

        // Assert
        Assert.Null(offer);
    }

    [Fact]
    public void Offer_KeepsTheHighEffortTrigger_WithLowReadiness()
    {
        // Arrange
        var state = State(new[] { 10, 10, 10, 9, 8 }.Select(reps => Session(Sets(100, 1, reps, reps, reps))).ToArray());

        // Act
        var offer = DeloadCalculator.Offer(
            Settings, state, ProgressionCalculator.Calculate(Settings, state), null, FirstDay.AddDays(5), 1);

        // Assert
        Assert.Equal(DeloadTrigger.RepeatedDeclines, offer);
    }

    private static DeloadTrigger? Offer(int? readiness, params int[] reps)
    {
        var state = State(reps.Select(count => Session(Sets(100, null, count, count, count))).ToArray());

        return DeloadCalculator.Offer(
            Settings, state, ProgressionCalculator.Calculate(Settings, state), null, FirstDay.AddDays(reps.Length), readiness);
    }

    [Theory]
    [InlineData(true, 100, ProgressionReason.Hold)]
    [InlineData(false, 102.5, ProgressionReason.IncreaseWeight)]
    public void Apply_HoldsTheWeight_WhileTheExerciseKeepsHurting(bool hasJointAche, double expectedKg, ProgressionReason expectedReason)
    {
        // Arrange
        var state = State(Session(Sets(100, 2, 12, 12, 12)), Session(Sets(100, 2, 12, 12, 12)), Session(Sets(100, 2, 12, 12, 12)));
        var target = ProgressionCalculator.Calculate(Settings, state);

        // Act
        var modified = TargetModifierCalculator.Apply(Settings, state, target, null, FatigueContext.None, true, ProgressionRules.Default, hasJointAche);

        // Assert
        Assert.Equal(ProgressionReason.IncreaseWeight, target.Reason);
        Assert.Equal(((decimal)expectedKg, expectedReason), (modified.Target.WeightKg!.Value, modified.Target.Reason));
        Assert.Equal(hasJointAche, modified.Modifiers.Contains(TargetModifier.JointAcheHeldWeight));
    }

    private static ModifiedTarget Apply(
        StrengthState state, ProgressionTarget target, int? readiness, FatigueContext? fatigue = null, ProgressionSettings? settings = null) =>
        TargetModifierCalculator.Apply(settings ?? Settings, state, target, readiness, fatigue ?? FatigueContext.None, false);

    private static LoggedSet[] Sets(decimal weightKg, int? repsInReserve, params int[] reps) =>
        reps.Select(count => new LoggedSet(count, weightKg, repsInReserve)).ToArray();

    private static SessionSpec Session(LoggedSet[] sets) => new(sets);

    private static StrengthState State(params SessionSpec[] history) => StrengthStateCalculator.Calculate(
        history.Select((spec, index) => new ExerciseSession(FirstDay.AddDays(index), spec.Sets, spec.ServedReason)).ToList(),
        StrengthStateSettings.Default);

    private sealed record SessionSpec(LoggedSet[] Sets, ProgressionReason? ServedReason = null);
}
