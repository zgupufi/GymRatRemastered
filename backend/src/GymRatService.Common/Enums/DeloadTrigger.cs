using System.Text.Json.Serialization;

namespace GymRatService.Common.Enums;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DeloadTrigger
{
    StallAfterRelief = 0,
    RepeatedDeclines = 1,
    DeclinesWithLowReadiness = 2,
    JointAche = 3,
}
