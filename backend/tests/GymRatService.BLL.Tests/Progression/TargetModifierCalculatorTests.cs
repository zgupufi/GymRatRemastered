using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class TargetModifierCalculatorTests
{
    private static readonly DateTimeOffset FirstDay = new(2026, 1, 1, 18, 0, 0, TimeSpan.Zero);

    private static readonly ProgressionSettings Settings = new(8, 12, 2.5m);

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
        var state = State(Session(Sets(100, 2, 12, 12, 12)));
        var target = ProgressionCalculator.Calculate(Settings, state);

        // Act
        var modified = Apply(state, target, readiness);

        // Assert
        Assert.Equal(ProgressionReason.IncreaseWeight, target.Reason);
        Assert.Equal((100m, 12, ProgressionReason.Hold), (modified.Target.WeightKg!.Value, modified.Target.Reps, modified.Target.Reason));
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
        Assert.Equal([TargetModifier.ReadinessRaisedEffort], modified.Modifiers);
    }

    [Fact]
    public void Apply_HoldsAStrongWeightJump_UnderRecentFatigue()
    {
        // Arrange
        var state = State(Session(Sets(100, 2, 12, 12, 12)), Session(Sets(100, 2, 12, 12, 12)));

        // Act
        var modified = Apply(state, ProgressionCalculator.Calculate(Settings, state), 2, Fatigued);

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
        var state = State(Session(Sets(97.5m, 2, 12, 12, 12)), Session(Sets(100, 2, 12, 12, 12)));

        // Act
        var modified = Apply(state, ProgressionCalculator.Calculate(Settings, state), 2);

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
        Assert.Equal([TargetModifier.ReadinessRaisedEffort], modified.Modifiers);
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
    [InlineData(100, 2, 12)]
    [InlineData(100, 2, 10)]
    [InlineData(100, 0, 12)]
    [InlineData(100, 3, 9)]
    [InlineData(100, 1, 6)]
    [InlineData(0, 2, 20)]
    public void Apply_NeverMakesATargetHarder(double weightKg, int repsInReserve, int reps)
    {
        // Arrange
        var state = State(Session(Sets((decimal)weightKg, repsInReserve, reps, reps, reps)));
        var target = ProgressionCalculator.Calculate(Settings, state);

        // Act
        var modified = Apply(state, target, 1);

        // Assert
        Assert.True(modified.Target.WeightKg <= target.WeightKg);
        Assert.True(modified.Target.WeightKg < target.WeightKg || modified.Target.Reps <= target.Reps);
        Assert.True(modified.Settings.RirMin >= Settings.RirMin);
    }

    [Theory]
    [InlineData(1.29, 2, false, false)]
    [InlineData(1.3, 3, true, true)]
    [InlineData(null, 0, false, false)]
    public void FatigueContext_ReadsARisingLoadAndRepeatedFailuresOfTheExercise(
        double? ratio, int failureSets, bool isRising, bool hasFailures)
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
                new ExerciseFailureCount(exerciseId, new FailureCount(failureSets, failureSets, 0), empty),
                new ExerciseFailureCount(Guid.CreateVersion7(), new FailureCount(9, 9, 0), empty),
            ]);

        // Act
        var context = FatigueContext.From(load, exerciseId);

        // Assert
        Assert.Equal(new FatigueContext(isRising, hasFailures), context);
    }

    [Theory]
    [InlineData(ProgressionReason.Stalled, 3)]
    [InlineData(ProgressionReason.AddRep, 2)]
    [InlineData(ProgressionReason.Stalled, 2, 2)]
    [InlineData(ProgressionReason.Stalled, null, 4)]
    public void Calculate_LeavesOneLowReadinessRepeatInARowOutOfTheTrend(ProgressionReason expected, params int?[] readiness)
    {
        // Arrange
        var flat = Sets(100, 2, 10, 10, 10);
        var state = State(
            [Session(flat), Session(flat), Session(flat), .. readiness.Select(value => Session(flat, value))]);

        // Act
        var target = ProgressionCalculator.Calculate(Settings, state);

        // Assert
        Assert.Equal(expected, target.Reason);
    }

    [Fact]
    public void Calculate_KeepsLowReadinessSessionsThatDeclinedInTheTrend()
    {
        // Arrange
        var state = State(
            Session(Sets(100, 1, 10, 10, 10)),
            Session(Sets(100, 1, 10, 10, 10)),
            Session(Sets(100, 1, 9, 9, 9), 1),
            Session(Sets(100, 1, 8, 8, 8), 1));

        // Act
        var target = ProgressionCalculator.Calculate(Settings, state);

        // Assert
        Assert.Equal(ProgressionReason.Stalled, target.Reason);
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

    private static ModifiedTarget Apply(
        StrengthState state, ProgressionTarget target, int? readiness, FatigueContext? fatigue = null) =>
        TargetModifierCalculator.Apply(Settings, state, target, readiness, fatigue ?? FatigueContext.None, false);

    private static LoggedSet[] Sets(decimal weightKg, int? repsInReserve, params int[] reps) =>
        reps.Select(count => new LoggedSet(count, weightKg, repsInReserve)).ToArray();

    private static SessionSpec Session(LoggedSet[] sets, int? readiness = null) => new(sets, readiness);

    private static StrengthState State(params SessionSpec[] history) => StrengthStateCalculator.Calculate(
        history.Select((spec, index) => new ExerciseSession(FirstDay.AddDays(index), spec.Sets, null, spec.Readiness)).ToList(),
        StrengthStateSettings.Default);

    private sealed record SessionSpec(LoggedSet[] Sets, int? Readiness);
}
