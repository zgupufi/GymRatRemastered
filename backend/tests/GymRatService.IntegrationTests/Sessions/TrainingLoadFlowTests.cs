using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Repository.Entities;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Progression;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

namespace GymRatService.IntegrationTests.Sessions;

public sealed class TrainingLoadFlowTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task TrainingLoad_CoversTheUsersFinishedSessionsLoggedThroughTheApi()
    {
        // Arrange
        var bench = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest };
        await _factory.SeedAsync(context => context.Exercises.Add(bench));
        var ana = await CreateUserAsync("ana@example.com");
        var other = await CreateUserAsync("bob@example.com");

        await LogSessionAsync(ana, bench.Id, 9, new SessionSetRequest(8, 60m, 0));
        foreach (var _ in Enumerable.Range(0, 3))
        {
            _factory.Time.Advance(TimeSpan.FromDays(8));
            ana = await LoginAsync(ana);
            await LogSessionAsync(ana, bench.Id, 6, new SessionSetRequest(8, 60m, 0), new SessionSetRequest(8, 60m));
        }

        _factory.Time.Advance(TimeSpan.FromDays(5));
        ana = await LoginAsync(ana);
        other = await LoginAsync(other);
        await LogSessionAsync(ana, bench.Id, null, new SessionSetRequest(5, 70m, 2));
        await LogSessionAsync(other, bench.Id, 10, new SessionSetRequest(1, 100m, 0));
        await StartSessionAsync(ana);

        // Act
        using var scope = _factory.Services.CreateScope();
        var state = await scope.ServiceProvider.GetRequiredService<ITrainingLoadService>()
            .GetTrainingLoadAsync(ana.Id, CancellationToken.None);

        // Assert
        Assert.Equal(4, state.Baseline.SessionCount);
        Assert.Equal(1, state.Baseline.SessionsWithoutRpe);
        Assert.Equal(1080m, state.Baseline.KnownLoad);
        Assert.Equal(new FailureCount(7, 3, 3), state.Baseline.Failures);
        Assert.Equal(2, state.Recent.SessionCount);
        Assert.Equal(360m, state.Recent.KnownLoad);
        Assert.Equal([360m, 360m, 360m, null], state.SessionsOldestFirst.Select(session => session.Load));
        Assert.Equal(TrainingLoadComparisonStatus.LowRecentCoverage, state.Comparison.Status);
        var exercise = Assert.Single(state.ExerciseFailures);
        Assert.Equal(new ExerciseFailureCount(bench.Id, new FailureCount(3, 1, 1), new FailureCount(7, 3, 3)), exercise);
    }

    [Fact]
    public async Task TrainingLoad_CountsOnlyTheUsersOwnOldFinishedSessionsAsHistory()
    {
        // Arrange
        var bench = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest };
        await _factory.SeedAsync(context => context.Exercises.Add(bench));
        var withOldSession = await CreateUserAsync("ana@example.com");
        var withOldOpenSession = await CreateUserAsync("bob@example.com");
        var newcomer = await CreateUserAsync("cat@example.com");
        await LogSessionAsync(withOldSession, bench.Id, 5, new SessionSetRequest(8, 60m, 2));
        var openSessionId = await StartSessionAsync(withOldOpenSession);
        await SaveSetsAsync(withOldOpenSession, openSessionId, bench.Id, new SessionSetRequest(8, 60m, 2));
        _factory.Time.Advance(TimeSpan.FromDays(29));
        newcomer = await LoginAsync(newcomer);
        await LogSessionAsync(newcomer, bench.Id, 5, new SessionSetRequest(8, 60m, 2));

        // Act
        using var scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ITrainingLoadService>();
        var oldHistory = await service.GetTrainingLoadAsync(withOldSession.Id, CancellationToken.None);
        var openOnly = await service.GetTrainingLoadAsync(withOldOpenSession.Id, CancellationToken.None);
        var fresh = await service.GetTrainingLoadAsync(newcomer.Id, CancellationToken.None);

        // Assert
        Assert.Equal(TrainingLoadComparisonStatus.TooFewActiveWeeks, oldHistory.Comparison.Status);
        Assert.Equal(TrainingLoadComparisonStatus.ShortHistory, openOnly.Comparison.Status);
        Assert.Equal(TrainingLoadComparisonStatus.ShortHistory, fresh.Comparison.Status);
    }

    private async Task<TestUser> CreateUserAsync(string email)
    {
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", null, WeightUnit.Kilograms));
        var client = _factory.CreateBearerClient(accessToken);
        var response = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var workout = await response.Content.ReadFromJsonAsync<CreateWorkoutResponse>();

        return new TestUser(
            Guid.Parse(new JsonWebToken(accessToken).Subject),
            email,
            workout!.Id,
            client);
    }

    private async Task<TestUser> LoginAsync(TestUser user)
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(user.Email, "password123"));
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();

        return user with { Client = _factory.CreateBearerClient(login!.AccessToken) };
    }

    private static async Task<Guid> StartSessionAsync(TestUser user)
    {
        var response = await user.Client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(user.WorkoutId));
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
    }

    private static async Task SaveSetsAsync(TestUser user, Guid sessionId, Guid exerciseId, params SessionSetRequest[] sets)
    {
        var saved = await user.Client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{exerciseId}/sets", new SaveExerciseSetsRequest(sets));
        saved.EnsureSuccessStatusCode();
    }

    private async Task LogSessionAsync(TestUser user, Guid exerciseId, int? rpe, params SessionSetRequest[] sets)
    {
        var sessionId = await StartSessionAsync(user);
        await SaveSetsAsync(user, sessionId, exerciseId, sets);
        var finished = await user.Client.PostAsync($"/api/sessions/{sessionId}/finish", null);
        finished.EnsureSuccessStatusCode();

        if (rpe is not null)
        {
            var rated = await user.Client.PutAsJsonAsync(
                $"/api/sessions/{sessionId}/rating", new SaveSessionRatingRequest(rpe, 60));
            rated.EnsureSuccessStatusCode();
        }
    }

    private sealed record TestUser(Guid Id, string Email, Guid WorkoutId, HttpClient Client);
}
