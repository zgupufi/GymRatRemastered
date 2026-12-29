using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Repository.Entities;

namespace GymRatService.IntegrationTests.Sessions;

public sealed class AbandonedSessionsTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task ForgottenSession_AppearsInHistoryWithTheTimeOfItsLastSet()
    {
        var (client, bench, workoutId) = await ArrangeAsync();
        var sessionId = await ForgetAfterAsync(client, bench, workoutId, TimeSpan.FromMinutes(50));

        var history = await client.GetFromJsonAsync<SessionHistoryDto>("/api/sessions");
        var pending = await client.GetFromJsonAsync<PendingRatingDto>("/api/sessions/pending-rating");

        var item = Assert.Single(history!.Items);
        Assert.Equal(sessionId, item.Id);
        Assert.InRange(item.DurationSeconds!.Value, 2999, 3002);
        Assert.Equal(sessionId, pending!.SessionId);
    }

    [Fact]
    public async Task ForgottenSession_AppearsAsTheLastSession_WithoutAnyEarlierCall()
    {
        var (client, bench, workoutId) = await ArrangeAsync();
        var sessionId = await ForgetAfterAsync(client, bench, workoutId, TimeSpan.FromMinutes(50));

        var last = await client.GetFromJsonAsync<LastSessionDto>($"/api/workouts/{workoutId}/last-session");

        Assert.Equal(sessionId, last!.SessionId);
    }

    [Fact]
    public async Task ForgottenSession_FeedsTheTargets_WithoutAnyEarlierCall()
    {
        var (client, bench, workoutId) = await ArrangeAsync();
        await ForgetAfterAsync(client, bench, workoutId, TimeSpan.FromMinutes(50));

        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        Assert.Equal(60m, Assert.Single(targets!).LastWeightKg);
    }

    [Fact]
    public async Task ForgottenSession_IsClosedByARead_AndALaterSaveIsRefused()
    {
        var (client, bench, workoutId) = await ArrangeAsync();
        var sessionId = await ForgetAfterAsync(client, bench, workoutId, TimeSpan.FromMinutes(50));
        await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");

        var response = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(8, 60), new SessionSetRequest(8, 60)]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Single((await client.GetFromJsonAsync<SessionHistoryDto>("/api/sessions"))!.Items);
    }

    [Fact]
    public async Task ForgottenSessionWithoutSets_IsRemoved()
    {
        var (client, _, workoutId) = await ArrangeAsync();
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        _factory.Time.Advance(TimeSpan.FromHours(13));

        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");
        var history = await client.GetFromJsonAsync<SessionHistoryDto>("/api/sessions");

        Assert.Null(active!.SessionId);
        Assert.Empty(history!.Items);
        var remaining = 0;
        await _factory.SeedAsync(context => remaining = context.WorkoutSessions.Count(session => session.Id == sessionId));
        Assert.Equal(0, remaining);
    }

    [Fact]
    public async Task Finish_KeepsTheEndAtNow_WhenTheUserPressesEndWithinTwelveHours()
    {
        var (client, bench, workoutId) = await ArrangeAsync();
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{bench.Id}/sets", new SaveExerciseSetsRequest([new SessionSetRequest(8, 60)]));
        _factory.Time.Advance(TimeSpan.FromHours(2));

        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();

        var item = Assert.Single((await client.GetFromJsonAsync<SessionHistoryDto>("/api/sessions"))!.Items);
        Assert.InRange(item.DurationSeconds!.Value, 7200, 7202);
    }

    [Fact]
    public async Task StartingAnotherWorkout_EndsTheOpenSessionAtItsLastSet()
    {
        var (client, bench, workoutId) = await ArrangeAsync();
        var otherWorkout = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Pull"));
        var otherId = (await otherWorkout.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{bench.Id}/sets", new SaveExerciseSetsRequest([new SessionSetRequest(8, 60)]));
        _factory.Time.Advance(TimeSpan.FromHours(2));

        (await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(otherId))).EnsureSuccessStatusCode();

        var item = Assert.Single((await client.GetFromJsonAsync<SessionHistoryDto>("/api/sessions"))!.Items);
        Assert.Equal(sessionId, item.Id);
        Assert.InRange(item.DurationSeconds!.Value, 0, 2);
    }

    [Fact]
    public async Task SavingSets_StillWorksForASessionOlderThanTwelveHours_UntilSomethingElseClosesIt()
    {
        var (client, bench, workoutId) = await ArrangeAsync();
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        _factory.Time.Advance(TimeSpan.FromHours(13));

        var response = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/sets", new SaveExerciseSetsRequest([new SessionSetRequest(8, 60)]));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var history = await client.GetFromJsonAsync<SessionHistoryDto>("/api/sessions");
        Assert.Equal(sessionId, Assert.Single(history!.Items).Id);
    }

    [Fact]
    public async Task DeletingTheRunningWorkout_KeepsItsSetsInHistory()
    {
        var (client, bench, workoutId) = await ArrangeAsync();
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{bench.Id}/sets", new SaveExerciseSetsRequest([new SessionSetRequest(8, 60)]));
        (await client.DeleteAsync($"/api/workouts/{workoutId}")).EnsureSuccessStatusCode();

        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");
        var history = await client.GetFromJsonAsync<SessionHistoryDto>("/api/sessions");

        Assert.Null(active!.SessionId);
        Assert.Equal(sessionId, Assert.Single(history!.Items).Id);
        var detail = await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{sessionId}");
        Assert.Single(Assert.Single(detail!.Exercises).Sets);
    }

    [Fact]
    public async Task DeletingTheRunningWorkoutBeforeAnySet_LeavesNothing()
    {
        var (client, _, workoutId) = await ArrangeAsync();
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        (await client.DeleteAsync($"/api/workouts/{workoutId}")).EnsureSuccessStatusCode();

        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");
        var history = await client.GetFromJsonAsync<SessionHistoryDto>("/api/sessions");

        Assert.Null(active!.SessionId);
        Assert.Empty(history!.Items);
        var remaining = 0;
        await _factory.SeedAsync(context => remaining = context.WorkoutSessions.Count(session => session.Id == sessionId));
        Assert.Equal(0, remaining);
    }

    private async Task<Guid> ForgetAfterAsync(HttpClient client, ExerciseCard bench, Guid workoutId, TimeSpan lastSetAfter)
    {
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        _factory.Time.Advance(lastSetAfter);
        (await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(8, 60)]))).EnsureSuccessStatusCode();
        _factory.Time.Advance(TimeSpan.FromHours(13));

        return sessionId;
    }

    private async Task<(HttpClient Client, ExerciseCard Bench, Guid WorkoutId)> ArrangeAsync()
    {
        var bench = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest };
        await _factory.SeedAsync(context => context.Exercises.Add(bench));
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest("ana@example.com", "password123", "Ana", null, WeightUnit.Kilograms));
        var client = _factory.CreateBearerClient(accessToken);
        var workout = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var workoutId = (await workout.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        (await client.PutAsJsonAsync(
            $"/api/workouts/{workoutId}/exercises",
            new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(bench.Id, 3)]))).EnsureSuccessStatusCode();

        return (client, bench, workoutId);
    }
}
