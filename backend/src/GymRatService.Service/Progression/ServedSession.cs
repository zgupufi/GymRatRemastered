using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record ServedSession(DateTimeOffset StartedAt, ProgressionReason? Reason);
