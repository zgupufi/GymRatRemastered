using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record DeloadTimeline(DeloadRecord? Current, DateTimeOffset? TrendRestartsAt, DateTimeOffset? DeclinedAt, DateTimeOffset? AcheDeclinedAt = null)
{
    public static DeloadTimeline Empty { get; } = new(null, null, null);

    public static DeloadTimeline From(IReadOnlyList<DeloadRecord> records, DateTimeOffset reference) =>
        From(records, reference, DeloadSettings.Default);

    public static DeloadTimeline From(IReadOnlyList<DeloadRecord> records, DateTimeOffset reference, DeloadSettings settings) => new(
        records.FirstOrDefault(record => IsCurrent(record, reference, settings)),
        records
            .Where(record => record.Status is DeloadStatus.Accepted or DeloadStatus.Ended)
            .Max(record => record.StartsAt),
        records
            .Where(record => record.Status is DeloadStatus.Declined or DeloadStatus.Cancelled)
            .Max(record => record.ResolvedAt),
        records
            .Where(record => record.Status is DeloadStatus.Declined or DeloadStatus.Cancelled && record.Trigger == DeloadTrigger.JointAche)
            .Max(record => record.ResolvedAt));

    public static bool IsCurrent(DeloadRecord record, DateTimeOffset reference, DeloadSettings settings) =>
        record.Status == DeloadStatus.Accepted
        && (record.StartsAt is null ? record.AvailableFrom > reference - settings.PendingLifetime : reference < record.EndsAt);
}
