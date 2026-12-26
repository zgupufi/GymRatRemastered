using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using GymRatService.API.Cookies;
using GymRatService.Common.Errors;
using GymRatService.Common.Settings;
using GymRatService.Service.Exceptions;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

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

        services
            .AddOptions<RateLimiterOptions>()
            .Configure<IOptions<AuthRateLimitSettings>>((options, settings) => options.GlobalLimiter = CreateUserLimiter(settings.Value));

        return services;
    }

    private static PartitionedRateLimiter<HttpContext> CreateUserLimiter(AuthRateLimitSettings settings)
    {
        return PartitionedRateLimiter.CreateChained(
            PartitionedRateLimiter.Create<HttpContext, string>(context => GetUserId(context) is { } userId
                ? RateLimitPartition.GetFixedWindowLimiter($"user:{userId}", _ => FixedWindow(settings.UserRequestLimit, settings.UserRequestWindowSeconds))
                : RateLimitPartition.GetNoLimiter("user:none")),
            PartitionedRateLimiter.Create<HttpContext, string>(context => IsExport(context.Request) && GetUserId(context) is { } userId
                ? RateLimitPartition.GetConcurrencyLimiter($"export-running:{userId}", _ => new ConcurrencyLimiterOptions { PermitLimit = 1, QueueLimit = 0 })
                : RateLimitPartition.GetNoLimiter("export-running:none")),
            PartitionedRateLimiter.Create<HttpContext, string>(context => IsExport(context.Request) && GetUserId(context) is { } userId
                ? RateLimitPartition.GetFixedWindowLimiter($"export:{userId}", _ => FixedWindow(settings.ExportPermitLimit, settings.ExportWindowSeconds))
                : RateLimitPartition.GetNoLimiter("export:none")),
            PartitionedRateLimiter.Create<HttpContext, string>(context => IsAccountChange(context.Request) && GetUserId(context) is { } userId
                ? RateLimitPartition.GetFixedWindowLimiter($"account:{userId}", _ => FixedWindow(settings.AccountChangePermitLimit, settings.AccountChangeWindowSeconds))
                : RateLimitPartition.GetNoLimiter("account:none")));
    }

    private static FixedWindowRateLimiterOptions FixedWindow(int permitLimit, int windowSeconds)
    {
        return new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromSeconds(windowSeconds),
            QueueLimit = 0,
        };
    }

    private static string? GetUserId(HttpContext context)
    {
        return context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
    }

    private static bool IsExport(HttpRequest request)
    {
        return HttpMethods.IsGet(request.Method)
            && (request.Path.Equals("/api/users/me/export", StringComparison.OrdinalIgnoreCase)
                || request.Path.Equals("/api/users/me/export/sets", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsAccountChange(HttpRequest request)
    {
        return (HttpMethods.IsPost(request.Method) && request.Path.Equals("/api/users/me/password", StringComparison.OrdinalIgnoreCase))
            || (HttpMethods.IsDelete(request.Method) && request.Path.Equals("/api/users/me", StringComparison.OrdinalIgnoreCase));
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
            settings.UserRequestLimit,
            settings.UserRequestWindowSeconds,
            settings.ExportPermitLimit,
            settings.ExportWindowSeconds,
            settings.AccountChangePermitLimit,
            settings.AccountChangeWindowSeconds,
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
