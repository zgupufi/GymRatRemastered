using GymRatService.Common.DTOs.Deloads;
using GymRatService.Repository.Entities;
using GymRatService.Service.Progression;

namespace GymRatService.Service.Mapping;

internal static class DeloadMappings
{
    public static DeloadRecord ToRecord(this Deload deload) => new(
        deload.Id, deload.Status, deload.AvailableFrom, deload.StartsAt, deload.EndsAt, deload.ResolvedAt, deload.Trigger);

    public static DeloadDto ToDto(this Deload deload) => new(
        deload.Id,
        deload.ExerciseId,
        deload.Exercise?.LocalizedName() ?? string.Empty,
        deload.Trigger,
        deload.EndsAt);
}
