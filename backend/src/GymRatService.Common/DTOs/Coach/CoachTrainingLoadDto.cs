namespace GymRatService.Common.DTOs.Coach;

public sealed record CoachTrainingLoadDto(
    CoachLoadWindowDto Recent,
    CoachLoadWindowDto Baseline,
    string Comparison,
    decimal? EstimatedRecentLoad,
    decimal? EstimatedBaselineWeeklyLoad,
    decimal? RecentToBaselineRatio);
