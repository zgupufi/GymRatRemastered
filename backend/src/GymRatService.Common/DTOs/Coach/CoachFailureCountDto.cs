namespace GymRatService.Common.DTOs.Coach;

public sealed record CoachFailureCountDto(int Sets, int AtFailure, int? WithoutEffort, int? EarlyLimitSessions = null);
