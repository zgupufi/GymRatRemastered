using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record LoadComparison(
    TrainingLoadComparisonStatus Status,
    decimal? EstimatedRecentLoad,
    decimal? EstimatedBaselineAverageLoad,
    decimal? RecentToBaselineRatio);
