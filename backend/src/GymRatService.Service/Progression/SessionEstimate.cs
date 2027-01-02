namespace GymRatService.Service.Progression;

public sealed record SessionEstimate(decimal ValueKg, bool IsLowerBound, decimal QualityWeight, bool HasHighQualitySet);
