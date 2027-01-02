namespace GymRatService.Service.Progression;

public sealed record CoachProposalSettings
{
    public static CoachProposalSettings Default { get; } = new();

    public int MinimumFailureSets { get; init; } = 3;

    public decimal MinimumFailureShare { get; init; } = 0.25m;

    public int MaximumRepShift { get; init; } = 4;

    public int MaximumEffortRaise { get; init; } = 1;

    public int SetReduction { get; init; } = 1;

    public int MinimumSessionsAfterChange { get; init; } = 3;

    public int MinimumRequestQuoteLength { get; init; } = 8;

    public TimeSpan RecentCardAge { get; init; } = TimeSpan.FromDays(14);

    public int RecentCardCount { get; init; } = 3;

    public int VariantCount { get; init; } = 3;

    public int UserMessageMaximumLength { get; init; } = 300;
}
