using GymRatService.Common.Enums;

namespace GymRatService.Common.DTOs.Deloads;

public sealed record DeloadDto(
    Guid Id,
    Guid ExerciseId,
    string ExerciseName,
    DeloadTrigger Trigger,
    DateTimeOffset? EndsAt);
