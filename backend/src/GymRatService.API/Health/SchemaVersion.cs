namespace GymRatService.API.Health;

public static class SchemaVersion
{
    public const string NewestChangeset = "032-4-merge-pushdowns";

    public static readonly string[] RequiredChangesets =
    [
        "028-password-reset-tokens",
        "028-refresh-token-successors",
        "031-1-coach-app-usage",
        "031-2-coach-step-precision",
        NewestChangeset,
    ];
}
