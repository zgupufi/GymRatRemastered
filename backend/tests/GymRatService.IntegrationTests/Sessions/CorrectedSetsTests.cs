using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Deloads;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;

namespace GymRatService.IntegrationTests.Sessions;

public sealed class CorrectedSetsTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task CorrectedSets_AddsASet_WithoutChangingTheEndOrTheLength()
    {
        var (client, sessionId, bench, _) = await FinishedAsync([new(8, 60, 2)]);
        var before = await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{sessionId}");

        var response = await CorrectAsync(client, sessionId, bench.Id, [new(8, 60, 2), new(7, 60, 1)], [new(8, 60, 2)]);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var after = await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{sessionId}");
        Assert.Equal(2, Assert.Single(after!.Exercises).Sets.Count);
        Assert.Equal(before!.DurationSeconds, after.DurationSeconds);
        var finishedAt = DateTimeOffset.MinValue;
        await _factory.SeedAsync(context => finishedAt = context.WorkoutSessions.Single(session => session.Id == sessionId).FinishedAt!.Value);
        Assert.Equal(before.StartedAt.AddSeconds(before.DurationSeconds!.Value), finishedAt, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task CorrectedSets_RemovesASetFromTheMiddle_AndTheNumbersCloseUp()
    {
        var (client, sessionId, bench, _) = await FinishedAsync([new(8, 60, 2), new(7, 60, 1), new(6, 60, 0)]);

        var response = await CorrectAsync(client, sessionId, bench.Id, [new(8, 60, 2), new(6, 60, 0)], [new(8, 60, 2), new(7, 60, 1), new(6, 60, 0)]);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var detail = await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{sessionId}");
        var sets = Assert.Single(detail!.Exercises).Sets;
        Assert.Equal([(1, 8), (2, 6)], sets.Select(set => (set.SetNumber, set.Reps)));
    }

    [Fact]
    public async Task CorrectedSets_AddsANewExercise_ToAFinishedSession()
    {
        var (client, sessionId, bench, squat) = await FinishedAsync([new(8, 60, 2)]);

        var response = await CorrectAsync(client, sessionId, squat.Id, [new(5, 100, 2)], []);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var detail = await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{sessionId}");
        Assert.Equal([bench.Id, squat.Id], detail!.Exercises.Select(exercise => exercise.ExerciseId));
    }

    [Fact]
    public async Task CorrectedSets_RefusesToRemoveTheLastSetOfTheSession()
    {
        var (client, sessionId, bench, _) = await FinishedAsync([new(8, 60, 2)]);

        var response = await CorrectAsync(client, sessionId, bench.Id, [], [new(8, 60, 2)]);

        await AssertBadRequestAsync(response, ErrorCodes.LastSetOfSession);
        Assert.Single(Assert.Single((await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{sessionId}"))!.Exercises).Sets);
    }

    [Fact]
    public async Task CorrectedSets_EmptiesAnExercise_WhenTheSessionKeepsAnother()
    {
        var (client, sessionId, bench, squat) = await FinishedAsync([new(8, 60, 2)]);
        (await CorrectAsync(client, sessionId, squat.Id, [new(5, 100, 2)], [])).EnsureSuccessStatusCode();

        var response = await CorrectAsync(client, sessionId, bench.Id, [], [new(8, 60, 2)]);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var detail = await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{sessionId}");
        Assert.Equal(squat.Id, Assert.Single(detail!.Exercises).ExerciseId);
    }

    [Fact]
    public async Task CorrectedSets_ReturnsSessionNotFound_ForAnotherUsersSession()
    {
        var (_, sessionId, bench, _) = await FinishedAsync([new(8, 60, 2)]);
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest("other@example.com", "password123", "Bo", null, WeightUnit.Kilograms));
        var other = _factory.CreateBearerClient(accessToken);

        var response = await CorrectAsync(other, sessionId, bench.Id, [new(8, 60, 2), new(7, 60, 1)], [new(8, 60, 2)]);

        await AssertBadRequestAsync(response, ErrorCodes.SessionNotFound);
    }

    [Fact]
    public async Task CorrectedSets_ReturnsSessionNotFinished_ForAnOpenSession()
    {
        var (client, bench, workoutId) = await ArrangeAsync();
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;

        var response = await CorrectAsync(client, sessionId, bench.Id, [new(8, 60, 2)], []);

        await AssertBadRequestAsync(response, ErrorCodes.SessionNotFinished);
    }

    [Fact]
    public async Task CorrectedSets_ReturnsSetsChanged_WhenPreviousSetsAreOutdated()
    {
        var (client, sessionId, bench, _) = await FinishedAsync([new(8, 60, 2), new(7, 60, 1)]);

        var response = await CorrectAsync(client, sessionId, bench.Id, [new(8, 60, 2), new(5, 60, 0)], [new(8, 60, 2)]);

        await AssertBadRequestAsync(response, ErrorCodes.SetsChanged);
        Assert.Equal(2, Assert.Single((await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{sessionId}"))!.Exercises).Sets.Count);
    }

    [Fact]
    public async Task CorrectedSets_RequiresPreviousSets()
    {
        var (client, sessionId, bench, _) = await FinishedAsync([new(8, 60, 2)]);

        var response = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/corrected-sets", new { sets = new[] { new { reps = 8, weightKg = 60 } } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CorrectedSets_CopiesTheTargetAndPlanOfTheFirstSet_ToAnAddedSet()
    {
        var (client, sessionId, bench, _) = await FinishedAsync([new(8, 60, 2)]);
        var target = new ServedTargetRequest(60, 8, ProgressionReason.AddRep);
        (await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/corrected-sets",
            new CorrectedSetsRequest([new(8, 60, 2), new(7, 60, 1)], [new(8, 60, 2)], target))).EnsureSuccessStatusCode();

        var rows = new List<SessionSet>();
        await _factory.SeedAsync(context => rows = [.. context.SessionSets.Where(set => set.SessionId == sessionId).OrderBy(set => set.SetNumber)]);

        Assert.Equal(2, rows.Count);
        Assert.Equal((rows[0].TargetWeightKg, rows[0].TargetReps, rows[0].TargetReason, rows[0].PlannedSets), (rows[1].TargetWeightKg, rows[1].TargetReps, rows[1].TargetReason, rows[1].PlannedSets));
    }

    private static Task<HttpResponseMessage> CorrectAsync(
        HttpClient client, Guid sessionId, Guid exerciseId, SessionSetRequest[] sets, SessionSetRequest[] previousSets) =>
        client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{exerciseId}/corrected-sets", new CorrectedSetsRequest(sets, previousSets));

    private static async Task AssertBadRequestAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(code, error?.Code);
    }

    private async Task<(HttpClient Client, Guid SessionId, ExerciseCard Bench, ExerciseCard Squat)> FinishedAsync(SessionSetRequest[] sets)
    {
        var (client, bench, workoutId) = await ArrangeAsync();
        var squat = new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs };
        await _factory.SeedAsync(context => context.Exercises.Add(squat));
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{bench.Id}/sets", new SaveExerciseSetsRequest(sets))).EnsureSuccessStatusCode();
        _factory.Time.Advance(TimeSpan.FromMinutes(45));
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();

        return (client, sessionId, bench, squat);
    }

    private async Task<(HttpClient Client, ExerciseCard Bench, Guid WorkoutId)> ArrangeAsync()
    {
        var bench = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Equipment = Equipment.Barbell };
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
