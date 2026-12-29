using System.Text.Json.Serialization;

namespace GymRatService.Common.Enums;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum StrengthConfidenceReason
{
    NoEstimate,
    FewSessions,
    EffortDataNotUsed,
    LimitedSessions,
    SparseEffortData,
    LowerBoundOnly,
    NoHighQualitySets,
    InconsistentSessions,
    LongBreak,
    RepsTooHighForEffort,
}
