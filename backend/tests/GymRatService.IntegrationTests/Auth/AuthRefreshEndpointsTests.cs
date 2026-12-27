using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Common.DTOs.Users;
using Microsoft.AspNetCore.Mvc.Testing;
using GymRatService.Repository;
using GymRatService.Service.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GymRatService.IntegrationTests.Auth;

public sealed class AuthRefreshEndpointsTests : IDisposable
{
    private const string CookieName = RefreshSessionHelpers.RefreshCookieName;

    private const string Email = "ana@example.com";

    private const string Password = "password123";

    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Login_SetsAnHttpOnlyRefreshCookieScopedToTheAuthRoutes_AndKeepsTheTokenOutOfTheBody()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);

        // Act
        var response = await LoginAsync(client);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = ReadCookie(response);
        Assert.NotEmpty(cookie.Value);
        Assert.Contains("httponly", cookie.Attributes, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie.Attributes, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", cookie.Attributes, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secure", cookie.Attributes.Replace("samesite", string.Empty), StringComparison.OrdinalIgnoreCase);
        Assert.InRange(ReadExpiry(cookie), DateTimeOffset.UtcNow.AddDays(29), DateTimeOffset.UtcNow.AddDays(31));
        Assert.DoesNotContain(cookie.Value, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_IssuesAShortLivedAccessToken()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);

        // Act
        var response = await LoginAsync(client);

        // Assert
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        Assert.InRange(login.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(14), DateTimeOffset.UtcNow.AddMinutes(16));
    }

    [Fact]
    public async Task Refresh_ReturnsAWorkingAccessTokenAndRotatesTheCookie_WhenTheCookieIsValid()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);
        var loginCookie = ReadCookie(await LoginAsync(client));

        // Act
        var response = await RefreshAsync(client, loginCookie.Value);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var refreshed = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(refreshed);
        var profile = await _factory.CreateBearerClient(refreshed.AccessToken).GetFromJsonAsync<UserProfileDto>("/api/users/me");
        Assert.NotNull(profile);
        Assert.Equal(new UserProfileDto(profile.Id, "Ana", null, Email, WeightUnit.Kilograms, 90, null), profile);
        var rotated = ReadCookie(response);
        Assert.NotEqual(loginCookie.Value, rotated.Value);
        Assert.Contains("httponly", rotated.Attributes, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Refresh_KeepsTheSessionAliveForThirtyDaysOfInactivityAtATime()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);
        var cookie = ReadCookie(await LoginAsync(client));

        // Act
        _factory.Time.Advance(TimeSpan.FromDays(20));
        var first = await RefreshAsync(client, cookie.Value);
        var firstCookie = ReadCookie(first);
        _factory.Time.Advance(TimeSpan.FromDays(20));
        var second = await RefreshAsync(client, firstCookie.Value);

        // Assert
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.InRange(ReadExpiry(ReadCookie(second)), DateTimeOffset.UtcNow.AddDays(69), DateTimeOffset.UtcNow.AddDays(71));
    }

    [Fact]
    public async Task Refresh_ReturnsInvalidRefreshToken_WhenThe30DayLifeEndedWithoutUse()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);
        var cookie = ReadCookie(await LoginAsync(client));
        _factory.Time.Advance(TimeSpan.FromDays(31));

        // Act
        var response = await RefreshAsync(client, cookie.Value);

        // Assert
        await AssertInvalidRefreshTokenAsync(response);
    }

    [Theory]
    [InlineData("en", "The session has expired. Please log in again.")]
    [InlineData("ro", "Sesiunea a expirat. Te rugăm să te autentifici din nou.")]
    public async Task Refresh_ReturnsInvalidRefreshTokenInTheRequestedLanguage_WhenThereIsNoCookie(string language, string expectedMessage)
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = CreateClient(_factory);
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);

        // Act
        var response = await client.PostAsync("/api/auth/refresh", null);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(new ErrorResponse(ErrorCodes.InvalidRefreshToken, expectedMessage), error);
    }

    [Fact]
    public async Task Refresh_ReturnsInvalidRefreshToken_WhenTheCookieIsNotAKnownToken()
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = CreateClient(_factory);

        // Act
        var response = await RefreshAsync(client, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));

        // Assert
        await AssertInvalidRefreshTokenAsync(response);
    }

    [Theory]
    [InlineData(180)]
    [InlineData(3 * 24 * 3600)]
    public async Task Refresh_AcceptsALateOriginalToken_WhenItsSuccessorWasNeverUsed(int lateSeconds)
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);
        var original = ReadCookie(await LoginAsync(client));
        var lost = ReadCookie(await RefreshAsync(client, original.Value));
        _factory.Time.Advance(TimeSpan.FromSeconds(lateSeconds));

        // Act
        var late = await RefreshAsync(client, original.Value);

        // Assert
        Assert.Equal(HttpStatusCode.OK, late.StatusCode);
        var replacement = ReadCookie(late);
        Assert.NotEqual(lost.Value, replacement.Value);
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(client, replacement.Value)).StatusCode);
    }

    [Fact]
    public async Task Refresh_EndsTheSessionForBoth_WhenTheSupersededSuccessorIsPresentedAfterALateOriginal()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);
        var original = ReadCookie(await LoginAsync(client));
        var superseded = ReadCookie(await RefreshAsync(client, original.Value));
        _factory.Time.Advance(TimeSpan.FromSeconds(180));
        var replacement = ReadCookie(await RefreshAsync(client, original.Value));

        // Act
        var presentedSuperseded = await RefreshAsync(client, superseded.Value);
        var presentedReplacement = await RefreshAsync(client, replacement.Value);

        // Assert
        await AssertInvalidRefreshTokenAsync(presentedSuperseded);
        await AssertInvalidRefreshTokenAsync(presentedReplacement);
    }

    [Fact]
    public async Task Refresh_RevokesTheWholeFamily_WhenALateOriginalIsPresentedAfterItsSuccessorWasUsed()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);
        var original = ReadCookie(await LoginAsync(client));
        var successor = ReadCookie(await RefreshAsync(client, original.Value));
        var next = ReadCookie(await RefreshAsync(client, successor.Value));
        _factory.Time.Advance(TimeSpan.FromSeconds(180));

        // Act
        var late = await RefreshAsync(client, original.Value);
        var afterLate = await RefreshAsync(client, next.Value);

        // Assert
        await AssertInvalidRefreshTokenAsync(late);
        await AssertInvalidRefreshTokenAsync(afterLate);
    }

    [Fact]
    public async Task Refresh_KeepsBothNewCookiesUsable_WhenTwoLateRequestsWithTheSameTokenArriveAtOnce()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);
        var original = ReadCookie(await LoginAsync(client));
        await RefreshAsync(client, original.Value);
        _factory.Time.Advance(TimeSpan.FromSeconds(180));

        // Act
        var responses = await Task.WhenAll(RefreshAsync(client, original.Value), RefreshAsync(client, original.Value));

        // Assert
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        foreach (var response in responses)
        {
            var next = await RefreshAsync(client, ReadCookie(response).Value);
            Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        }
    }

    [Fact]
    public async Task Refresh_KeepsAtMostFiveLiveSiblings_WhenTheSameLateTokenIsPresentedManyTimes()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);
        var original = ReadCookie(await LoginAsync(client));
        await RefreshAsync(client, original.Value);
        _factory.Time.Advance(TimeSpan.FromSeconds(180));

        // Act
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var response = await RefreshAsync(client, original.Value);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // Assert
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<GymRatDbContext>();
        var parent = await context.RefreshTokens.SingleAsync(token => token.TokenHash == new RefreshTokenGenerator().Hash(original.Value));
        var live = await context.RefreshTokens.CountAsync(token => token.ParentId == parent.Id && token.SupersededAt == null && token.RevokedAt == null);
        Assert.Equal(5, live);
    }

    [Fact]
    public async Task Refresh_AcceptsARotatedTokenAgain_WhenTwoRequestsRaceWithinTheGracePeriod()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);
        var original = ReadCookie(await LoginAsync(client));
        var first = await RefreshAsync(client, original.Value);

        // Act
        var second = await RefreshAsync(client, original.Value);

        // Assert
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var third = await RefreshAsync(client, ReadCookie(second).Value);
        Assert.Equal(HttpStatusCode.OK, third.StatusCode);
    }

    [Fact]
    public async Task Refresh_SupersedesTheUnusedSuccessors_WhenTheSameTokenIsPresentedForTheThirdTimeWithinTheGracePeriod()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);
        var original = ReadCookie(await LoginAsync(client));

        // Act
        var first = await RefreshAsync(client, original.Value);
        var second = await RefreshAsync(client, original.Value);
        var third = await RefreshAsync(client, original.Value);

        // Assert
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.NotEqual(ReadCookie(first).Value, ReadCookie(second).Value);
        Assert.Equal(HttpStatusCode.OK, third.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(client, ReadCookie(third).Value)).StatusCode);
    }

    [Fact]
    public async Task Refresh_EndsTheSessionAtTheAbsoluteLifetime_EvenWhenItIsUsedRegularly()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);
        var cookie = ReadCookie(await LoginAsync(client));
        HttpResponseMessage response = new();

        // Act
        for (var visit = 0; visit < 3; visit++)
        {
            _factory.Time.Advance(TimeSpan.FromDays(29));
            response = await RefreshAsync(client, cookie.Value);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            cookie = ReadCookie(response);
        }

        // Assert
        Assert.InRange(ReadExpiry(cookie), DateTimeOffset.UtcNow.AddDays(89), DateTimeOffset.UtcNow.AddDays(91));
        _factory.Time.Advance(TimeSpan.FromDays(4));
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(client, cookie.Value));
    }

    [Fact]
    public async Task Login_StillWorks_WhenTheUserHasExpiredAndRevokedSessionsToCleanUp()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);
        var expired = ReadCookie(await LoginAsync(client));
        var revoked = ReadCookie(await LoginAsync(client));
        await SendWithCookieAsync(client, "/api/auth/logout", revoked.Value);
        _factory.Time.Advance(TimeSpan.FromDays(31));

        // Act
        var response = await LoginAsync(client);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(client, expired.Value));
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(client, revoked.Value));
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(client, ReadCookie(response).Value)).StatusCode);
    }

    [Theory]
    [InlineData("/api/auth/refresh")]
    [InlineData("/api/auth/logout")]
    public async Task Refresh_AndLogout_RefuseARequestFromAnOriginThatIsNotAllowed(string path)
    {
        // Arrange
        _factory.Settings["Cors:AllowedOrigins:0"] = "https://app.example.com";
        await _factory.SeedAsync(_ => { });
        var client = CreateClient(_factory);
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("Origin", "https://evil.example.com");

        // Act
        var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(new ErrorResponse(ErrorCodes.OriginNotAllowed, "This request did not come from an allowed origin."), error);
    }

    [Fact]
    public async Task Logout_AcceptsTheAllowedOrigin_IgnoringCaseAndATrailingSlash()
    {
        // Arrange
        _factory.Settings["Cors:AllowedOrigins:0"] = "https://App.Example.com/";
        await _factory.SeedAsync(_ => { });
        var client = CreateClient(_factory);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        request.Headers.Add("Origin", "https://app.example.com");

        // Act
        var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Logout_AcceptsAnyOrigin_WhenTheWebAppIsServedFromTheSameOrigin()
    {
        // Arrange
        _factory.Settings["Cors:SameOrigin"] = "true";
        await _factory.SeedAsync(_ => { });
        var client = CreateClient(_factory);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        request.Headers.Add("Origin", "http://localhost:3000");

        // Act
        var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesTheRefreshTokenAndItsRotations_AndClearsTheCookie()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);
        var original = ReadCookie(await LoginAsync(client));
        var rotated = ReadCookie(await RefreshAsync(client, original.Value));

        // Act
        var logout = await SendWithCookieAsync(client, "/api/auth/logout", rotated.Value);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        var cleared = ReadCookie(logout);
        Assert.Empty(cleared.Value);
        Assert.Contains("path=/api/auth", cleared.Attributes, StringComparison.OrdinalIgnoreCase);
        Assert.InRange(ReadExpiry(cleared), DateTimeOffset.MinValue, DateTimeOffset.UtcNow);
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(client, rotated.Value));
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(client, original.Value));
    }

    [Fact]
    public async Task LoginAndRefresh_SetAScriptReadableSessionMarkerNextToTheRefreshCookie_AndLogoutDeletesIt()
    {
        // Arrange
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);

        // Act
        var login = await LoginAsync(client);
        var token = ReadCookie(login).Value;
        var refresh = await RefreshAsync(client, token);
        var logout = await SendWithCookieAsync(client, "/api/auth/logout", ReadCookie(refresh).Value);

        // Assert
        foreach (var response in new[] { login, refresh })
        {
            var marker = ReadMarker(response);
            Assert.StartsWith("gymrat_session=1", marker, StringComparison.Ordinal);
            Assert.Contains("path=/", marker, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("path=/api", marker, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("httponly", marker, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("samesite=strict", marker, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("expires=", marker, StringComparison.OrdinalIgnoreCase);
        }

        var deleted = ReadMarker(logout);
        Assert.StartsWith("gymrat_session=;", deleted, StringComparison.Ordinal);
        Assert.Contains("path=/", deleted, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Logout_LeavesTheOtherDevicesSessionUsable()
    {
        // Arrange
        await RegisterAsync(_factory);
        var phone = CreateClient(_factory);
        var laptop = CreateClient(_factory);
        var phoneCookie = ReadCookie(await LoginAsync(phone));
        var laptopCookie = ReadCookie(await LoginAsync(laptop));

        // Act
        await SendWithCookieAsync(phone, "/api/auth/logout", phoneCookie.Value);

        // Assert
        await AssertInvalidRefreshTokenAsync(await RefreshAsync(phone, phoneCookie.Value));
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(laptop, laptopCookie.Value)).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Logout_ReturnsNoContent_WhenTheCookieIsMissingOrUnknown(bool withUnknownToken)
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = CreateClient(_factory);
        var token = withUnknownToken ? Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) : null;

        // Act
        var response = token is null
            ? await client.PostAsync("/api/auth/logout", null)
            : await SendWithCookieAsync(client, "/api/auth/logout", token);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_RefusesRequestsOverTheLimitOfOneSessionCookie()
    {
        // Arrange
        _factory.Settings["AuthRateLimit:RefreshPermitLimit"] = "2";
        await _factory.SeedAsync(_ => { });
        var client = CreateClient(_factory);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await RefreshAsync(client, token);
        await RefreshAsync(client, token);

        // Act
        var response = await RefreshAsync(client, token);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ErrorCodes.TooManyAttempts, error?.Code);
    }

    [Fact]
    public async Task Refresh_DoesNotCountCookiesThatCouldNeverHaveBeenIssued()
    {
        // Arrange
        _factory.Settings["AuthRateLimit:RefreshPermitLimit"] = "1";
        await _factory.SeedAsync(_ => { });
        var client = CreateClient(_factory);

        // Act
        await RefreshAsync(client, "not-a-real-token");
        var response = await RefreshAsync(client, "not-a-real-token");

        // Assert
        await AssertInvalidRefreshTokenAsync(response);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("100.64.0.0/10")]
    public async Task Refresh_StillWorksForAUser_WhenAnotherVisitorSentManyRequestsThroughTheSameProxies(string? trustedNetwork)
    {
        // Arrange
        if (trustedNetwork is not null)
        {
            _factory.Settings["ForwardedHeaders:TrustedNetworks:0"] = trustedNetwork;
        }

        await RegisterAsync(_factory);
        var visitor = CreateProxiedClient();
        var user = CreateProxiedClient();
        var session = await user.LoginWithRefreshAsync(Email, Password);

        for (var attempt = 0; attempt < 30; attempt++)
        {
            await visitor.PostAsync("/api/auth/refresh", null);
            await RefreshAsync(visitor, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        }

        // Act
        var response = await user.SendRefreshAsync(session.RefreshToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Logout_StillWorks_WhenTheRefreshLimitOfTheSessionIsUsedUp()
    {
        // Arrange
        _factory.Settings["AuthRateLimit:RefreshPermitLimit"] = "1";
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);
        var session = await client.LoginWithRefreshAsync(Email, Password);
        await RefreshAsync(client, session.RefreshToken);
        var blocked = await RefreshAsync(client, session.RefreshToken);

        // Act
        var response = await SendWithCookieAsync(client, "/api/auth/logout", session.RefreshToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var afterLogout = await client.SendRefreshAsync(session.RefreshToken);
        Assert.Equal(HttpStatusCode.BadRequest, afterLogout.StatusCode);
    }

    [Fact]
    public async Task Cookie_IsSecureAndFollowsTheConfiguredSameSite_OutsideDevelopment()
    {
        // Arrange
        using var factory = new GymRatApiFactory(environment: "Production");
        factory.Settings["JwtSettings:Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        factory.Settings["PasswordSettings:Pepper"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        factory.Settings["ConnectionStrings:DefaultConnection"] = "Host=database;Database=gymrat";
        factory.Settings["Cors:AllowedOrigins:0"] = "https://app.example.com";
        factory.Settings["RefreshToken:SameSite"] = "None";
        await RegisterAsync(factory);
        var client = CreateClient(factory);

        // Act
        var response = await LoginAsync(client);

        // Assert
        var cookie = ReadCookie(response);
        Assert.Contains("secure", cookie.Attributes, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=none", cookie.Attributes, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie.Attributes, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Lax", "samesite=lax")]
    [InlineData("Strict", "samesite=strict")]
    public async Task Cookie_UsesTheConfiguredSameSiteMode(string setting, string expected)
    {
        // Arrange
        _factory.Settings["RefreshToken:SameSite"] = setting;
        await RegisterAsync(_factory);
        var client = CreateClient(_factory);

        // Act
        var response = await LoginAsync(client);

        // Assert
        Assert.Contains(expected, ReadCookie(response).Attributes, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Cors_AllowsCredentialsForAnAllowedOrigin()
    {
        // Arrange
        _factory.Settings["Cors:AllowedOrigins:0"] = "https://app.example.com";
        await _factory.SeedAsync(_ => { });
        var client = CreateClient(_factory);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Origin", "https://app.example.com");

        // Act
        var response = await client.SendAsync(request);

        // Assert
        Assert.Equal("https://app.example.com", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Equal("true", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Credentials")));
    }

    [Theory]
    [InlineData("RefreshToken:CookieName", " ", "CookieName")]
    [InlineData("RefreshToken:LifetimeDays", "0", "LifetimeDays")]
    [InlineData("RefreshToken:ReuseGraceSeconds", "-1", "ReuseGraceSeconds")]
    [InlineData("RefreshToken:AbsoluteLifetimeDays", "29", "AbsoluteLifetimeDays")]
    public void Start_Fails_WhenARefreshTokenSettingIsInvalid(string setting, string value, string expectedName)
    {
        // Arrange
        _factory.Settings[setting] = value;

        // Act
        var exception = Assert.Throws<OptionsValidationException>(() => _factory.CreateClient());

        // Assert
        var failure = Assert.Single(exception.Failures);
        Assert.Contains(expectedName, failure);
    }

    private HttpClient CreateProxiedClient()
    {
        var client = _factory.CreateCookielessClient();
        client.DefaultRequestHeaders.Add(ClientIpStartupFilter.HeaderName, "100.64.0.2");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.50");

        return client;
    }

    private static HttpClient CreateClient(GymRatApiFactory factory)
    {
        return factory.CreateCookielessClient();
    }

    private static async Task RegisterAsync(GymRatApiFactory factory)
    {
        await factory.SeedAsync(_ => { });

        var response = await CreateClient(factory).PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(Email, Password, "Ana", null, WeightUnit.Kilograms));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client)
    {
        return client.PostAsJsonAsync("/api/auth/login", new LoginRequest(Email, Password));
    }

    private static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string token)
    {
        return client.SendRefreshAsync(token);
    }

    private static async Task<HttpResponseMessage> SendWithCookieAsync(HttpClient client, string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("Cookie", $"{CookieName}={token}");

        return await client.SendAsync(request);
    }

    private static async Task AssertInvalidRefreshTokenAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ErrorCodes.InvalidRefreshToken, error?.Code);
    }

    private static string ReadMarker(HttpResponseMessage response)
    {
        return Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith("gymrat_session=", StringComparison.Ordinal));
    }

    private static (string Value, string Attributes) ReadCookie(HttpResponseMessage response)
    {
        var header = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith($"{CookieName}=", StringComparison.Ordinal));
        var separator = header.IndexOf(';', StringComparison.Ordinal);
        var pair = separator < 0 ? header : header[..separator];
        var attributes = separator < 0 ? string.Empty : header[separator..];

        return (pair[(CookieName.Length + 1)..], attributes);
    }

    private static DateTimeOffset ReadExpiry((string Value, string Attributes) cookie)
    {
        var attribute = cookie.Attributes
            .Split(';', StringSplitOptions.TrimEntries)
            .Single(part => part.StartsWith("expires=", StringComparison.OrdinalIgnoreCase));

        return DateTimeOffset.Parse(attribute["expires=".Length..], System.Globalization.CultureInfo.InvariantCulture);
    }
}
