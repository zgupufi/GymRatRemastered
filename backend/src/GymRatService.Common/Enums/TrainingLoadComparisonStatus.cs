namespace GymRatService.Common.Enums;

public enum TrainingLoadComparisonStatus
{
    Available,
    ShortHistory,
    TooFewActiveWeeks,
    LowRecentCoverage,
    LowBaselineCoverage,
    NoBaselineLoad,
}
