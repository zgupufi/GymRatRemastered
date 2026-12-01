using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class ProgressionCalculatorTests
{
    private static readonly ProgressionSettings Range = new(8, 12, 2.5m);

    private static readonly DateTimeOffset FirstDay = new(2026, 1, 1, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Calculate_ReturnsNoHistoryWithTheBottomOfTheRange_WhenThereAreNoSets()
    {
        // Act
        var target = Calculate(Range);

        // Assert
        Assert.Equal((null, 8, ProgressionReason.NoHistory, null), (target.WeightKg, target.Reps, target.Reason, target.LastWeightKg));
        Assert.Empty(target.LastReps);
        Assert.Empty(target.Details);
    }

    [Fact]
    public void Calculate_IncreasesTheWeightAndResetsReps_WhenEveryWorkingSetReachedTheTop()
    {
        // Act
        var target = Calculate(Range, [Set(12, 60), Set(12, 60), Set(13, 60)]);

        // Assert
        Assert.Equal((62.5m, 8, ProgressionReason.IncreaseWeight), (target.WeightKg, target.Reps, target.Reason));
        Assert.Equal(60m, target.LastWeightKg);
        Assert.Equal([12, 12, 13], target.LastReps);
        Assert.Equal([TargetReasonDetail.TopOfRangeReached], target.Details);
    }

    [Fact]
    public void Calculate_AddsARepToTheTypicalSetCappedAtTheTop_WhenTheSetsAreInsideTheRange()
    {
        // Act
        var added = Calculate(Range, [Set(10, 60), Set(10, 60), Set(8, 60)]);
        var capped = Calculate(Range, [Set(12, 60), Set(12, 60), Set(11, 60)]);

        // Assert
        Assert.Equal((60m, 11, ProgressionReason.AddRep), (added.WeightKg, added.Reps, added.Reason));
        Assert.Equal((60m, 12, ProgressionReason.AddRep), (capped.WeightKg, capped.Reps, capped.Reason));
    }

    [Fact]
    public void Calculate_Holds_WhenTheTypicalEffortWasHarderThanTheZone()
    {
        // Act
        var target = Calculate(Range, [Set(12, 60, 1), Set(12, 60, 0)]);

        // Assert
        Assert.Equal((60m, 12, ProgressionReason.Hold), (target.WeightKg, target.Reps, target.Reason));
        Assert.Equal([TargetReasonDetail.HarderThanTargetEffort], target.Details);
    }

    [Fact]
    public void Calculate_AcceptsAHardSet_WhenItIsInsideTheZone()
    {
        // Act
        var target = Calculate(new ProgressionSettings(8, 12, 2.5m, 0, 1), [Set(12, 60, 0)]);

        // Assert
        Assert.Equal(ProgressionReason.IncreaseWeight, target.Reason);
    }

    [Fact]
    public void Calculate_Holds_WhenTwoSetsWereAtFailureEvenInsideTheZone()
    {
        // Act
        var target = Calculate(new ProgressionSettings(8, 12, 2.5m, 0, 1), [Set(12, 60, 0), Set(12, 60, 0)]);

        // Assert
        Assert.Equal((60m, 12, ProgressionReason.Hold), (target.WeightKg, target.Reps, target.Reason));
        Assert.Equal([TargetReasonDetail.RepeatedLimitSets], target.Details);
    }

    [Fact]
    public void Calculate_HoldsWithRepsClampedToTheRange_WhenTheTypicalSetMissedTheBottom()
    {
        // Act
        var target = Calculate(Range, [Set(8, 60, 3), Set(6, 60, 3)]);

        // Assert
        Assert.Equal((60m, 8, ProgressionReason.Hold), (target.WeightKg, target.Reps, target.Reason));
        Assert.Equal([TargetReasonDetail.RepsBelowRange], target.Details);
    }

    [Fact]
    public void Calculate_ReportsStalled_OnlyWhenTheTrendIsStalled()
    {
        // Act
        var twoHolds = Calculate(Range, [Set(8, 80, 0)], [Set(8, 80, 0)]);
        var flat = Calculate(Range, [Set(8, 80, 0)], [Set(8, 80, 0)], [Set(8, 80, 0)], [Set(8, 80, 0)]);
        var flatInsideTheRange = Calculate(Range, [Set(10, 80, 2)], [Set(10, 80, 2)], [Set(10, 80, 2)], [Set(10, 80, 2)]);
        var flatAtTheTop = Calculate(Range, [Set(12, 80, 2)], [Set(12, 80, 2)], [Set(12, 80, 2)], [Set(12, 80, 2)]);

        // Assert
        Assert.Equal((80m, 8, ProgressionReason.Hold), (twoHolds.WeightKg, twoHolds.Reps, twoHolds.Reason));
        Assert.Equal((75m, 8, ProgressionReason.Stalled), (flat.WeightKg, flat.Reps, flat.Reason));
        Assert.Equal((80m, 11, ProgressionReason.Stalled), (flatInsideTheRange.WeightKg, flatInsideTheRange.Reps, flatInsideTheRange.Reason));
        Assert.Equal((82.5m, 8, ProgressionReason.IncreaseWeight), (flatAtTheTop.WeightKg, flatAtTheTop.Reps, flatAtTheTop.Reason));
    }

    [Theory]
    [InlineData(80, 10, 3)]
    [InlineData(80, 10, null)]
    [InlineData(80, 8, 3)]
    [InlineData(100, 8, 2)]
    public void Calculate_KeepsAFlatLiftStalled_AfterOneLighterOrBadSession(int weightKg, int reps, int? repsInReserve)
    {
        // Arrange
        LoggedSet[] usual = [Set(10, 100, 2), Set(10, 100, 2), Set(10, 100, 2)];
        LoggedSet[] dip = [Set(reps, weightKg, repsInReserve), Set(reps, weightKg, repsInReserve), Set(reps, weightKg, repsInReserve)];
        List<LoggedSet[]> newestFirst = [dip, usual, usual, usual];
        var reasons = new List<ProgressionReason>();

        // Act
        for (var session = 5; session <= 8; session++)
        {
            newestFirst.Insert(0, usual);
            reasons.Add(Calculate(Range, [.. newestFirst]).Reason);
        }

        // Assert
        Assert.Equal(Enumerable.Repeat(ProgressionReason.Stalled, 4), reasons);
    }

    [Theory]
    [InlineData(2, ProgressionReason.Stalled)]
    [InlineData(1, ProgressionReason.AddRep)]
    [InlineData(0, ProgressionReason.AddRep)]
    public void Calculate_UsesTheEffortOfASessionForTheTrend_OnlyWhenEnoughSetsLoggedIt(
        int setsWithEffort, ProgressionReason reason)
    {
        // Arrange
        var session = Enumerable.Range(0, 4).Select(index => Set(10, 80, index < setsWithEffort ? 2 : null)).ToArray();

        // Act
        var target = Calculate(Range, session, session, session, session);

        // Assert
        Assert.Equal(reason, target.Reason);
    }

    [Fact]
    public void Calculate_UsesTheHeaviestWorkingLoadOfTheLastSession()
    {
        // Act
        var heavyTopSet = Calculate(Range, [Set(10, 65), Set(10, 60), Set(10, 60)]);
        var heavySingle = Calculate(Range, [Set(1, 70), Set(9, 65), Set(9, 65)]);
        var onlySingles = Calculate(Range, [Set(2, 100, 2)]);

        // Assert
        Assert.Equal((65m, 11), (heavyTopSet.WeightKg, heavyTopSet.Reps));
        Assert.Equal([10], heavyTopSet.LastReps);
        Assert.Equal((65m, 10), (heavySingle.WeightKg, heavySingle.Reps));
        Assert.Equal((100m, ProgressionReason.Hold), (onlySingles.WeightKg, onlySingles.Reason));
    }

    [Fact]
    public void Calculate_ProgressesRepsWithoutACap_ForBodyweightExercises()
    {
        // Act
        var added = Calculate(Range, [Set(15, 0), Set(14, 0)]);
        var held = Calculate(Range, [Set(5, 0, 0)]);
        var stalled = Calculate(Range, [Set(5, 0, 0)], [Set(5, 0, 0)], [Set(5, 0, 0)], [Set(5, 0, 0)]);
        var previousEasy = Calculate(Range, [Set(5, 0, 0)], [Set(5, 0, 2)]);

        // Assert
        Assert.Equal((0m, 15, ProgressionReason.AddRep), (added.WeightKg, added.Reps, added.Reason));
        Assert.Equal((0m, 5, ProgressionReason.Hold), (held.WeightKg, held.Reps, held.Reason));
        Assert.Equal(ProgressionReason.Stalled, stalled.Reason);
        Assert.Equal(ProgressionReason.Hold, previousEasy.Reason);
    }

    [Theory]
    [InlineData(StrengthConfidence.High, StrengthEstimateBasis.RirAdjusted, 200, ProgressionReason.IncreaseWeight, 102.5)]
    [InlineData(StrengthConfidence.Medium, StrengthEstimateBasis.RirAdjusted, 200, ProgressionReason.IncreaseWeight, 102.5)]
    [InlineData(StrengthConfidence.High, StrengthEstimateBasis.RirAdjusted, 120, ProgressionReason.AddRep, 100)]
    [InlineData(StrengthConfidence.Low, StrengthEstimateBasis.RirAdjusted, 200, ProgressionReason.AddRep, 100)]
    [InlineData(StrengthConfidence.High, StrengthEstimateBasis.RepsAndLoad, 200, ProgressionReason.AddRep, 100)]
    public void Calculate_RaisesTheLoadEarlyByOneStepOnly_WhenAReliableEstimateSupportsIt(
        StrengthConfidence confidence, StrengthEstimateBasis basis, int estimateKg, ProgressionReason reason, double weightKg)
    {
        // Arrange
        var state = State(new RollingEstimate(estimateKg, basis, true), confidence, [Set(9, 100, 3)]);

        // Act
        var target = ProgressionCalculator.Calculate(new ProgressionSettings(8, 12, 2.5m, 0, 2), state);

        // Assert
        Assert.Equal((reason, (decimal)weightKg), (target.Reason, target.WeightKg!.Value));
    }

    [Theory]
    [InlineData(StrengthConfidence.High, StrengthEstimateBasis.RirAdjusted, false, 60, 95)]
    [InlineData(StrengthConfidence.High, StrengthEstimateBasis.RirAdjusted, false, 130, 97.5)]
    [InlineData(StrengthConfidence.High, StrengthEstimateBasis.RirAdjusted, false, 200, 100)]
    [InlineData(StrengthConfidence.High, StrengthEstimateBasis.RirAdjusted, true, 60, 100)]
    [InlineData(StrengthConfidence.Low, StrengthEstimateBasis.RirAdjusted, false, 60, 100)]
    [InlineData(StrengthConfidence.High, StrengthEstimateBasis.RepsAndLoad, false, 60, 100)]
    public void Calculate_LowersTheLoadByAtMostTwoSteps_OnlyForAReliableExactEstimate(
        StrengthConfidence confidence, StrengthEstimateBasis basis, bool isLowerBound, int estimateKg, double weightKg)
    {
        // Arrange
        var state = State(new RollingEstimate(estimateKg, basis, isLowerBound), confidence, [Set(5, 100, 0)]);

        // Act
        var target = ProgressionCalculator.Calculate(Range, state);

        // Assert
        Assert.Equal(((decimal)weightKg, 8, ProgressionReason.Hold), (target.WeightKg!.Value, target.Reps, target.Reason));
        Assert.Equal(weightKg < 100, target.Details.Contains(TargetReasonDetail.LoadReduced));
    }

    [Theory]
    [InlineData(20, 5, 15)]
    [InlineData(10, 5, 10)]
    [InlineData(8, 5, 8)]
    [InlineData(2.5, 2.5, 2.5)]
    [InlineData(61.23, 2.5, 57.5)]
    public void Calculate_LimitsTheLoadDropOnTheGrid(double lastKg, double stepKg, double expectedKg)
    {
        // Arrange
        var state = State(new RollingEstimate(1, StrengthEstimateBasis.RirAdjusted, false), StrengthConfidence.High, [Set(5, (decimal)lastKg, 0)]);

        // Act
        var target = ProgressionCalculator.Calculate(new ProgressionSettings(8, 12, (decimal)stepKg), state);

        // Assert
        Assert.Equal((decimal)expectedKg, target.WeightKg);
    }

    [Theory]
    [InlineData(60, 2.5, 62.5)]
    [InlineData(31, 2, 32)]
    [InlineData(32, 2, 34)]
    [InlineData(20.1, 1.25, 21.25)]
    [InlineData(61.23, 2.5, 62.5)]
    [InlineData(62.49, 2.5, 64.99)]
    [InlineData(100, 5, 105)]
    public void IncreaseWeight_NeverGoesUpByMoreThanOneStep(double weightKg, double stepKg, double expected)
    {
        // Act
        var result = ProgressionCalculator.IncreaseWeight((decimal)weightKg, (decimal)stepKg);

        // Assert
        Assert.Equal((decimal)expected, result);
    }

    public static TheoryData<int, int, decimal> Grid()
    {
        var data = new TheoryData<int, int, decimal>();
        foreach (var repsMin in new[] { 1, 5, 8 })
        {
            foreach (var repsMax in new[] { 8, 12, 30 })
            {
                foreach (var step in new[] { 1m, 1.25m, 2m, 2.5m, 5m })
                {
                    data.Add(repsMin, repsMax, step);
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Grid))]
    public void Calculate_KeepsItsBoundsForEveryCombination(int repsMin, int repsMax, decimal step)
    {
        // Arrange
        int?[] efforts = [null, 0, 1, 3];
        (int Min, int Max)[] zones = [(0, 0), (0, 2), (1, 3), (3, 3)];

        foreach (var weight in new[] { 0m, 20m, 61.3m })
        {
            foreach (var reps in new[] { 1, 6, 8, 12, 20, 31 })
            {
                foreach (var effort in efforts)
                {
                    foreach (var (rirMin, rirMax) in zones)
                    {
                        LoggedSet[] session = [Set(reps, weight, effort), Set(reps, weight, effort)];

                        // Act
                        var target = Calculate(new ProgressionSettings(repsMin, repsMax, step, rirMin, rirMax), session, session, session, session, session);

                        // Assert
                        var weightKg = Assert.IsType<decimal>(target.WeightKg);
                        Assert.InRange(weightKg, Math.Max(0, weight - 2 * step), weight == 0 ? 0 : weight + step);
                        Assert.Equal(target.Reason == ProgressionReason.IncreaseWeight, weightKg > weight);
                        if (effort == 0)
                        {
                            Assert.True(weightKg <= weight);
                            Assert.Contains(target.Reason, new[] { ProgressionReason.Hold, ProgressionReason.Stalled });
                        }

                        Assert.True(target.Reps >= 1);
                        if (weight > 0)
                        {
                            Assert.InRange(target.Reps, repsMin, repsMax);
                        }
                    }
                }
            }
        }
    }

    private static ProgressionTarget Calculate(ProgressionSettings settings, params LoggedSet[][] newestFirst)
    {
        var sessions = newestFirst.Select((sets, index) => new ExerciseSession(FirstDay.AddDays(-index), sets)).ToList();

        return ProgressionCalculator.Calculate(settings, StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default));
    }

    private static StrengthState State(RollingEstimate estimate, StrengthConfidence confidence, LoggedSet[] lastSession)
    {
        var points = StrengthStateCalculator
            .Calculate([new ExerciseSession(FirstDay, lastSession)], StrengthStateSettings.Default)
            .PointsOldestFirst;

        return new StrengthState(estimate, confidence, [], points, 1, 0);
    }

    private static LoggedSet Set(int reps, decimal weightKg, int? repsInReserve = null) => new(reps, weightKg, repsInReserve);
}
