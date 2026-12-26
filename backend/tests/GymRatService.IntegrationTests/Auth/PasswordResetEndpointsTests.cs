using System.Net;
using System.Net.Http.Json;
using GymRatService.API.Commands;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Service.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace GymRatService.IntegrationTests.Auth;

public sealed class PasswordResetEndpointsTests : IDisposable
{
    private const string Email = "ana@example.com";

    private const string Password = "password123";

    private const string NewPassword = "brand-new-password";

    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task ResetPassword_ReplacesThePasswordAndEndsEverySession_WhenTheLinkIsValid()
    {
        // Arrange
        var client = await RegisterAsync();
        var session = await client.LoginWithRefreshAsync(Email, Password);
        var token = await CreateTokenAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, NewPassword));

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var oldLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(Email, Password));
        Assert.Equal(HttpStatusCode.BadRequest, oldLogin.StatusCode);
        var newLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(Email, NewPassword));
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
        var refreshed = await client.SendRefreshAsync(session.RefreshToken);
        Assert.Equal(HttpStatusCode.BadRequest, refreshed.StatusCode);
    }

    [Fact]
    public async Task ResetPassword_RefusesASecondUseOfTheSameLink()
    {
        // Arrange
        var client = await RegisterAsync();
        var token = await CreateTokenAsync();
        await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, NewPassword));

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, "another-password"));

        // Assert
        await AssertInvalidResetTokenAsync(response);
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(Email, NewPassword));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task ResetPassword_RefusesAnExpiredLink()
    {
        // Arrange
        var client = await RegisterAsync();
        var token = await CreateTokenAsync();
        _factory.Time.Advance(TimeSpan.FromHours(25));

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, NewPassword));

        // Assert
        await AssertInvalidResetTokenAsync(response);
    }

    [Fact]
    public async Task ResetPassword_RefusesAnUnknownLink()
    {
        // Arrange
        var client = await RegisterAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest("0000", NewPassword));

        // Assert
        await AssertInvalidResetTokenAsync(response);
    }

    [Fact]
    public async Task ResetPassword_RefusesATooShortPassword_AndKeepsTheLinkUsable()
    {
        // Arrange
        var client = await RegisterAsync();
        var token = await CreateTokenAsync();

        // Act
        var tooShort = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, "short"));
        var valid = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, NewPassword));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode);
    }

    [Fact]
    public async Task ResetPassword_LetsOnlyOneOfTwoRequestsWithTheSameLinkWin()
    {
        // Arrange
        var client = await RegisterAsync();
        var token = await CreateTokenAsync();

        // Act
        var responses = await Task.WhenAll(
            client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, "first-new-password")),
            client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, "second-new-password")));

        // Assert
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreatingANewLink_EndsTheOlderOpenLinksOfTheUser()
    {
        // Arrange
        var client = await RegisterAsync();
        var first = await CreateTokenAsync();
        var second = await CreateTokenAsync();
        
        // Act
        var older = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(first, NewPassword));
        var newer = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(second, "another-password"));

        // Assert
        await AssertInvalidResetTokenAsync(older);
        Assert.Equal(HttpStatusCode.NoContent, newer.StatusCode);
    }

    [Fact]
    public async Task ResetPassword_ClearsTheLoginLockoutOfTheAccount()
    {
        // Arrange
        var client = await RegisterAsync();
        var token = await CreateTokenAsync();
        ErrorResponse? lockedOut = null;

        for (var attempt = 0; attempt < 20 && lockedOut?.Code != ErrorCodes.TooManyAttempts; attempt++)
        {
            var failed = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(Email, "wrong-password"));
            lockedOut = await failed.Content.ReadFromJsonAsync<ErrorResponse>();
        }

        // Act
        var reset = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, NewPassword));
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(Email, NewPassword));

        // Assert
        Assert.Equal(ErrorCodes.TooManyAttempts, lockedOut?.Code);
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task CreateResetLinkCommand_PrintsALinkWithTheTokenAfterTheHash_AndFailsForAnUnknownEmail()
    {
        // Arrange
        _factory.Settings["Cors:AllowedOrigins:0"] = "https://app.example.com/";
        var client = await RegisterAsync();
        var output = new StringWriter();
        var error = new StringWriter();

        // Act
        var found = await CreateResetLinkCommand.RunAsync(_factory.Services, "Ana@Example.com", output, error);
        var missing = await CreateResetLinkCommand.RunAsync(_factory.Services, "nobody@example.com", new StringWriter(), error);

        // Assert
        Assert.Equal(0, found);
        var link = output.ToString().Split(Environment.NewLine)[0];
        Assert.StartsWith("https://app.example.com/reset-password#token=", link, StringComparison.Ordinal);
        var token = link[(link.IndexOf('=', StringComparison.Ordinal) + 1)..];
        var response = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(token, NewPassword));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(1, missing);
        Assert.Contains("No account", error.ToString(), StringComparison.Ordinal);
    }

    private async Task<HttpClient> RegisterAsync()
    {
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateCookielessClient();
        await client.RegisterAsync(Email, Password);

        return client;
    }

    private async Task<string> CreateTokenAsync()
    {
        using var scope = _factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IPasswordResetService>().CreateTokenAsync(Email, CancellationToken.None);
    }

    private static async Task AssertInvalidResetTokenAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ErrorCodes.InvalidResetToken, error?.Code);
    }
}
