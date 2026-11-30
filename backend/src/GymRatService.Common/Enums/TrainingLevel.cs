using System.Text.Json.Serialization;

namespace GymRatService.Common.Enums;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TrainingLevel
{
    Beginner = 0,
    Intermediate = 1,
    Advanced = 2,
}
