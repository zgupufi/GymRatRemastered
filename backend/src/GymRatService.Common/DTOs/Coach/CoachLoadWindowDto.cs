namespace GymRatService.Common.DTOs.Coach;

public sealed record CoachLoadWindowDto(
    int Days,
    int Sessions,
    int SessionsWithoutRpe,
    int SessionsWithoutDuration,
    int SessionsWithLoad,
    decimal? KnownLoad,
    CoachFailureCountDto Failures);
