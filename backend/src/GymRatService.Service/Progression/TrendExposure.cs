namespace GymRatService.Service.Progression;

public sealed record TrendExposure(
    decimal WeightKg,
    int TypicalReps,
    int? TypicalRepsInReserve,
    int SetCount,
    int TotalReps);
