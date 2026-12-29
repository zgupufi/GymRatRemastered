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

    [Theory]
    [InlineData(StallTrend.Stalled, 0, false, null)]
    [InlineData(StallTrend.Declining, 0, false, null)]
    [InlineData(StallTrend.Stalled, 0, true, CoachPattern.RepeatedJointAche)]
    [InlineData(StallTrend.Stalled, 3, false, CoachPattern.FrequentFailure)]
    public void Detect_IgnoresTheTrend_ForAnAssistedExercise(StallTrend trend, int failureSets, bool hasJointAche, CoachPattern? expected)
    {
        // Arrange
        var target = Target(ProgressionReason.Hold) with { IsAssisted = true };

        // Act
        var finding = CoachPatternDetector.Detect(
            target, new TrendSummary(trend, [StallEvidence.RepeatedHighEffortDeclines], 4, []), new FailureCount(12, failureSets, 0), true, hasJointAche, 28, CoachProposalSettings.Default);

        // Assert
        Assert.Equal(expected, finding.Pattern);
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

    [Fact]
    public void Detect_FindsRepeatedJointAche_WithoutAnOpenDeloadOffer()
    {
        // Act
        var finding = Detect(Target(ProgressionReason.Hold), new TrendSummary(StallTrend.Progressing, [], 4, []), new FailureCount(0, 0, 0), hasJointAche: true);

        // Assert
        Assert.Equal(CoachPattern.RepeatedJointAche, finding.Pattern);
        Assert.True(finding.Evidence.JointAche);
    }

    [Fact]
    public void Detect_FindsNoJointAche_WhenTheAcheIsNotRepeated()
    {
        // Act
        var finding = Detect(Target(ProgressionReason.Hold), new TrendSummary(StallTrend.Progressing, [], 4, []), new FailureCount(0, 0, 0));

        // Assert
        Assert.Null(finding.Pattern);
        Assert.False(finding.Evidence.JointAche);
    }

    private static CoachFinding Detect(ExerciseTargetDto target, TrendSummary trend, FailureCount failures, bool hasJointAche = false) =>
        CoachPatternDetector.Detect(target, trend, failures, true, hasJointAche, 28, CoachProposalSettings.Default);

    private static ExerciseTargetDto Target(ProgressionReason reason) =>
        new(1, Guid.CreateVersion7(), 3, 8, 12, 100m, 8, reason, 100m, [8, 8, 8], StrengthConfidence.Medium);
}
