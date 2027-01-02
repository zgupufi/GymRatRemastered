using System.Text.Json.Serialization;

namespace GymRatService.Common.Enums;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TargetReasonDetail
{
    TopOfRangeReached,
    EasierThanTargetEffort,
    HarderThanTargetEffort,
    RepsBelowRange,
    RepeatedLimitSets,
    LoadReduced,
    StepTooLarge,
    NewRepRange,
    FlatWithoutEffort,
}
