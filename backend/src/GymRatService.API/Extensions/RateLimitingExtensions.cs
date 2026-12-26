using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using GymRatService.API.Cookies;
using GymRatService.Common.Errors;
using GymRatService.Common.Settings;
using GymRatService.Service.Exceptions;
using Microsoft.Extensions.Options;

namespace GymRatService.API.Extensions;

public static class RateLimitingExtensions
{
    public const string LoginPolicy = "AuthLogin";

    public const string RegisterPolicy = "AuthRegister";

    public const string RefreshPolicy = "AuthRefresh";

    public const string LogoutPolicy = "AuthLogout";

    private const string UnknownClient = "unknown";

    private const string InvalidSettingsMessage = "Every AuthRateLimit value must be greater than zero.";

    private const int Ipv6PrefixBytes = 8;

    private const int IssuedTokenLength = 64;

    public static IServiceCollection AddAuthRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddOptions<AuthRateLimitSettings>()
            .Bind(configuration.GetSection(AuthRateLimitSettings.SectionName))
            .Validate(HasOnlyPositiveValues, InvalidSettingsMessage)
            .ValidateOnStart();

        services.AddRateLimiter(options =>
        {
            options.OnRejected = (context, _) =>
            {
                context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter);

                throw new RateLimitedException(ErrorCodes.TooManyAttempts, retryAfter);
            };

            options.AddPolicy(LoginPolicy, context => CreateClientPartition(
                context,
                settings => settings.LoginPermitLimit,
                settings => settings.LoginWindowSeconds));

            options.AddPolicy(RegisterPolicy, context => CreateClientPartition(
                context,
                settings => settings.RegisterPermitLimit,
                settings => settings.RegisterWindowSeconds));

            options.AddPolicy(RefreshPolicy, context => CreateSessionPartition(context, "refresh"));

            options.AddPolicy(LogoutPolicy, context => CreateSessionPartition(context, "logout"));
        });

        return services;
    }

    private static RateLimitPartition<string> CreateClientPartition(
        HttpContext context,
        Func<AuthRateLimitSettings, int> permitLimit,
        Func<AuthRateLimitSettings, int> windowSeconds)
    {
        var settings = context.RequestServices.GetRequiredService<IOptions<AuthRateLimitSettings>>().Value;
        var client = GetClientKey(context.Connection.RemoteIpAddress);

        return RateLimitPartition.GetFixedWindowLimiter(client, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit(settings),
            Window = TimeSpan.FromSeconds(windowSeconds(settings)),
            QueueLimit = 0,
        });
    }

    private static RateLimitPartition<string> CreateSessionPartition(HttpContext context, string scope)
    {
        var token = context.RequestServices.GetRequiredService<RefreshTokenCookie>().Read(context.Request);

        if (!IsIssuedTokenFormat(token))
        {
            return RateLimitPartition.GetNoLimiter($"{scope}:none");
        }

        var settings = context.RequestServices.GetRequiredService<IOptions<AuthRateLimitSettings>>().Value;
        var key = $"{scope}:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)))}";

        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = settings.RefreshPermitLimit,
            Window = TimeSpan.FromSeconds(settings.RefreshWindowSeconds),
            QueueLimit = 0,
        });
    }

    private static bool IsIssuedTokenFormat(string? token)
    {
        return token is { Length: IssuedTokenLength } && token.All(char.IsAsciiHexDigit);
    }

    private static bool HasOnlyPositiveValues(AuthRateLimitSettings settings)
    {
        int[] values =
        [
            settings.LoginPermitLimit,
            settings.LoginWindowSeconds,
            settings.RegisterPermitLimit,
            settings.RegisterWindowSeconds,
            settings.RefreshPermitLimit,
            settings.RefreshWindowSeconds,
            settings.FailedLoginLimit,
            settings.FailedLoginWindowSeconds,
        ];

        return values.All(value => value > 0);
    }

    private static string GetClientKey(IPAddress? address)
    {
        if (address is null)
        {
            return UnknownClient;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            return address.MapToIPv4().ToString();
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, Ipv6PrefixBytes, bytes.Length - Ipv6PrefixBytes);

        return new IPAddress(bytes).ToString();
    }
}
