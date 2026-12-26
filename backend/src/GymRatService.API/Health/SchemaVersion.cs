namespace GymRatService.API.Health;

public static class SchemaVersion
{
    public const string NewestChangeset = "032-1-catalogue-descriptions";

    public static readonly string[] RequiredChangesets =
    [
        "028-password-reset-tokens",
        NewestChangeset,
    ];
}
