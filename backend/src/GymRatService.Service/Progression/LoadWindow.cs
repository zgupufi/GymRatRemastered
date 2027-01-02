namespace GymRatService.Service.Progression;

public sealed record LoadWindow(
    int SessionCount,
    int SessionsWithoutRpe,
    int SessionsWithoutDuration,
    int SessionsWithLoad,
    decimal? KnownLoad,
    FailureCount Failures);
