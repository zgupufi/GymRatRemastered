namespace GymRatService.Service.Progression;

public sealed record JointAcheSettings
{
    public static JointAcheSettings Default { get; } = new();

    public int RecentSessions { get; init; } = 3;

    public int FlaggedSessions { get; init; } = 2;

    public TimeSpan Lifetime { get; init; } = TimeSpan.FromDays(28);
}
