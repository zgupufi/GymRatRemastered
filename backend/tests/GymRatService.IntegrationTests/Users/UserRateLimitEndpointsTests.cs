using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Export;
using GymRatService.Common.DTOs.Users;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Service.Interfaces;

namespace GymRatService.IntegrationTests.Users;

public sealed class UserRateLimitEndpointsTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Requests_AreRefusedOverTheLimitOfOneUser_WhileAnotherUserIsServed()
    {
        // Arrange
        _factory.Settings["AuthRateLimit:UserRequestLimit"] = "3";
        var (ana, bogdan) = await RegisterTwoUsersAsync();
        for (var request = 0; request < 3; request++)
        {
            Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync("/api/users/me")).StatusCode);
        }

        // Act
        var refused = await ana.GetAsync("/api/users/me");
        var other = await bogdan.GetAsync("/api/users/me");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(ErrorCodes.TooManyAttempts, (await refused.Content.ReadFromJsonAsync<ErrorResponse>())?.Code);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Fact]
    public async Task Export_IsRefusedOverTheHourlyLimit_AcrossBothExportEndpoints()
    {
        // Arrange
        _factory.Settings["AuthRateLimit:ExportPermitLimit"] = "2";
        var (ana, bogdan) = await RegisterTwoUsersAsync();
        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync("/api/users/me/export")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync("/api/users/me/export/sets")).StatusCode);

        // Act
        var refused = await ana.GetAsync("/api/users/me/export");
        var other = await bogdan.GetAsync("/api/users/me/export");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(ErrorCodes.TooManyAttempts, (await refused.Content.ReadFromJsonAsync<ErrorResponse>())?.Code);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Fact]
    public async Task Export_RefusesASecondExportWhileOneIsRunning_WithoutUsingAnHourlyPermit()
    {
        // Arrange
        var blocking = new BlockingExportService();
        _factory.ExportService = blocking;
        _factory.Settings["AuthRateLimit:ExportPermitLimit"] = "2";
        var (ana, _) = await RegisterTwoUsersAsync();
        var first = ana.GetAsync("/api/users/me/export/sets", HttpCompletionOption.ResponseHeadersRead);
        await blocking.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Act
        var second = await ana.GetAsync("/api/users/me/export/sets");
        blocking.Release.SetResult();
        var firstResponse = await first;
        await firstResponse.Content.ReadAsStringAsync();
        var third = await ana.GetAsync("/api/users/me/export/sets");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        Assert.Equal(ErrorCodes.TooManyAttempts, (await second.Content.ReadFromJsonAsync<ErrorResponse>())?.Code);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, third.StatusCode);
    }

    private sealed class BlockingExportService : IExportService
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<UserExportDto> GetExportAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IAsyncEnumerable<string>> GetSetsCsvLinesAsync(Guid userId, string? timeZone, CancellationToken cancellationToken) => Task.FromResult(Lines());

        private async IAsyncEnumerable<string> Lines()
        {
            yield return "a";
            Started.TrySetResult();
            await Release.Task;
            yield return "b";
        }
    }

    [Fact]
    public async Task PasswordChanges_AreRefusedOverTheLimit_EvenWhenTheyWork()
    {
        // Arrange
        _factory.Settings["AuthRateLimit:AccountChangePermitLimit"] = "2";
        var (ana, _) = await RegisterTwoUsersAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await ana.PostAsJsonAsync("/api/users/me/password", new ChangePasswordRequest("password123", "password-456"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ana.PostAsJsonAsync("/api/users/me/password", new ChangePasswordRequest("wrong", "password-789"))).StatusCode);

        // Act
        var refused = await ana.PostAsJsonAsync("/api/users/me/password", new ChangePasswordRequest("password-456", "password-789"));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(ErrorCodes.TooManyAttempts, (await refused.Content.ReadFromJsonAsync<ErrorResponse>())?.Code);
    }

    private async Task<(HttpClient Ana, HttpClient Bogdan)> RegisterTwoUsersAsync()
    {
        await _factory.SeedAsync(_ => { });
        var ana = await _factory.RegisterAndLoginAsync(new RegisterRequest("ana@example.com", "password123", "Ana", null, WeightUnit.Kilograms));
        var bogdan = await _factory.RegisterAndLoginAsync(new RegisterRequest("bogdan@example.com", "password123", "Bogdan", null, WeightUnit.Kilograms));

        return (_factory.CreateBearerClient(ana), _factory.CreateBearerClient(bogdan));
    }
}
