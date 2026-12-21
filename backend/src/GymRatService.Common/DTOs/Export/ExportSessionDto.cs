namespace GymRatService.Common.DTOs.Export;

public sealed record ExportSessionDto(
    Guid Id,
    Guid? WorkoutId,
    string? WorkoutName,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    int? DurationSeconds,
    int? Readiness,
    int? SessionRpe,
    DateTimeOffset? SessionRpeRecordedAt,
    int? DurationOverrideSeconds,
    IReadOnlyList<ExportSetDto> Sets,
    IReadOnlyList<ExportJointAcheDto> JointAches);
