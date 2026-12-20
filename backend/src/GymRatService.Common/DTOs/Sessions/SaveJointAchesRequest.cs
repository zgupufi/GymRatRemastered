namespace GymRatService.Common.DTOs.Sessions;

public sealed record SaveJointAchesRequest(IReadOnlyList<Guid>? ExerciseIds);
