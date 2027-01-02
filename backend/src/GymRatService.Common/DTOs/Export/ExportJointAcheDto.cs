namespace GymRatService.Common.DTOs.Export;

public sealed record ExportJointAcheDto(Guid ExerciseId, string ExerciseName, DateTimeOffset RecordedAt);
