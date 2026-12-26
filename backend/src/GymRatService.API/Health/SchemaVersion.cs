namespace GymRatService.API.Health;

public static class SchemaVersion
{
    public const string NewestChangeset = "032-2-exercise-search-muscles";

    public static readonly string[] RequiredChangesets =
    [
        "028-password-reset-tokens",
        "028-refresh-token-successors",
        NewestChangeset,
    ];
}
