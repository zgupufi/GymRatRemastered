using GymRatService.Common.Constants;

namespace GymRatService.Service.Progression;

public sealed record DeloadSettings
{
    public static DeloadSettings Default { get; } = new();

    public TimeSpan Duration { get; init; } = TimeSpan.FromDays(6.5);

    public TimeSpan PendingLifetime { get; init; } = TimeSpan.FromDays(28);

    public TimeSpan OfferLifetime { get; init; } = TimeSpan.FromDays(28);

    public TimeSpan DeclineCooldown { get; init; } = TimeSpan.FromDays(21);

    public int SessionsAfterDecline { get; init; } = 3;

    public int SessionsAfterRefusedLighterWeek { get; init; } = 6;

    public decimal VolumeReductionFraction { get; init; } = 0.5m;

    public int RepReduction { get; init; } = 2;

    public decimal BodyweightRepFraction { get; init; } = 0.75m;

    public decimal LoadReductionFraction { get; init; } = 0.10m;

    public decimal MaximumLoadReductionFraction { get; init; } = 0.15m;

    public int MinimumRepsInReserve { get; init; } = 2;

    public int RepsInReserveRaise { get; init; } = 1;

    public int MaximumRepsInReserve { get; init; } = EffortZones.Maximum;
}
