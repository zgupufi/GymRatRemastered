using System.Text.Json.Serialization;

namespace GymRatService.Common.Enums;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CoachChangeType
{
    FewerSets,
    WiderReps,
    ShiftReps,
    RaiseEffortTarget,
    SmallerStep,
    SwapVariant,
    Deload,
}
