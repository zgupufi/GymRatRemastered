namespace GymRatService.Common.DTOs.Coach;

public sealed record CoachTrendDto(
    string State,
    IReadOnlyList<string>? Evidence,
    int ComparableSessions,
    IReadOnlyList<string>? ComparedOldestFirst,
    DateOnly? RestartedAtDeload);
