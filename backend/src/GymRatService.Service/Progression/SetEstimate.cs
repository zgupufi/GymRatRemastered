namespace GymRatService.Service.Progression;

public sealed record SetEstimate(decimal ValueKg, SetEstimateKind Kind)
{
    public bool IsLowConfidence => Kind == SetEstimateKind.RepsAndLoad;
}
