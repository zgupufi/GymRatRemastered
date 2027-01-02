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
        var capped = Calculate(Range, [Set(12, 60), Set(12, 60), Set(10, 60)]);

        // Assert
        Assert.Equal((60m, 11, ProgressionReason.AddRep), (added.WeightKg, added.Reps, added.Reason));
        Assert.Equal((60m, 12, ProgressionReason.AddRep), (capped.WeightKg, capped.Reps, capped.Reason));
    }

    [Theory]
    [InlineData(12, 12, 11, null, true)]
    [InlineData(12, 12, 11, 0, true)]
    [InlineData(12, 12, 11, 1, true)]
    [InlineData(12, 12, 10, null, false)]
    [InlineData(12, 12, 9, null, false)]
    [InlineData(12, 11, 11, null, false)]
    [InlineData(11, 11, 11, null, false)]
    [InlineData(12, 12, 12, null, true)]
    public void Calculate_RaisesTheWeight_WhenTheTypicalSetReachedTheTopAndNoSetWasMoreThanOneRepShort(
        int first, int second, int third, int? repsInReserve, bool raised)
    {
        // Act
        var target = Calculate(Range, [Set(first, 60, repsInReserve), Set(second, 60, repsInReserve), Set(third, 60, repsInReserve)]);

        // Assert
        Assert.Equal(raised, target.Reason == ProgressionReason.IncreaseWeight);
        Assert.Equal(raised ? 62.5m : 60m, target.WeightKg);
    }

    [Theory]
    [InlineData(5, 5, 5, 5, 4, false)]
    [InlineData(5, 5, 5, 5, 5, true)]
    [InlineData(4, 4, 4, 4, 3, false)]
    [InlineData(4, 4, 4, 4, 4, true)]
    [InlineData(6, 8, 8, 8, 6, false)]
    [InlineData(6, 8, 8, 8, 7, true)]
    public void Calculate_NeverCountsASetBelowTheRangeAsReachingTheTop(int repsMin, int repsMax, int first, int second, int third, bool raised)
    {
        // Arrange
        var settings = new ProgressionSettings(repsMin, repsMax, 2.5m);

        // Act
        var target = Calculate(settings, [Set(first, 60), Set(second, 60), Set(third, 60)]);

        // Assert
        Assert.Equal(raised, target.Reason == ProgressionReason.IncreaseWeight);
    }

    [Fact]
    public void Calculate_IncreasesTheWeight_WhenEverySetReachedTheTopAtTheEdgeOfTheZone()
    {
        // Act
        var target = Calculate(Range, [Set(12, 60, 1), Set(12, 60, 0)]);

        // Assert
        Assert.Equal((62.5m, 8, ProgressionReason.IncreaseWeight), (target.WeightKg, target.Reps, target.Reason));
        Assert.DoesNotContain(TargetReasonDetail.HarderThanTargetEffort, target.Details);
    }

    [Fact]
    public void Calculate_HoldsInsideTheRange_WhenSetsAtFailureDidNotReachTheTop()
    {
        // Act
        var target = Calculate(Range, [Set(10, 60, 0), Set(9, 60, 0), Set(9, 60, 0)]);

        // Assert
        Assert.Equal((60m, 9, ProgressionReason.Hold), (target.WeightKg, target.Reps, target.Reason));
        Assert.Equal([TargetReasonDetail.HarderThanTargetEffort], target.Details);
    }

    [Fact]
    public void Calculate_RaisesTheWeightEverySession_WhenALifterGetsStrongerAndEverySetGoesToFailure()
    {
        // Act
        var first = Calculate(Range, [Set(13, 60, 0), Set(13, 60, 0), Set(12, 60, 0)]);
        var second = Calculate(Range, [Set(14, 60, 0), Set(14, 60, 0), Set(13, 60, 0)], [Set(13, 60, 0), Set(13, 60, 0), Set(12, 60, 0)]);
        var third = Calculate(
            Range,
            [Set(15, 60, 0), Set(15, 60, 0), Set(14, 60, 0)],
            [Set(14, 60, 0), Set(14, 60, 0), Set(13, 60, 0)],
            [Set(13, 60, 0), Set(13, 60, 0), Set(12, 60, 0)]);

        // Assert
        Assert.All([first, second], target => Assert.Equal((62.5m, 8, ProgressionReason.IncreaseWeight), (target.WeightKg, target.Reps, target.Reason)));
        Assert.Equal((62.5m, 9, ProgressionReason.IncreaseWeight), (third.WeightKg, third.Reps, third.Reason));
    }

    [Fact]
    public void Calculate_RaisesTheWeightEverySession_WhenOnlyTheLastSetGoesToFailure()
    {
        // Act
        var first = Calculate(Range, [Set(12, 60, 2), Set(12, 60, 2), Set(13, 60, 0)]);
        var second = Calculate(Range, [Set(12, 60, 2), Set(12, 60, 2), Set(14, 60, 0)], [Set(12, 60, 2), Set(12, 60, 2), Set(13, 60, 0)]);
        var third = Calculate(
            Range,
            [Set(12, 60, 3), Set(12, 60, 3), Set(15, 60, 0)],
            [Set(12, 60, 2), Set(12, 60, 2), Set(14, 60, 0)],
            [Set(12, 60, 2), Set(12, 60, 2), Set(13, 60, 0)]);

        // Assert
        Assert.All([first, second], target => Assert.Equal((62.5m, 8, ProgressionReason.IncreaseWeight), (target.WeightKg, target.Reps, target.Reason)));
        Assert.Equal((62.5m, 9, ProgressionReason.IncreaseWeight), (third.WeightKg, third.Reps, third.Reason));
    }

    [Theory]
    [InlineData(0, 0, 9)]
    [InlineData(0, 1, 8)]
    public void Calculate_RaisesTheWeight_WhenTheZoneAllowsFailureAndEverySetReachedTheTop(int rirMin, int rirMax, int reps)
    {
        // Act
        var target = Calculate(new ProgressionSettings(8, 12, 2.5m, rirMin, rirMax), [Set(12, 60, 0), Set(12, 60, 0), Set(12, 60, 0)]);

        // Assert
        Assert.Equal((62.5m, reps, ProgressionReason.IncreaseWeight), (target.WeightKg, target.Reps, target.Reason));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 1)]
    public void Calculate_Holds_WhenTheZoneAllowsFailureAndTheSetsMissedTheRange(int rirMin, int rirMax)
    {
        // Act
        var target = Calculate(new ProgressionSettings(8, 12, 2.5m, rirMin, rirMax), [Set(7, 60, 0), Set(7, 60, 0), Set(6, 60, 0)]);

        // Assert
        Assert.Equal((60m, 8, ProgressionReason.Hold), (target.WeightKg, target.Reps, target.Reason));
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
    [InlineData("100x10@2*3 80x10@3", "100x10@2", "SSSS")]
    [InlineData("100x10@2*3 80x10", "100x10@2", "SSSS")]
    [InlineData("100x10@2*3 80x8@3", "100x10@2", "SSSS")]
    [InlineData("100x10@2*3 100x8@2", "100x10@2", "SSSS")]
    [InlineData("100x10@2*3 80x10@3", "100x9@2", "SSSSS")]
    [InlineData("100x10@2*4 80x10@3", "100x9@2", "SSSSS")]
    [InlineData("100x10@2*3 80x10@3", "100x9@1", "SSSSS")]
    [InlineData("100x10@2*4 100x8@2", "100x9@2", "SSSSS")]
    [InlineData("100x10@2*3 80x10@3 100x9@1", "100x8@1", "SSSSS")]
    [InlineData("102.5x9@2", "100x9@1", "ASSSS")]
    public void Calculate_KeepsStalledOn_WhileTheSameSessionRepeats(string history, string repeated, string expected)
    {
        // Arrange
        var newestFirst = Sessions(history);
        newestFirst.Reverse();
        var reasons = "";

        // Act
        foreach (var _ in expected)
        {
            newestFirst.Insert(0, Sessions(repeated)[0]);
            reasons += Calculate(Range, [.. newestFirst]).Reason.ToString()[0];
        }

        // Assert
        Assert.Equal(expected, reasons);
    }

    [Fact]
    public void Calculate_ReadsAClimbBackAfterALighterDayAsProgress()
    {
        // Arrange
        var oldestFirst = Sessions("100x10@2*3 80x10@3 85x10@3 90x10@3 95x10@2 100x10@2");

        // Act
        var reasons = Enumerable.Range(4, 5)
            .Select(count => Calculate(Range, [.. oldestFirst.Take(count).Reverse()]).Reason)
            .ToList();

        // Assert
        Assert.DoesNotContain(ProgressionReason.Stalled, reasons);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Calculate_NeverSwitchesStalledOffAgain_WhileARepeatedHistoryStaysInTheStrengthWindow(int extraFlatSessions)
    {
        // Arrange
        var random = new Random(20261201);
        decimal[] loads = [95, 97.5m, 100, 102.5m, 80];
        int?[] efforts = [null, 0, 1, 2, 3];
        var flips = new List<string>();
        var rules = ProgressionRules.Default with
        {
            StallDetection = StallDetectionSettings.Default with { EarlierStalledReadingsForAFlatRun = extraFlatSessions },
        };

        for (var history = 0; history < 20000; history++)
        {
            var oldestFirst = Enumerable.Range(0, random.Next(1, 7))
                .Select(_ => (Load: loads[random.Next(loads.Length)], Reps: random.Next(6, 13), Effort: efforts[random.Next(efforts.Length)]))
                .ToList();
            var reasons = "";

            // Act
            while (oldestFirst.Count < StrengthStateSettings.Default.SessionWindow)
            {
                oldestFirst.Add(oldestFirst[^1]);
                var sessions = oldestFirst
                    .Select((session, index) => new ExerciseSession(
                        FirstDay.AddDays(index),
                        Enumerable.Repeat(Set(session.Reps, session.Load, session.Effort), 3).ToArray()))
                    .ToList();
                var state = StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default);
                reasons += ProgressionCalculator.Calculate(Range, state, rules).Reason == ProgressionReason.Stalled ? 'S' : '.';
            }

            if (reasons.TrimStart('.').Contains('.'))
            {
                flips.Add($"{string.Join(' ', oldestFirst.Select(session => $"{session.Load}x{session.Reps}@{session.Effort}"))} {reasons}");
            }
        }

        // Assert
        Assert.True(flips.Count == 0, $"{flips.Count} flips, for example: {string.Join(" | ", flips.Take(8))}");
    }

    private static List<LoggedSet[]> Sessions(string oldestFirst) =>
        oldestFirst.Split(' ')
            .SelectMany(text =>
            {
                var repeat = text.Split('*');
                var parts = repeat[0].Split('x', '@');
                var weightKg = decimal.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
                var reps = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
                int? repsInReserve = parts.Length > 2 ? int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) : null;
                var session = Enumerable.Repeat(Set(reps, weightKg, repsInReserve), 3).ToArray();

                return Enumerable.Repeat(session, repeat.Length > 1 ? int.Parse(repeat[1], System.Globalization.CultureInfo.InvariantCulture) : 1);
            })
            .ToList();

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
        Assert.Equal((0m, 3, ProgressionReason.Hold), (held.WeightKg, held.Reps, held.Reason));
        Assert.Equal(ProgressionReason.Stalled, stalled.Reason);
        Assert.Equal(ProgressionReason.Hold, previousEasy.Reason);
    }

    [Theory]
    [InlineData(12, 0, 10)]
    [InlineData(5, 0, 3)]
    [InlineData(2, 0, 1)]
    [InlineData(10, 2, 11)]
    public void Calculate_SetsTheRepsOfABodyweightSession_ByTheEffortOfTheLastOne(int reps, int repsInReserve, int expectedReps)
    {
        // Act
        var target = Calculate(Range, [Set(reps, 0, repsInReserve), Set(reps, 0, repsInReserve), Set(reps, 0, repsInReserve)]);

        // Assert
        Assert.Equal(expectedReps, target.Reps);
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
    [InlineData(61.23, 2.5, 56.23)]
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
    [InlineData(31, 2, 33)]
    [InlineData(32, 2, 34)]
    [InlineData(20.1, 1.25, 21.35)]
    [InlineData(61.23, 2.5, 63.73)]
    [InlineData(62.49, 2.5, 64.99)]
    [InlineData(100, 5, 105)]
    public void IncreaseWeight_AddsOneStepToTheLastWeight(double weightKg, double stepKg, double expected)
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
                        if (effort == 0 && weight > 0 && reps >= repsMax)
                        {
                            Assert.Contains(target.Reason, new[] { ProgressionReason.Hold, ProgressionReason.Stalled, ProgressionReason.IncreaseWeight });
                        }
                        else if (effort == 0)
                        {
                            Assert.True(weightKg <= weight);
                            Assert.Contains(target.Reason, new[] { ProgressionReason.Hold, ProgressionReason.Stalled });
                        }

                        Assert.True(target.Reps >= 1);
                        if (weight > 0)
                        {
                            Assert.InRange(target.Reps, repsMin, target.Details.Contains(TargetReasonDetail.StepTooLarge) ? int.MaxValue : repsMax);
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void Calculate_AsksForMoreRepsFirst_WhenTheNextWeightIsABigJump()
    {
        // Arrange
        var cable = new ProgressionSettings(8, 12, 5m);

        // Act
        var first = Calculate(cable, [Set(10, 10, 2), Set(10, 10, 2), Set(10, 10, 2)]);
        var second = Calculate(cable, [Set(12, 10, 2), Set(12, 10, 2), Set(12, 10, 2)], [Set(10, 10, 2), Set(10, 10, 2), Set(10, 10, 2)]);

        // Assert
        Assert.Equal((10m, 11, ProgressionReason.AddRep), (first.WeightKg, first.Reps, first.Reason));
        Assert.Equal((10m, 13, ProgressionReason.AddRep), (second.WeightKg, second.Reps, second.Reason));
        Assert.Equal([TargetReasonDetail.StepTooLarge], second.Details);
    }

    [Theory]
    [InlineData(15, 20, ProgressionReason.AddRep)]
    [InlineData(16, 20, ProgressionReason.IncreaseWeight)]
    [InlineData(16, 10, ProgressionReason.Hold)]
    public void Calculate_StopsAskingForMoreReps_WhenEverySetIsFarAboveTheRange(int reps, int weightKg, ProgressionReason expected)
    {
        // Arrange
        var cable = new ProgressionSettings(8, 12, 5m);

        // Act
        var target = Calculate(cable, [Set(reps, weightKg, 2), Set(reps, weightKg, 2), Set(reps, weightKg, 2)]);

        // Assert
        Assert.Equal(expected, target.Reason);
        if (expected == ProgressionReason.Hold)
        {
            Assert.Equal((10m, reps), (target.WeightKg!.Value, target.Reps));
            Assert.Contains(TargetReasonDetail.StepTooLarge, target.Details);
        }
    }

    [Fact]
    public void Calculate_DoesNotRaiseEarly_WhenTheNextWeightIsNotRealistic()
    {
        // Arrange
        var state = State(new RollingEstimate(400, StrengthEstimateBasis.RirAdjusted, true), StrengthConfidence.High, [Set(9, 100, 3)]);

        // Act
        var target = ProgressionCalculator.Calculate(new ProgressionSettings(8, 12, 20m, 0, 2), state);

        // Assert
        Assert.Equal((ProgressionReason.AddRep, 100m), (target.Reason, target.WeightKg!.Value));
    }

    [Fact]
    public void Calculate_RaisesAByStepOfTenPercent_WhenTwoSessionsInARowWereEasyAtTheTop()
    {
        // Arrange
        var settings = new ProgressionSettings(10, 12, 3m);
        LoggedSet[] top = [Set(12, 30), Set(12, 30), Set(12, 30)];

        // Act
        var once = Calculate(settings, top);
        var twice = Calculate(settings, top, top);

        // Assert
        Assert.Equal((ProgressionReason.AddRep, 30m, 13), (once.Reason, once.WeightKg!.Value, once.Reps));
        Assert.Equal((ProgressionReason.IncreaseWeight, 33m), (twice.Reason, twice.WeightKg!.Value));
        Assert.InRange(twice.Reps, 10, 12);
    }

    [Fact]
    public void Calculate_GoesBackAtOnce_WhenARaiseOnRepsAloneFailsAtTheNewWeight()
    {
        // Arrange
        var cable = new ProgressionSettings(8, 12, 5m);
        LoggedSet[] far = [Set(16, 20, 2), Set(16, 20, 2), Set(16, 20, 2)];
        LoggedSet[] failed = [Set(7, 25, 0), Set(7, 25, 0), Set(6, 25, 0)];

        // Act
        var raised = Calculate(cable, far);
        var back = Calculate(cable, failed, far);

        // Assert
        Assert.Equal((ProgressionReason.IncreaseWeight, 25m), (raised.Reason, raised.WeightKg!.Value));
        Assert.Equal((20m, 12), (back.WeightKg!.Value, back.Reps));
        Assert.Contains(TargetReasonDetail.LoadReduced, back.Details);
    }

    [Fact]
    public void Calculate_DoesNotGoBackAtOnce_WhenTheEarlierRaiseWasANormalOne()
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m);
        LoggedSet[] far = [Set(16, 100, 3), Set(16, 100, 3), Set(16, 100, 3)];
        LoggedSet[] badDay = [Set(7, 102.5m, 0), Set(7, 102.5m, 0), Set(6, 102.5m, 0)];

        // Act
        var target = Calculate(settings, badDay, far);

        // Assert
        Assert.Equal((ProgressionReason.Hold, 102.5m), (target.Reason, target.WeightKg!.Value));
        Assert.DoesNotContain(TargetReasonDetail.LoadReduced, target.Details);
    }

    [Fact]
    public void Calculate_HoldsAtTheCeiling_WhenTheJumpAlreadyFailedOnce()
    {
        // Arrange
        var cable = new ProgressionSettings(8, 12, 5m);

        // Act
        var target = Calculate(
            cable,
            [Set(16, 20, 2), Set(16, 20, 2), Set(16, 20, 2)],
            [Set(15, 20, 2), Set(15, 20, 2), Set(15, 20, 2)],
            [Set(14, 20, 2), Set(14, 20, 2), Set(14, 20, 2)],
            [Set(13, 20, 2), Set(13, 20, 2), Set(13, 20, 2)],
            [Set(12, 20, 2), Set(12, 20, 2), Set(12, 20, 2)],
            [Set(7, 25, 0), Set(7, 25, 0), Set(6, 25, 0)],
            [Set(16, 20, 2), Set(16, 20, 2), Set(16, 20, 2)]);

        // Assert
        Assert.Equal((ProgressionReason.Hold, 20m, 16), (target.Reason, target.WeightKg!.Value, target.Reps));
        Assert.Contains(TargetReasonDetail.StepTooLarge, target.Details);
    }

    [Fact]
    public void Calculate_RaisesAfterThreeEasySessions_InTheDefaultZone()
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m);
        LoggedSet[] easy = [Set(10, 40, 3), Set(10, 40, 3), Set(10, 40, 3)];

        // Act
        var first = Calculate(settings, easy);
        var second = Calculate(settings, easy, easy);
        var third = Calculate(settings, easy, easy, easy);

        // Assert
        Assert.Equal((40m, 11), (first.WeightKg!.Value, first.Reps));
        Assert.Equal((40m, 11), (second.WeightKg!.Value, second.Reps));
        Assert.Equal((42.5m, 8, ProgressionReason.IncreaseWeight), (third.WeightKg!.Value, third.Reps, third.Reason));
        Assert.Contains(TargetReasonDetail.EasierThanTargetEffort, third.Details);
    }

    [Theory]
    [InlineData(4, 95, true)]
    [InlineData(6, 100, false)]
    public void Calculate_LowersAtOnce_WhenAnUnratedStartIsFarTooHeavy(int reps, double expectedKg, bool reduced)
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m);

        // Act
        var target = Calculate(settings, [Set(reps, 100), Set(reps, 100), Set(reps, 100)]);

        // Assert
        Assert.Equal(((decimal)expectedKg, 8), (target.WeightKg!.Value, target.Reps));
        Assert.Equal(reduced, target.Details.Contains(TargetReasonDetail.LoadReduced));
    }

    [Fact]
    public void Calculate_HoldsTheWeight_WhenAnUnratedSetReachedTheRange()
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m);

        // Act
        var target = Calculate(settings, [Set(8, 100), Set(5, 100), Set(4, 100)]);

        // Assert
        Assert.Equal((ProgressionReason.Hold, 100m), (target.Reason, target.WeightKg!.Value));
        Assert.DoesNotContain(TargetReasonDetail.LoadReduced, target.Details);
    }

    [Fact]
    public void Calculate_DoesNotLowerAtOnce_WhenTheWeightWasDoneInRangeBefore()
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m);

        // Act
        var target = Calculate(settings, [Set(4, 100), Set(4, 100), Set(4, 100)], [Set(9, 100), Set(9, 100), Set(9, 100)]);

        // Assert
        Assert.Equal(100m, target.WeightKg!.Value);
        Assert.DoesNotContain(TargetReasonDetail.LoadReduced, target.Details);
    }

    [Fact]
    public void Calculate_KeepsTheOldRule_WhenTheFarTooHeavySetsWereRated()
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m);

        // Act
        var target = Calculate(settings, [Set(4, 100, 0), Set(4, 100, 0), Set(4, 100, 0)]);

        // Assert
        Assert.Equal(100m, target.WeightKg!.Value);
        Assert.DoesNotContain(TargetReasonDetail.LoadReduced, target.Details);
    }

    [Fact]
    public void Calculate_GoesBackToTheLastWeightThatWorked_WhenABigJumpFailsTwice()
    {
        // Arrange
        var cable = new ProgressionSettings(8, 12, 5m);
        LoggedSet[] failed = [Set(4, 15, 0), Set(4, 15, 0), Set(3, 15, 0)];
        LoggedSet[] worked = [Set(12, 10, 2), Set(12, 10, 2), Set(12, 10, 2)];

        // Act
        var once = Calculate(cable, failed, worked);
        var twice = Calculate(cable, failed, failed, worked);

        // Assert
        Assert.Equal((15m, 8, ProgressionReason.Hold), (once.WeightKg, once.Reps, once.Reason));
        Assert.Equal((10m, 12, ProgressionReason.Hold), (twice.WeightKg, twice.Reps, twice.Reason));
        Assert.Contains(TargetReasonDetail.LoadReduced, twice.Details);
    }

    [Theory]
    [InlineData(10, 12, 0)]
    [InlineData(20, 12, 0)]
    public void Calculate_DoesNotRaiseALightExercise_WhenTheSetsWentToFailureAtTheTop(int weightKg, int reps, int repsInReserve)
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m);

        // Act
        var target = Calculate(settings, [Set(reps, weightKg, repsInReserve), Set(reps, weightKg, repsInReserve), Set(reps, weightKg, repsInReserve)]);

        // Assert
        Assert.Equal((ProgressionReason.AddRep, weightKg), (target.Reason, (int)target.WeightKg!.Value));
        Assert.Contains(TargetReasonDetail.StepTooLarge, target.Details);
    }

    [Fact]
    public void Calculate_AsksForMoreRepsFirst_WhenUnratedSetsFaceAStepAboveFivePercent()
    {
        // Act
        var target = Calculate(new ProgressionSettings(8, 12, 1m), [Set(12, 4), Set(12, 4), Set(12, 4)]);

        // Assert
        Assert.Equal((4m, 13, ProgressionReason.AddRep), (target.WeightKg, target.Reps, target.Reason));
    }

    [Fact]
    public void Calculate_RaisesAfterTwoEasySessions_WhenTheRangeIsASingleNumber()
    {
        // Arrange
        var machine = new ProgressionSettings(5, 5, 5m);

        // Act
        var first = Calculate(machine, [Set(5, 55, 3), Set(5, 55, 3), Set(5, 55, 3)]);
        var second = Calculate(machine, [Set(6, 55, 3), Set(6, 55, 3), Set(6, 55, 3)], [Set(5, 55, 3), Set(5, 55, 3), Set(5, 55, 3)]);
        var barbell = Calculate(new ProgressionSettings(5, 5, 2.5m), [Set(5, 100, 2), Set(5, 100, 2), Set(5, 100, 2)]);

        // Assert
        Assert.Equal((55m, 6, ProgressionReason.AddRep), (first.WeightKg, first.Reps, first.Reason));
        Assert.Equal((60m, 5, ProgressionReason.IncreaseWeight), (second.WeightKg, second.Reps, second.Reason));
        Assert.Equal((102.5m, 5, ProgressionReason.IncreaseWeight), (barbell.WeightKg, barbell.Reps, barbell.Reason));
    }

    [Theory]
    [InlineData(8, 12, 12, 62.5, 8)]
    [InlineData(8, 20, 20, 62.5, 15)]
    public void Calculate_AsksForRepsThatFitTheNewWeight_AfterARaise(int repsMin, int repsMax, int reps, double expectedKg, int expectedReps)
    {
        // Act
        var target = Calculate(new ProgressionSettings(repsMin, repsMax, 2.5m), [Set(reps, 60, 2), Set(reps, 60, 2), Set(reps, 60, 2)]);

        // Assert
        Assert.Equal(((decimal)expectedKg, expectedReps, ProgressionReason.IncreaseWeight), (target.WeightKg, target.Reps, target.Reason));
    }

    [Theory]
    [InlineData(5, 12, 2, 6.25, ProgressionReason.IncreaseWeight)]
    [InlineData(10, 5, 0, 8.75, ProgressionReason.Hold)]
    [InlineData(2.5, 5, 0, 1.25, ProgressionReason.Hold)]
    [InlineData(1.25, 5, 0, 0, ProgressionReason.Hold)]
    public void Calculate_MovesAddedWeightOneStep_ForABodyweightExercise(double plateKg, int reps, int repsInReserve, double expectedKg, ProgressionReason reason)
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 1.25m, 1, 3, true);
        var plate = (decimal)plateKg;

        // Act
        var target = Calculate(settings, [Set(reps, plate, repsInReserve), Set(reps, plate, repsInReserve), Set(reps, plate, repsInReserve)]);

        // Assert
        Assert.Equal(((decimal)expectedKg, 8, reason), (target.WeightKg, target.Reps, target.Reason));
    }

    [Theory]
    [InlineData(8, 12, 3, 100, 5, 92.5, 8)]
    [InlineData(3, 5, 8, 80, 10, 87.5, 3)]
    [InlineData(15, 20, 8, 80, 10, 70, 15)]
    public void FirstInThisRange_FitsTheWeightFromTheEstimate_WhenNoSessionBelongsToTheRange(
        int repsMin, int repsMax, int plannedRepsMin, int weightKg, int reps, double expectedKg, int expectedReps)
    {
        // Arrange
        var settings = new ProgressionSettings(repsMin, repsMax, 2.5m, 1, 3);
        var sessions = Enumerable.Range(0, 5)
            .Select(index => new ExerciseSession(
                FirstDay.AddDays(-index),
                [Set(reps, weightKg, 2), Set(reps, weightKg, 2), Set(reps, weightKg, 2)],
                PlannedRepsMin: plannedRepsMin))
            .ToList();
        var state = StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default);

        // Act
        var scoped = RepRangeScope.Comparable(sessions, repsMin, ProgressionRules.Default.RepRangeTolerance);
        var target = ProgressionCalculator.FirstInThisRange(settings, state, ProgressionRules.Default);

        // Assert
        Assert.Empty(scoped);
        Assert.Equal(((decimal)expectedKg, expectedReps, ProgressionReason.Hold), (target.WeightKg!.Value, target.Reps, target.Reason));
        Assert.Equal([TargetReasonDetail.NewRepRange], target.Details);
    }

    [Fact]
    public void FirstInThisRange_KeepsTheLastWeight_WhenTheEstimateIsNotReliable()
    {
        // Arrange
        var settings = new ProgressionSettings(3, 5, 2.5m, 1, 3);
        var sessions = new[] { new ExerciseSession(FirstDay, [Set(10, 80), Set(10, 80), Set(10, 80)], PlannedRepsMin: 8) };
        var state = StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default);

        // Act
        var target = ProgressionCalculator.FirstInThisRange(settings, state, ProgressionRules.Default);

        // Assert
        Assert.Equal((80m, 3, ProgressionReason.Hold), (target.WeightKg!.Value, target.Reps, target.Reason));
    }

    [Fact]
    public void Calculate_ReportsAStall_WhenTheComparableSessionsAreTakenBeforeTheWindow()
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m);
        var sessions = Enumerable.Range(0, 12)
            .Select(index => index % 2 == 0
                ? new ExerciseSession(FirstDay.AddDays(-index), [Set(10, 80, 2), Set(10, 80, 2), Set(10, 80, 2)], PlannedRepsMin: 8)
                : new ExerciseSession(FirstDay.AddDays(-index), [Set(5, 100, 2), Set(5, 100, 2), Set(5, 100, 2)], PlannedRepsMin: 3))
            .ToList();
        var comparable = RepRangeScope.Comparable(sessions, 8, 2);

        // Act
        var target = ProgressionCalculator.Calculate(settings, StrengthStateCalculator.Calculate(comparable, StrengthStateSettings.Default));

        // Assert
        Assert.Equal(6, comparable.Count);
        Assert.Equal(ProgressionReason.Stalled, target.Reason);
    }

    [Fact]
    public void Scope_KeepsTheEstimateOfAllSessions_WhenOnlySomeSessionsAreComparable()
    {
        // Arrange
        var sessions = Enumerable.Range(0, 6)
            .Select(index => index % 3 == 0
                ? new ExerciseSession(FirstDay.AddDays(-index), [Set(10, 80, 2), Set(10, 80, 2), Set(10, 80, 2)], PlannedRepsMin: 8)
                : new ExerciseSession(FirstDay.AddDays(-index), [Set(5, 100, 2), Set(5, 100, 2), Set(5, 100, 2)], PlannedRepsMin: 3))
            .ToList();
        var all = StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default);

        // Act
        var (state, isFirstInThisRange) = RepRangeScope.Scope(all, sessions, 8, null, 2);

        // Assert
        Assert.False(isFirstInThisRange);
        Assert.Equal(2, state.PointsOldestFirst.Count);
        Assert.All(state.PointsOldestFirst, point => Assert.Equal(8, point.PlannedRepsMin));
        Assert.Equal(all.Estimate, state.Estimate);
        Assert.Equal(all.Confidence, state.Confidence);
    }

    [Fact]
    public void Comparable_KeepsSessionsWithoutARangeAndWithinTwoReps()
    {
        // Arrange
        var sessions = new[] { 3, 4, 6, 10, 8 }
            .Select((planned, index) => new ExerciseSession(FirstDay.AddDays(-index), [Set(5, 100, 2)], PlannedRepsMin: planned))
            .Append(new ExerciseSession(FirstDay.AddDays(-5), [Set(5, 100, 2)]))
            .ToList();

        // Act
        var scoped = RepRangeScope.Comparable(sessions, 4, 2);

        // Assert
        Assert.Equal([null, 3, 4, 6], scoped.Select(session => session.PlannedRepsMin).Order().ToArray());
    }

    [Theory]
    [InlineData(21, 102.5, ProgressionReason.IncreaseWeight)]
    [InlineData(30, 100, ProgressionReason.Hold)]
    [InlineData(60, 90, ProgressionReason.Hold)]
    [InlineData(182, 80, ProgressionReason.Hold)]
    [InlineData(365, 80, ProgressionReason.Hold)]
    public void Calculate_StartsLighterAfterABreak(int daysAway, double expectedKg, ProgressionReason expectedReason)
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m);
        var sessions = Enumerable.Range(0, 5)
            .Select(index => new ExerciseSession(FirstDay.AddDays(-index * 2), [Set(12, 100, 2), Set(12, 100, 2), Set(12, 100, 2)]))
            .ToList();
        var state = StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default);

        // Act
        var target = ProgressionCalculator.Calculate(settings, state, ProgressionRules.Default, FirstDay.AddDays(daysAway));

        // Assert
        Assert.Equal(((decimal)expectedKg, 8, expectedReason), (target.WeightKg!.Value, target.Reps, target.Reason));
    }

    [Theory]
    [InlineData(27, 102.5, ProgressionReason.IncreaseWeight)]
    [InlineData(28, 100, ProgressionReason.Hold)]
    [InlineData(55, 100, ProgressionReason.Hold)]
    [InlineData(56, 90, ProgressionReason.Hold)]
    [InlineData(181, 90, ProgressionReason.Hold)]
    [InlineData(182, 80, ProgressionReason.Hold)]
    public void Calculate_SwitchesTheBreakRuleAtTheDayLimits(int daysAway, double expectedKg, ProgressionReason expectedReason)
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m);
        var sessions = Enumerable.Range(0, 5)
            .Select(index => new ExerciseSession(FirstDay.AddDays(-index * 2), [Set(12, 100, 2), Set(12, 100, 2), Set(12, 100, 2)]))
            .ToList();
        var state = StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default);

        // Act
        var target = ProgressionCalculator.Calculate(settings, state, ProgressionRules.Default, FirstDay.AddDays(daysAway));

        // Assert
        Assert.Equal(((decimal)expectedKg, expectedReason), (target.WeightKg!.Value, target.Reason));
    }

    [Fact]
    public void Calculate_NeverStartsHeavierThanTheNormalTarget_AfterABreak()
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 5m);
        LoggedSet[] far = [Set(16, 20, 2), Set(16, 20, 2), Set(16, 20, 2)];
        LoggedSet[] failed = [Set(7, 25, 0), Set(7, 25, 0), Set(6, 25, 0)];
        var sessions = new[] { new ExerciseSession(FirstDay, failed), new ExerciseSession(FirstDay.AddDays(-2), far) };
        var state = StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default);

        // Act
        var target = ProgressionCalculator.Calculate(settings, state, ProgressionRules.Default, FirstDay.AddDays(30));

        // Assert
        Assert.Equal((20m, 8), (target.WeightKg!.Value, target.Reps));
    }

    [Fact]
    public void Calculate_CountsTheBreakFromTheNewestSessionInAnyRange()
    {
        // Arrange
        var sessions = new[]
        {
            new ExerciseSession(FirstDay.AddDays(100), [Set(5, 100, 2), Set(5, 100, 2), Set(5, 100, 2)], PlannedRepsMin: 3),
            new ExerciseSession(FirstDay, [Set(10, 80, 2), Set(10, 80, 2), Set(10, 80, 2)], PlannedRepsMin: 8),
        };
        var all = StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default);
        var (scoped, _) = RepRangeScope.Scope(all, sessions, 8, null, 2);

        // Act
        var daysAway = ProgressionCalculator.DaysAway(scoped, FirstDay.AddDays(101));

        // Assert
        Assert.Equal(1, daysAway);
        Assert.False(ProgressionCalculator.IsAfterBreak(scoped, FirstDay.AddDays(101), ProgressionRules.Default));
    }

    [Fact]
    public void Calculate_KeepsTheWeightAfterABreak_WhenOneStepIsMoreThanAQuarterOfIt()
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 5m);
        var state = StrengthStateCalculator.Calculate([new ExerciseSession(FirstDay, [Set(12, 10, 2), Set(12, 10, 2), Set(12, 10, 2)])], StrengthStateSettings.Default);

        // Act
        var target = ProgressionCalculator.Calculate(settings, state, ProgressionRules.Default, FirstDay.AddDays(200));

        // Assert
        Assert.Equal((10m, 8), (target.WeightKg!.Value, target.Reps));
    }

    [Fact]
    public void Calculate_LowersTheRepsByTheSameShare_ForAnExerciseWithoutWeight()
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 1m);
        var state = StrengthStateCalculator.Calculate([new ExerciseSession(FirstDay, [Set(10, 0, 2), Set(10, 0, 2), Set(10, 0, 2)])], StrengthStateSettings.Default);

        // Act
        var target = ProgressionCalculator.Calculate(settings, state, ProgressionRules.Default, FirstDay.AddDays(200));

        // Assert
        Assert.Equal((0m, 8), (target.WeightKg!.Value, target.Reps));
    }

    [Fact]
    public void Calculate_DoesNotReadTheSessionsBeforeABreakAsADecline()
    {
        // Arrange
        var sessions = new[]
        {
            new ExerciseSession(FirstDay, [Set(8, 80, 2), Set(8, 80, 2), Set(8, 80, 2)]),
            new ExerciseSession(FirstDay.AddDays(-100), [Set(12, 100, 2), Set(12, 100, 2), Set(12, 100, 2)]),
            new ExerciseSession(FirstDay.AddDays(-102), [Set(12, 100, 2), Set(12, 100, 2), Set(12, 100, 2)]),
        };

        // Act
        var state = StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default);

        // Assert
        Assert.Equal(FirstDay, state.TrendRestartsAt);
        Assert.Single(state.TrendPointsOldestFirst);
    }

    [Fact]
    public void Calculate_UsesTheHeaviestWorkingLoad_WhenTheRangeIsOneToThree()
    {
        // Arrange
        var settings = new ProgressionSettings(1, 3, 2.5m);

        // Act
        var target = Calculate(settings, [Set(2, 140, 1), Set(2, 140, 1), Set(2, 140, 1)], [Set(5, 100, 3), Set(3, 130, 2)]);

        // Assert
        Assert.Equal(140m, target.LastWeightKg!.Value);
        Assert.Equal((140m, 3), (target.WeightKg!.Value, target.Reps));
    }

    [Fact]
    public void Calculate_NeverAsksForMoreThanTheApiAccepts()
    {
        // Arrange
        var settings = new ProgressionSettings(8, 12, 2.5m);

        // Act
        var target = Calculate(settings, [Set(12, 2000, 2), Set(12, 2000, 2), Set(12, 2000, 2)]);

        // Assert
        Assert.InRange(target.WeightKg!.Value, 0m, 2000m);
        Assert.InRange(target.Reps, 1, 1000);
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
