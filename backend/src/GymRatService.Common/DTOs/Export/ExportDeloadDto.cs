using GymRatService.Common.Enums;

namespace GymRatService.Common.DTOs.Export;

public sealed record ExportDeloadDto(
    Guid Id,
    Guid ExerciseId,
    string ExerciseName,
    DeloadStatus Status,
    DeloadTrigger Trigger,
    DateTimeOffset CreatedAt,
    DateTimeOffset AvailableFrom,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    DateTimeOffset? ResolvedAt);
