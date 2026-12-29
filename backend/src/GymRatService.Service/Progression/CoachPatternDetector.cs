using GymRatService.Common.DTOs.Coach;
using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class CoachPatternDetector
{
    public static CoachFinding Detect(
        ExerciseTargetDto target,
        TrendSummary trend,
        FailureCount failures,
        bool hasRisingLoad,
        bool hasJointAche,
        int failureWindowDays,
        CoachProposalSettings settings)
    {
        var setsWithEffort = failures.SetCount - failures.SetsWithoutEffortCount;
        var hasFrequentFailure = failures.FailureSetCount >= settings.MinimumFailureSets
            && failures.FailureSetCount >= setsWithEffort * settings.MinimumFailureShare;
        var isAssisted = target.IsAssisted == true;
        var hasRepeatedDeclines = !isAssisted && trend.Evidence.Contains(StallEvidence.RepeatedHighEffortDeclines);

        var evidence = new CoachEvidenceDto(
            trend.ComparableExposureCount,
            hasRepeatedDeclines,
            failures.FailureSetCount,
            setsWithEffort,
            failureWindowDays,
            hasRisingLoad,
            target.Confidence,
            null,
            hasJointAche);

        CoachPattern? pattern = hasJointAche
            ? CoachPattern.RepeatedJointAche
            : IsResponding(target)
            ? null
            : (isAssisted ? StallTrend.NotEnoughData : trend.Trend) switch
            {
                StallTrend.Stalled when hasFrequentFailure || hasRepeatedDeclines => CoachPattern.StalledAtLimit,
                StallTrend.Stalled => CoachPattern.Stalled,
                StallTrend.Declining when hasFrequentFailure => CoachPattern.DecliningAtLimit,
                _ when hasFrequentFailure => CoachPattern.FrequentFailure,
                _ => null,
            };

        return new CoachFinding(pattern, evidence);
    }

    private static bool IsResponding(ExerciseTargetDto target) =>
        target.Deload is not null
        || target.Reason is ProgressionReason.ReducedVolume or ProgressionReason.ReducedLoadAndVolume or ProgressionReason.Deload;
}
