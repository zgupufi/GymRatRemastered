namespace GymRatService.Common.Settings;

public sealed class AuthRateLimitSettings
{
    public const string SectionName = "AuthRateLimit";

    public int LoginPermitLimit { get; set; } = 10;

    public int LoginWindowSeconds { get; set; } = 60;

    public int RegisterPermitLimit { get; set; } = 5;

    public int RegisterWindowSeconds { get; set; } = 60;

    public int RefreshPermitLimit { get; set; } = 30;

    public int RefreshWindowSeconds { get; set; } = 60;

    public int FailedLoginLimit { get; set; } = 5;

    public int FailedLoginWindowSeconds { get; set; } = 900;

    public int UserRequestLimit { get; set; } = 120;

    public int UserRequestWindowSeconds { get; set; } = 60;

    public int ExportPermitLimit { get; set; } = 5;

    public int ExportWindowSeconds { get; set; } = 3600;

    public int AccountChangePermitLimit { get; set; } = 5;

    public int AccountChangeWindowSeconds { get; set; } = 900;
}
