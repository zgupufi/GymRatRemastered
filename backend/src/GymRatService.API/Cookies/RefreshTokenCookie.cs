using GymRatService.API.Extensions;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.Settings;
using Microsoft.Extensions.Options;

namespace GymRatService.API.Cookies;

public sealed class RefreshTokenCookie(IOptions<RefreshTokenSettings> options, IHostEnvironment environment)
{
    public const string SessionCookieName = "gymrat_session";

    private const string CookiePath = "/api/auth";

    private const string SessionCookiePath = "/";

    public string? Read(HttpRequest request)
    {
        return request.Cookies.TryGetValue(options.Value.CookieName, out var value) ? value : null;
    }

    public void Write(HttpResponse response, AuthSession session)
    {
        var cookieOptions = CreateOptions();
        cookieOptions.Expires = session.RefreshTokenExpiresAt;

        response.Cookies.Append(options.Value.CookieName, session.RefreshToken, cookieOptions);

        var sessionOptions = CreateOptions(SessionCookiePath, httpOnly: false);
        sessionOptions.Expires = session.RefreshTokenExpiresAt;

        response.Cookies.Append(SessionCookieName, "1", sessionOptions);
    }

    public void Delete(HttpResponse response)
    {
        response.Cookies.Delete(options.Value.CookieName, CreateOptions());
        response.Cookies.Delete(SessionCookieName, CreateOptions(SessionCookiePath, httpOnly: false));
    }

    private CookieOptions CreateOptions(string path = CookiePath, bool httpOnly = true)
    {
        return new CookieOptions
        {
            HttpOnly = httpOnly,
            Secure = !environment.AllowsDevelopmentSettings(),
            SameSite = options.Value.SameSite switch
            {
                RefreshCookieSameSite.Lax => SameSiteMode.Lax,
                RefreshCookieSameSite.None => SameSiteMode.None,
                _ => SameSiteMode.Strict,
            },
            Path = path,
            IsEssential = true,
        };
    }
}
