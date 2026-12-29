using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class TrendSummarizer
{
    public static TrendSummary Summarize(ProgressionSettings settings, StrengthState state, ProgressionReason targetReason) =>
        Summarize(settings, state, targetReason, CoachStateSettings.Default, ProgressionRules.Default);

    public static TrendSummary Summarize(
        ProgressionSettings settings,
        StrengthState state,
        ProgressionReason targetReason,
        CoachStateSettings coachSettings,
        ProgressionRules rules)
    {
        var dated = state.TrendPointsOldestFirst
            .Where(point => !point.WasLighter)
            .Zip(
                ProgressionCalculator.TrendExposures(settings, state, rules),
                (point, exposure) => new DatedExposure(point.StartedAt, exposure))
            .ToList();
        var assessment = StallDetector.Detect(
            dated.Select(entry => entry.Exposure).ToList(), ProgressionCalculator.TrendDetection(state, rules));
        var trend = assessment.Trend == StallTrend.Stalled && targetReason == ProgressionReason.IncreaseWeight
            ? StallTrend.Flat
            : assessment.Trend;
        var evidence = trend is StallTrend.Flat or StallTrend.Declining or StallTrend.Stalled
            ? dated
                .Where(entry => assessment.ComparableExposuresOldestFirst.Any(exposure => ReferenceEquals(exposure, entry.Exposure)))
                .TakeLast(coachSettings.EvidenceExposureCount)
                .ToList()
            : [];

        return new TrendSummary(
            trend,
            assessment.Evidence,
            assessment.ComparableExposuresOldestFirst.Count,
            evidence,
            dated.Count < rules.StallDetection.MinimumComparableExposures ? state.TrendRestartsAt : null);
    }
}
