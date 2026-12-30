using GymRatService.Common.Constants;

namespace GymRatService.Service.Progression;

public sealed record ProgressionSettings(
    int RepsMin,
    int RepsMax,
    decimal WeightStepKg,
    int RirMin = EffortZones.DefaultMin,
    int RirMax = EffortZones.DefaultMax,
    bool IsAddedToBodyweight = false,
    bool IsAssisted = false)
{
    public int TargetRepsInReserve => (RirMin + RirMax + 1) / 2;
}
