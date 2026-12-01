namespace GymRatService.Service.Progression;

internal sealed record CombinedEstimate(decimal ValueKg, bool IsLowerBound, IReadOnlyList<WeightedEstimate> Used);
