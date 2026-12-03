using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class CoachPatternDetectorTests
{
    [Theory]
    [InlineData(StallTrend.Stalled, false, 3, 12, 0, CoachPattern.StalledAtLimit)]
    [InlineData(StallTrend.Stalled, true, 0, 12, 0, CoachPattern.StalledAtLimit)]
    [InlineData(StallTrend.Stalled, false, 2, 6, 0, CoachPattern.Stalled)]
    [InlineData(StallTrend.Stalled, false, 3, 13, 0, CoachPattern.Stalled)]
    [InlineData(StallTrend.Declining, false, 3, 12, 0, CoachPattern.DecliningAtLimit)]
    [InlineData(StallTrend.Declining, false, 2, 12, 0, null)]
    [InlineData(StallTrend.Progressing, false, 3, 12, 0, CoachPattern.FrequentFailure)]
    [InlineData(StallTrend.NotEnoughData, false, 3, 12, 0, CoachPattern.FrequentFailure)]
    [InlineData(StallTrend.Flat, false, 3, 15, 3, CoachPattern.FrequentFailure)]
    [InlineData(StallTrend.Flat, false, 3, 16, 3, null)]
    [InlineData(StallTrend.Flat, false, 0, 0, 0, null)]
    public void Detect_ReadsThePatternFromTheTrendAndTheSetsAtFailure(
        StallTrend trend, bool repeatedDeclines, int failureSets, int sets, int withoutEffort, CoachPattern? expected)
    {
        // Arrange
        StallEvidence[] evidence = repeatedDeclines ? [StallEvidence.RepeatedHighEffortDeclines] : [];

        // Act
        var finding = Detect(Target(ProgressionReason.Hold), new TrendSummary(trend, evidence, 4, []), new FailureCount(sets, failureSets, withoutEffort));

        // Assert
        Assert.Equal(expected, finding.Pattern);
        Assert.Equal(
            (4, repeatedDeclines, failureSets, sets - withoutEffort, 28, true, (StrengthConfidence?)StrengthConfidence.Medium),
            (finding.Evidence.ComparableSessions, finding.Evidence.RepeatedDeclines, finding.Evidence.FailureSets, finding.Evidence.SetsWithEffort, finding.Evidence.FailureWindowDays, finding.Evidence.RisingLoad, finding.Evidence.Confidence));
    }

    [Theory]
    [InlineData(ProgressionReason.ReducedVolume)]
    [InlineData(ProgressionReason.ReducedLoadAndVolume)]
    [InlineData(ProgressionReason.Deload)]
    public void Detect_FindsNoPattern_WhileTheEngineIsResponding(ProgressionReason reason)
    {
        // Act
        var finding = Detect(Target(reason), new TrendSummary(StallTrend.Stalled, [], 4, []), new FailureCount(6, 6, 0));

        // Assert
        Assert.Null(finding.Pattern);
    }

    [Fact]
    public void Detect_FindsNoPattern_WhileADeloadIsWaiting()
    {
        // Arrange
        var target = Target(ProgressionReason.Stalled) with { Deload = new DeloadTargetDto(Guid.CreateVersion7(), null, true, null, null) };

        // Act
        var finding = Detect(target, new TrendSummary(StallTrend.Stalled, [], 4, []), new FailureCount(6, 6, 0));

        // Assert
        Assert.Null(finding.Pattern);
    }

    private static CoachFinding Detect(ExerciseTargetDto target, TrendSummary trend, FailureCount failures) =>
        CoachPatternDetector.Detect(target, trend, failures, true, 28, CoachProposalSettings.Default);

    private static ExerciseTargetDto Target(ProgressionReason reason) =>
        new(1, Guid.CreateVersion7(), 3, 8, 12, 100m, 8, reason, 100m, [8, 8, 8], StrengthConfidence.Medium);
}
