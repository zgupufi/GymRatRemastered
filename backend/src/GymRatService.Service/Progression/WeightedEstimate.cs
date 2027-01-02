namespace GymRatService.Service.Progression;

internal sealed record WeightedEstimate(decimal Kg, bool IsLowerBound, decimal Weight, bool IsHighQuality);
