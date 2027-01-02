namespace GymRatService.Common.DTOs.Workouts;

public sealed record RecentWorkoutDto(Guid Id, string Name, IReadOnlyList<Guid> ExerciseIds);
