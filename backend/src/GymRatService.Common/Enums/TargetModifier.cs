using System.Text.Json.Serialization;

namespace GymRatService.Common.Enums;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TargetModifier
{
    ReadinessHeldWeight,
    ReadinessHeldReps,
    ReadinessKeptStep,
    ReadinessRaisedEffort,
    RisingLoad,
    RepeatedFailures,
    JointAcheHeldWeight,
}
