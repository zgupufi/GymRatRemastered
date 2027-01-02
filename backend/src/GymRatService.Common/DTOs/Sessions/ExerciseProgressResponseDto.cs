namespace GymRatService.Common.DTOs.Sessions;

public sealed record ExerciseProgressResponseDto(IReadOnlyList<ExerciseProgressDto> Points, int OmittedDays, bool? IsAssisted = null);
