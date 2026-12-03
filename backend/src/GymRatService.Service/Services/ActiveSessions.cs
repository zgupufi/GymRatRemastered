using GymRatService.Repository.Entities;

namespace GymRatService.Service.Services;

internal static class ActiveSessions
{
    public static TimeSpan MaximumAge { get; } = TimeSpan.FromHours(12);

    public static WorkoutSession? Current(WorkoutSession? open, DateTimeOffset now) =>
        open is not null && now - open.StartedAt < MaximumAge ? open : null;
}
