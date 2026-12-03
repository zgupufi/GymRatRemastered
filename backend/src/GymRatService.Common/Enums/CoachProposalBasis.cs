using System.Text.Json.Serialization;

namespace GymRatService.Common.Enums;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CoachProposalBasis
{
    Pattern = 0,
    UserRequest = 1,
}
