using System.Text.Json.Serialization;

namespace GymRatService.Common.Enums;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CoachPattern
{
    StalledAtLimit = 0,
    Stalled = 1,
    DecliningAtLimit = 2,
    FrequentFailure = 3,
    DeloadOffered = 4,
    RepeatedJointAche = 5,
}
