using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record DeloadRecord(
    Guid Id,
    DeloadStatus Status,
    DateTimeOffset AvailableFrom,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    DateTimeOffset? ResolvedAt,
    DeloadTrigger? Trigger = null);
