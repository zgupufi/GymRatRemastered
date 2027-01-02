using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class StrengthStateCalculatorTests
{
    private static readonly DateTimeOffset FirstDay = new(2026, 1, 1, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Calculate_ReturnsNoEstimateWithLowConfidence_WithoutSessions()
    {
        // Act
        var state = Calculate();

        // Assert
        Assert.Null(state.Estimate);
        Assert.Equal(StrengthConfidence.Low, state.Confidence);
        Assert.Equal([StrengthConfidenceReason.NoEstimate], state.ConfidenceReasons);
        Assert.Empty(state.PointsOldestFirst);
        Assert.Equal(0, state.ExposureCount);
        Assert.Equal(0, state.MaximumEffortSetCount);
    }

    [Fact]
    public void Calculate_IgnoresASessionWithoutSets()
    {
        // Act
        var state = Calculate(Session(0));

        // Assert
        Assert.Equal(0, state.ExposureCount);
        Assert.Empty(state.PointsOldestFirst);
    }

    [Fact]
    public void Calculate_LeavesASetAboveTwelveRepsOutOfTheRirAdjustedEstimate()
    {
        // Act
        var state = Calculate(Session(0, Set(15, 100, 1), Set(6, 100, 1)));

        // Assert
        Assert.Equal(new RollingEstimate(Epley(100, 7), StrengthEstimateBasis.RirAdjusted, false), state.Estimate);
    }

    [Fact]
    public void Calculate_EstimatesFromASingleSession_WithLowConfidence()
    {
        // Act
        var state = Calculate(Session(0, Set(8, 100, 2)));

        // Assert
        Assert.Equal(new RollingEstimate(Epley(100, 10), StrengthEstimateBasis.RirAdjusted, false), state.Estimate);
        Assert.Equal(StrengthConfidence.Low, state.Confidence);
        Assert.Equal([StrengthConfidenceReason.FewSessions], state.ConfidenceReasons);
        Assert.Equal(1, state.ExposureCount);
    }

    [Fact]
    public void Calculate_WeighsTheNewerOfTwoSessionsMore()
    {
        // Act
        var state = Calculate(Session(7, Set(8, 100, 2)), Session(0, Set(8, 90, 2)));

        // Assert
        AssertClose((Epley(100, 10) + 0.8m * Epley(90, 10)) / 1.8m, state.Estimate!.ValueKg);
        Assert.Equal([FirstDay, FirstDay.AddDays(7)], state.PointsOldestFirst.Select(point => point.StartedAt));
        Assert.Equal(StrengthConfidence.Low, state.Confidence);
    }

    [Theory]
    [InlineData(2, StrengthConfidence.Low)]
    [InlineData(3, StrengthConfidence.Medium)]
    [InlineData(4, StrengthConfidence.Medium)]
    [InlineData(5, StrengthConfidence.High)]
    public void Calculate_RaisesTheConfidenceWithTheNumberOfSessions(int count, StrengthConfidence expected)
    {
        // Act
        var state = Calculate(Repeat(count, Set(8, 100, 2)));

        // Assert
        Assert.Equal(expected, state.Confidence);
        Assert.Equal(expected == StrengthConfidence.High, state.ConfidenceReasons.Count == 0);
    }

    [Fact]
    public void Calculate_UsesOnlyTheEightNewestSessions_ByDefault()
    {
        // Arrange
        var old = Enumerable.Range(0, 4).Select(week => Session(week * 7, Set(8, 200, 0)));
        var recent = Enumerable.Range(4, 8).Select(week => Session(week * 7, Set(8, 100, 2)));

        // Act
        var state = Calculate([.. old, .. recent]);

        // Assert
        Assert.Equal(8, state.ExposureCount);
        Assert.Equal(8, state.PointsOldestFirst.Count);
        Assert.Equal(FirstDay.AddDays(28), state.PointsOldestFirst[0].StartedAt);
        AssertClose(Epley(100, 10), state.Estimate!.ValueKg);
        Assert.Equal(0, state.MaximumEffortSetCount);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(10)]
    public void Calculate_FollowsAWindowInsideTheBounds(int window)
    {
        // Act
        var state = StrengthStateCalculator.Calculate(Repeat(12, Set(8, 100, 2)), new StrengthStateSettings { SessionWindow = window });

        // Assert
        Assert.Equal(window, state.ExposureCount);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(11)]
    public void Settings_RejectAWindowOutsideTheBounds(int window)
    {
        // Act and Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => new StrengthStateSettings { SessionWindow = window });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(5)]
    public void Calculate_LimitsTheInfluenceOfOneOutlierSession(int outlierIndex)
    {
        // Arrange
        var sessions = Enumerable.Range(0, 6)
            .Select(index => Session(index * 7, Set(8, index == outlierIndex ? 200 : 100, 2)))
            .ToArray();

        // Act
        var state = Calculate(sessions);

        // Assert
        Assert.InRange(state.Estimate!.ValueKg, Epley(100, 10), Epley(100, 10) * 1.04m);
        Assert.Equal(StrengthConfidence.Medium, state.Confidence);
        Assert.Equal([StrengthConfidenceReason.InconsistentSessions], state.ConfidenceReasons);
        Assert.Equal(Epley(200, 10), state.PointsOldestFirst[outlierIndex].RirAdjusted!.ValueKg);
    }

    [Fact]
    public void Calculate_FollowsALoadChangeThatLastsThreeSessions()
    {
        // Arrange
        var before = Enumerable.Range(0, 5).Select(week => Session(week * 7, Set(8, 100, 2)));
        var after = Enumerable.Range(5, 3).Select(week => Session(week * 7, Set(8, 75, 2)));

        // Act
        var state = Calculate([.. before, .. after]);

        // Assert
        Assert.InRange(state.Estimate!.ValueKg, Epley(75, 10), Epley(75, 10) * 1.08m);
    }

    [Fact]
    public void Calculate_KeepsAHeavyTopSet_ThatTheMostCommonWeightWouldDrop()
    {
        // Act
        var point = Point(Set(5, 110, 1), Set(8, 100, 2), Set(8, 100, 2), Set(8, 100, 2));

        // Assert
        Assert.Equal([110m, 100m, 100m, 100m], point.TopSets.Select(set => set.Set.WeightKg));
        AssertClose((Epley(110, 6) + 3 * Epley(100, 10)) / 4, point.RirAdjusted!.ValueKg);
    }

    [Fact]
    public void Calculate_LeavesOutWarmUpsAndBackOffSets()
    {
        // Act
        var point = Point(Set(10, 40), Set(8, 60, 3), Set(5, 80, 3), Set(8, 100, 2), Set(8, 100, 1), Set(12, 70, 2));

        // Assert
        Assert.Equal([100m, 100m], point.TopSets.Select(set => set.Set.WeightKg));
        AssertClose((Epley(100, 10) + Epley(100, 9)) / 2, point.RirAdjusted!.ValueKg);
    }

    [Theory]
    [InlineData(90, 1)]
    [InlineData(90.01, 2)]
    public void Calculate_CountsASetAsATopSet_WhenItsLoadIsLessThanTenPercentBelowTheHeaviest(double lighterKg, int expected)
    {
        // Act
        var point = Point(Set(8, 100, 2), Set(8, (decimal)lighterKg, 2));

        // Assert
        Assert.Equal(expected, point.TopSets.Count);
    }

    [Fact]
    public void Calculate_MeasuresTopSetsAgainstTheWorkingLoad_NotAHeavySingle()
    {
        // Act
        var point = Point(Set(1, 130, 0), Set(5, 100, 1), Set(5, 100, 1));

        // Assert
        Assert.Equal([130m, 100m, 100m], point.TopSets.Select(set => set.Set.WeightKg));
    }

    [Fact]
    public void Calculate_UsesTheHeaviestLoad_WhenNoSetReachesThreeReps()
    {
        // Act
        var point = Point(Set(2, 80, 2), Set(2, 100, 1), Set(1, 110, 0));

        // Assert
        Assert.Equal([100m, 110m], point.TopSets.Select(set => set.Set.WeightKg));
    }

    [Fact]
    public void Calculate_WeighsSetsByQuality_SoAWeakSetCannotDominate()
    {
        // Act
        var point = Point(Set(8, 100, 2), Set(2, 100, 1));

        // Assert
        AssertClose((Epley(100, 10) + 0.6m * Epley(100, 3)) / 1.6m, point.RirAdjusted!.ValueKg);
        AssertClose(0.8m, point.RirAdjusted.QualityWeight);
    }

    [Theory]
    [InlineData(5, 100, false)]
    [InlineData(12, 108, true)]
    public void Calculate_CountsAnEasySet_OnlyWhenItsLowerBoundIsAboveTheExactSets(int easyReps, int easyWeightKg, bool counted)
    {
        // Arrange
        var exact = Epley(100, 10);
        var easy = Epley(easyWeightKg, easyReps + 3);

        // Act
        var point = Point(Set(8, 100, 2), Set(easyReps, easyWeightKg, 3));

        // Assert
        AssertClose(counted ? (exact + 0.6m * easy) / 1.6m : exact, point.RirAdjusted!.ValueKg);
        Assert.False(point.RirAdjusted.IsLowerBound);
    }

    [Fact]
    public void Calculate_MarksTheEstimateAsALowerBound_WhenEverySetWasEasy()
    {
        // Act
        var state = Calculate(Repeat(6, Set(8, 100, 3)));

        // Assert
        Assert.True(state.Estimate!.IsLowerBound);
        Assert.All(state.PointsOldestFirst, point => Assert.True(point.RirAdjusted!.IsLowerBound));
        Assert.Equal(StrengthConfidence.Medium, state.Confidence);
        Assert.Equal([StrengthConfidenceReason.LowerBoundOnly, StrengthConfidenceReason.NoHighQualitySets], state.ConfidenceReasons);
    }

    [Fact]
    public void Calculate_DoesNotLowerTheEstimate_ForANewerEasySession()
    {
        // Arrange
        var hard = Enumerable.Range(0, 5).Select(week => Session(week * 7, Set(8, 100, 1)));

        // Act
        var state = Calculate([.. hard, Session(35, Set(5, 80, 3))]);

        // Assert
        AssertClose(Epley(100, 9), state.Estimate!.ValueKg);
        Assert.False(state.Estimate.IsLowerBound);
        Assert.DoesNotContain(StrengthConfidenceReason.InconsistentSessions, state.ConfidenceReasons);
    }

    [Fact]
    public void Calculate_AddsARepsTooHighReason_WhenRatingsExistOnlyAbove12Reps()
    {
        // Act
        var state = Calculate(Repeat(6, Set(16, 40, 2), Set(16, 40, 2), Set(16, 40, 2)));

        // Assert
        Assert.Equal(StrengthEstimateBasis.RepsAndLoad, state.Estimate!.Basis);
        Assert.Equal([StrengthConfidenceReason.EffortDataNotUsed, StrengthConfidenceReason.RepsTooHighForEffort], state.ConfidenceReasons);
    }

    [Fact]
    public void Calculate_DoesNotAddARepsTooHighReason_WithoutAnyRating()
    {
        // Act
        var state = Calculate(Repeat(6, Set(16, 40), Set(16, 40), Set(16, 40)));

        // Assert
        Assert.DoesNotContain(StrengthConfidenceReason.RepsTooHighForEffort, state.ConfidenceReasons);
    }

    [Fact]
    public void Calculate_DoesNotAddARepsTooHighReason_WhenOnlyOlderSessionsWereRated()
    {
        // Arrange
        var sessions = new[]
        {
            new ExerciseSession(FirstDay.AddDays(2), [Set(16, 40), Set(16, 40), Set(16, 40)]),
            new ExerciseSession(FirstDay, [Set(16, 40, 2), Set(16, 40, 2), Set(16, 40, 2)]),
        };

        // Act
        var state = StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default);

        // Assert
        Assert.DoesNotContain(StrengthConfidenceReason.RepsTooHighForEffort, state.ConfidenceReasons);
    }

    [Fact]
    public void Calculate_FallsBackToRepsAndLoad_WithoutAnyEffortData()
    {
        // Act
        var state = Calculate(Repeat(6, Set(8, 100), Set(8, 100)));

        // Assert
        Assert.Equal(StrengthEstimateBasis.RepsAndLoad, state.Estimate!.Basis);
        AssertClose(Epley(100, 8), state.Estimate.ValueKg);
        Assert.All(state.PointsOldestFirst, point => Assert.Null(point.RirAdjusted));
        Assert.Equal(StrengthConfidence.Low, state.Confidence);
        Assert.Equal([StrengthConfidenceReason.EffortDataNotUsed], state.ConfidenceReasons);
    }

    [Fact]
    public void Calculate_LeavesASetWithoutEffort_OutOfTheEffortEstimate()
    {
        // Act
        var point = Point(Set(8, 100, 2), Set(8, 100));

        // Assert
        AssertClose(Epley(100, 10), point.RirAdjusted!.ValueKg);
    }

    [Fact]
    public void Calculate_DoesNotMixTheTwoBases_WhenOnlySomeSessionsHaveEffortData()
    {
        // Arrange
        var logged = Enumerable.Range(0, 2).Select(week => Session(week * 7, Set(8, 100, 2)));
        var unlogged = Enumerable.Range(2, 2).Select(week => Session(week * 7, Set(8, 100)));

        // Act
        var state = Calculate([.. logged, .. unlogged, Session(28, Set(8, 100, 2))]);

        // Assert
        Assert.Equal(StrengthEstimateBasis.RirAdjusted, state.Estimate!.Basis);
        AssertClose(Epley(100, 10), state.Estimate.ValueKg);
    }

    [Fact]
    public void Calculate_ReportsSparseEffortData_WhenMostSessionsHaveNone()
    {
        // Arrange
        var unlogged = Enumerable.Range(0, 5).Select(week => Session(week * 7, Set(8, 100)));
        var logged = Enumerable.Range(5, 3).Select(week => Session(week * 7, Set(8, 100, 2)));

        // Act
        var state = Calculate([.. unlogged, .. logged]);

        // Assert
        Assert.Equal(StrengthConfidence.Medium, state.Confidence);
        Assert.Equal([StrengthConfidenceReason.LimitedSessions, StrengthConfidenceReason.SparseEffortData], state.ConfidenceReasons);
    }

    [Fact]
    public void Calculate_ReturnsToRepsAndLoad_WhenEffortDataIsOlderThanTheThreeNewestSessions()
    {
        // Arrange
        var unlogged = Enumerable.Range(1, 3).Select(week => Session(week * 7, Set(8, 100)));

        // Act
        var state = Calculate([Session(0, Set(8, 100, 2)), .. unlogged]);

        // Assert
        Assert.Equal(StrengthEstimateBasis.RepsAndLoad, state.Estimate!.Basis);
        AssertClose(Epley(100, 8), state.Estimate.ValueKg);
    }

    [Fact]
    public void Calculate_KeepsBodyweightSessionsAsExposures_WithoutAnEstimate()
    {
        // Act
        var state = Calculate(Repeat(3, Set(12, 0, 0), Set(10, 0, 0)));

        // Assert
        Assert.Null(state.Estimate);
        Assert.Equal(StrengthConfidence.Low, state.Confidence);
        Assert.Equal([StrengthConfidenceReason.NoEstimate], state.ConfidenceReasons);
        Assert.Equal(3, state.ExposureCount);
        Assert.Equal(6, state.MaximumEffortSetCount);
        Assert.All(state.PointsOldestFirst, point => Assert.Equal(2, point.TopSets.Count));
    }

    [Fact]
    public void Calculate_CountsEverySetAtZeroRepsInReserve_IncludingBackOffs()
    {
        // Act
        var state = Calculate(
            Session(0, Set(8, 100, 0), Set(10, 70, 0), Set(8, 100, 1)),
            Session(7, Set(8, 100, 0), Set(8, 100)));

        // Assert
        Assert.Equal([2, 1], state.PointsOldestFirst.Select(point => point.MaximumEffortSetCount));
        Assert.Equal(3, state.MaximumEffortSetCount);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 2)]
    [InlineData(3, 3)]
    [InlineData(4, 4)]
    [InlineData(2, 6)]
    public void Calculate_LeavesIgnoredLowerBoundsOutOfTheOutlierLimit(int hardCount, int easyCount)
    {
        // Arrange
        var hard = Enumerable.Range(0, hardCount).Select(week => Session(week * 7, Set(8, 100, 2)));
        var easy = Enumerable.Range(hardCount, easyCount).Select(week => Session(week * 7, Set(5, 80, 3)));

        // Act
        var state = Calculate([.. hard, .. easy]);

        // Assert
        AssertClose(Epley(100, 10), state.Estimate!.ValueKg);
        Assert.False(state.Estimate.IsLowerBound);
        Assert.DoesNotContain(StrengthConfidenceReason.InconsistentSessions, state.ConfidenceReasons);
    }

    [Theory]
    [InlineData(60, 1)]
    [InlineData(69.99, 1)]
    public void Calculate_DoesNotLetAWarmUpBecomeATopSet_WhenTheHeavyWorkIsDoubles(double warmUpKg, int repsInReserve)
    {
        // Act
        var state = Calculate(Repeat(5, Set(5, (decimal)warmUpKg, 2), Set(2, 100, repsInReserve), Set(2, 100, 1), Set(2, 100, 1)));

        // Assert
        AssertClose(Epley(100, 3), state.Estimate!.ValueKg);
        Assert.Equal([StrengthConfidenceReason.NoHighQualitySets], state.ConfidenceReasons);
        Assert.All(state.PointsOldestFirst, point => Assert.Equal(3, point.TopSets.Count));
    }

    [Fact]
    public void Calculate_KeepsTheWorkingSets_WhenTheirLoadIsSeventyPercentOfAHeavySingle()
    {
        // Act
        var point = Point(Set(1, 100, 0), Set(8, 70, 2), Set(8, 70, 2));

        // Assert
        Assert.Equal([100m, 70m, 70m], point.TopSets.Select(set => set.Set.WeightKg));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(4, 1)]
    [InlineData(7, 1)]
    [InlineData(2, 2)]
    [InlineData(1, 3)]
    [InlineData(5, 3)]
    public void Calculate_KeepsTheHeavierUnloggedHistory_OverLightEasySessions(int unloggedCount, int easyCount)
    {
        // Arrange
        var unlogged = Enumerable.Range(0, unloggedCount).Select(week => Session(week * 7, Set(8, 100)));
        var easy = Enumerable.Range(unloggedCount, easyCount).Select(week => Session(week * 7, Set(5, 80, 3)));

        // Act
        var state = Calculate([.. unlogged, .. easy]);

        // Assert
        Assert.Equal(StrengthEstimateBasis.RepsAndLoad, state.Estimate!.Basis);
        AssertClose(Epley(100, 8), state.Estimate.ValueKg);
        Assert.False(state.Estimate.IsLowerBound);
        Assert.Contains(StrengthConfidenceReason.EffortDataNotUsed, state.ConfidenceReasons);
    }

    [Fact]
    public void Calculate_UsesAnEasyBound_WhenItIsNotBelowTheRepsAndLoadValue()
    {
        // Arrange
        var unlogged = Repeat(5, Set(8, 100));

        // Act
        var state = Calculate([.. unlogged, Session(35, Set(8, 100, 3))]);

        // Assert
        Assert.Equal(StrengthEstimateBasis.RirAdjusted, state.Estimate!.Basis);
        Assert.True(state.Estimate.IsLowerBound);
        AssertClose(Epley(100, 11), state.Estimate.ValueKg);
    }

    [Fact]
    public void Calculate_WeighsASessionByTheQualityOfItsSets()
    {
        // Act
        var state = Calculate(Session(0, Set(8, 100, 2)), Session(7, Set(11, 100, 2)));

        // Assert
        AssertClose((0.6m * Epley(100, 13) + 0.8m * Epley(100, 10)) / 1.4m, state.Estimate!.ValueKg);
    }

    [Fact]
    public void Calculate_DoesNotReportSparseEffortData_WhenExactlyHalfOfTheSessionsHaveIt()
    {
        // Arrange
        var unlogged = Enumerable.Range(0, 3).Select(week => Session(week * 7, Set(8, 100)));
        var logged = Enumerable.Range(3, 3).Select(week => Session(week * 7, Set(8, 100, 2)));

        // Act
        var state = Calculate([.. unlogged, .. logged]);

        // Assert
        Assert.Equal([StrengthConfidenceReason.LimitedSessions], state.ConfidenceReasons);
    }

    [Fact]
    public void Calculate_UsesEffortData_FromTheThirdNewestSession()
    {
        // Act
        var state = Calculate(Session(0, Set(8, 100, 2)), Session(7, Set(8, 100)), Session(14, Set(8, 100)));

        // Assert
        Assert.Equal(StrengthEstimateBasis.RirAdjusted, state.Estimate!.Basis);
    }

    private static StrengthState Calculate(params ExerciseSession[] sessions) =>
        StrengthStateCalculator.Calculate(sessions, StrengthStateSettings.Default);

    private static SessionStrengthPoint Point(params LoggedSet[] sets) =>
        Assert.Single(Calculate(Session(0, sets)).PointsOldestFirst);

    private static ExerciseSession Session(int day, params LoggedSet[] sets) => new(FirstDay.AddDays(day), sets);

    private static ExerciseSession[] Repeat(int count, params LoggedSet[] sets) =>
        Enumerable.Range(0, count).Select(week => Session(week * 7, sets)).ToArray();

    private static LoggedSet Set(int reps, decimal weightKg, int? repsInReserve = null) => new(reps, weightKg, repsInReserve);

    private static decimal Epley(decimal weightKg, int repsToFailure) => OneRepMaxFormula.Estimate(weightKg, repsToFailure);

    private static void AssertClose(decimal expected, decimal actual) => Assert.InRange(actual, expected - 0.000001m, expected + 0.000001m);
}
