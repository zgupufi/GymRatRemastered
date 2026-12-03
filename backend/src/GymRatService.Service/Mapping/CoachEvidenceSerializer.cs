using System.Text.Json;
using GymRatService.Common.DTOs.Coach;

namespace GymRatService.Service.Mapping;

internal static class CoachEvidenceSerializer
{
    public static string Serialize(CoachEvidenceDto evidence) => JsonSerializer.Serialize(evidence);

    public static CoachEvidenceDto? Deserialize(string? json) =>
        string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<CoachEvidenceDto>(json);
}
