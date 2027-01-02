namespace GymRatService.Service.Progression;

public sealed record SessionLoad(
    Guid SessionId,
    DateTimeOffset StartedAt,
    int? SessionRpe,
    int? DurationSeconds,
    decimal? Load,
    FailureCount Failures);
