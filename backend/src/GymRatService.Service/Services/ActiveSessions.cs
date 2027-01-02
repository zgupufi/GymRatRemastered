using System.Buffers.Binary;
using GymRatService.Repository.Entities;

namespace GymRatService.Service.Services;

internal static class ActiveSessions
{
    public static TimeSpan MaximumAge { get; } = TimeSpan.FromHours(12);

    public static WorkoutSession? Current(WorkoutSession? open, DateTimeOffset now) =>
        open is not null && now - open.StartedAt < MaximumAge ? open : null;

    public static bool IsAbandoned(WorkoutSession open, DateTimeOffset now) =>
        open.WorkoutId is null || now - open.StartedAt >= MaximumAge;

    public static (DateTimeOffset FinishedAt, int DurationSeconds) EndAtLastSet(
        WorkoutSession session, IReadOnlyList<Guid> setIds, DateTimeOffset now)
    {
        var latest = setIds.Count == 0 ? session.StartedAt : setIds.Select(TimeOf).Max();
        var ceiling = session.StartedAt + MaximumAge < now ? session.StartedAt + MaximumAge : now;
        var finishedAt = latest < session.StartedAt ? session.StartedAt : latest > ceiling ? ceiling : latest;

        return (finishedAt, (int)Math.Max(0, (finishedAt - session.StartedAt).TotalSeconds));
    }

    public static DateTimeOffset TimeOf(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes, bigEndian: true, out _);

        if (bytes[6] >> 4 != 7)
        {
            return DateTimeOffset.MinValue;
        }

        return DateTimeOffset.FromUnixTimeMilliseconds((long)(BinaryPrimitives.ReadUInt64BigEndian(bytes) >> 16));
    }
}
