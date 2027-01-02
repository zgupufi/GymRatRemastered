namespace GymRatService.Common.DTOs.Sessions;

public sealed record CorrectSessionRequest(IReadOnlyList<SessionSetCorrection> Sets);

public sealed record SessionSetCorrection(Guid ExerciseId, int SetNumber, int Reps, decimal WeightKg, int? RepsInReserve);
