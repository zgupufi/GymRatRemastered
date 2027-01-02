using System.Text.Json.Serialization;

namespace GymRatService.Common.Enums;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DeloadStatus
{
    Accepted = 0,
    Declined = 1,
    Cancelled = 2,
    Ended = 3,
    Expired = 4,
}
