using GymRatService.Common.Enums;

namespace GymRatService.Common.DTOs.Export;

public sealed record ExportCustomExerciseDto(
    Guid Id,
    string Name,
    MuscleGroup MainMuscle,
    Equipment Equipment,
    string? Note,
    string? YoutubeLink,
    DateTimeOffset? ArchivedAt);
