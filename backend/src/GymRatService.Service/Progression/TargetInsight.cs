using GymRatService.Common.DTOs.Targets;

namespace GymRatService.Service.Progression;

public sealed record TargetInsight(ExerciseTargetDto Target, TrendSummary Trend);
