using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record TargetInsight(ExerciseTargetDto Target, TrendSummary Trend, DeloadTrigger? DeloadTrigger, bool HasRepeatedJointAche = false);
