namespace GymRatService.Service.Progression;

public sealed record TrendExposure(
    DateTimeOffset StartedAt,
    decimal WeightKg,
    int TypicalReps,
    int? TypicalRepsInReserve,
    int SetCount,
    int TotalReps);
