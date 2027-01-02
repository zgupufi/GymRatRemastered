namespace GymRatService.Service.Progression;

public sealed record ProgressEstimate(LoggedSet BestSet, decimal ValueKg, bool IsLowConfidence);
