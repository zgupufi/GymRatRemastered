namespace GymRatService.Service.Progression;

public sealed record TrainingLoadSession(
    Guid SessionId,
    DateTimeOffset StartedAt,
    int? SessionRpe,
    int? RecordedDurationSeconds,
    int? DurationOverrideSeconds,
    IReadOnlyList<TrainingLoadSet> Sets);
