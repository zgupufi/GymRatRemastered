using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Repository.Entities;

namespace GymRatService.IntegrationTests.Sessions;

public sealed class SessionLengthAndRecentTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task History_ShowsTheCorrectedLength_InTheListAndTheDetail()
    {
        var (client, bench) = await ArrangeAsync("ana@example.com");
        var sessionId = await FinishAfterAsync(client, bench, TimeSpan.FromHours(5));

        (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/rating", new SaveSessionRatingRequest(7, 65))).EnsureSuccessStatusCode();

        Assert.Equal(3900, await ListedLengthAsync(client, sessionId));
        Assert.Equal(3900, (await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{sessionId}"))!.DurationSeconds);
    }

    [Fact]
    public async Task History_ShowsNoLength_WhenMoreThanFourHoursWereNeverCorrected()
    {
        var (client, bench) = await ArrangeAsync("ana@example.com");
        var sessionId = await FinishAfterAsync(client, bench, TimeSpan.FromHours(5));

        Assert.Null(await ListedLengthAsync(client, sessionId));
        Assert.Null((await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{sessionId}"))!.DurationSeconds);
    }

    [Fact]
    public async Task History_ShowsTheRecordedLength_WhenItIsUnderFourHours()
    {
        var (client, bench) = await ArrangeAsync("ana@example.com");
        var sessionId = await FinishAfterAsync(client, bench, TimeSpan.FromMinutes(50));

        Assert.InRange((await ListedLengthAsync(client, sessionId))!.Value, 3000, 3060);
    }

    [Fact]
    public async Task PendingRating_ReturnsARatedSessionAsRecent_UntilFortyEightHoursAfterTheFinish()
    {
        var (client, bench) = await ArrangeAsync("ana@example.com");
        var sessionId = await FinishAfterAsync(client, bench, TimeSpan.FromMinutes(40));
        (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/rating", new SaveSessionRatingRequest(6, 45))).EnsureSuccessStatusCode();

        var pending = await client.GetFromJsonAsync<PendingRatingDto>("/api/sessions/pending-rating");
        _factory.Time.Advance(TimeSpan.FromHours(48) + TimeSpan.FromMinutes(1));
        var later = await client.GetFromJsonAsync<PendingRatingDto>("/api/sessions/pending-rating");

        Assert.Null(pending!.SessionId);
        var recent = pending.Recent!;
        Assert.Equal((sessionId, 6, 45, "Push"), (recent.SessionId, recent.SessionRpe, recent.DurationMinutes, recent.WorkoutName));
        Assert.Equal(bench.Id, Assert.Single(recent.Exercises).ExerciseId);
        Assert.Null(later!.Recent);
    }

    [Fact]
    public async Task PendingRating_ReturnsASkippedSessionOnlyAsRecent()
    {
        var (client, bench) = await ArrangeAsync("ana@example.com");
        var sessionId = await FinishAfterAsync(client, bench, TimeSpan.FromMinutes(40));

        var pending = await client.GetFromJsonAsync<PendingRatingDto>($"/api/sessions/pending-rating?skippedSessionIds={sessionId}");

        Assert.Null(pending!.SessionId);
        Assert.Equal(sessionId, pending.Recent!.SessionId);
        Assert.Null(pending.Recent.SessionRpe);
    }

    [Fact]
    public async Task PendingRating_ReturnsTheSameSessionAsPendingAndRecent_WhenItIsNotRated()
    {
        var (client, bench) = await ArrangeAsync("ana@example.com");
        var sessionId = await FinishAfterAsync(client, bench, TimeSpan.FromMinutes(40));

        var pending = await client.GetFromJsonAsync<PendingRatingDto>("/api/sessions/pending-rating");

        Assert.Equal(sessionId, pending!.SessionId);
        Assert.Equal(sessionId, pending.Recent!.SessionId);
    }

    [Fact]
    public async Task PendingRating_NeverReturnsAnotherUsersSessionAsRecent()
    {
        var (owner, bench) = await ArrangeAsync("ana@example.com");
        await FinishAfterAsync(owner, bench, TimeSpan.FromMinutes(40));
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest("other@example.com", "password123", "Bo", null, WeightUnit.Kilograms));
        var other = _factory.CreateBearerClient(accessToken);

        var pending = await other.GetFromJsonAsync<PendingRatingDto>("/api/sessions/pending-rating");

        Assert.Null(pending!.Recent);
    }

    private static async Task<int?> ListedLengthAsync(HttpClient client, Guid sessionId)
    {
        var history = await client.GetFromJsonAsync<SessionHistoryDto>("/api/sessions");

        return history!.Items.Single(item => item.Id == sessionId).DurationSeconds;
    }

    private async Task<Guid> FinishAfterAsync(HttpClient client, ExerciseCard bench, TimeSpan length)
    {
        var workout = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var workoutId = (await workout.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        (await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(8, 60)]))).EnsureSuccessStatusCode();
        _factory.Time.Advance(length);
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();

        return sessionId;
    }

    private async Task<(HttpClient Client, ExerciseCard Bench)> ArrangeAsync(string email)
    {
        var bench = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest };
        await _factory.SeedAsync(context => context.Exercises.Add(bench));
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", null, WeightUnit.Kilograms));

        return (_factory.CreateBearerClient(accessToken), bench);
    }
}
