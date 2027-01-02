namespace GymRatService.API.Health;

public static class SchemaVersion
{
    public const string NewestChangeset = "032-4-merge-pushdowns";

    public static readonly string[] RequiredChangesets =
    [
        "027-1-unique-sets-and-positions",
        "027-2-value-checks",
        "027-4-catalogue-exercise-delete-refused",
        "027-5-foreign-key-indexes",
        "028-password-reset-tokens",
        "028-refresh-token-successors",
        "031-1-coach-app-usage",
        "031-2-coach-step-precision",
        NewestChangeset,
    ];
}
