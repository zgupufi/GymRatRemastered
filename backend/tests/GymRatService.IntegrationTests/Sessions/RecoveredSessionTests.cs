using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;

namespace GymRatService.IntegrationTests.Sessions;

public sealed class RecoveredSessionTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Recover_CreatesAFinishedSessionUnderThePhonesId_WithItsSets()
    {
        var (client, bench, workoutId) = await ArrangeAsync("ana@example.com");
        var id = Guid.NewGuid();
        var startedAt = _factory.Time.GetUtcNow().AddHours(-14);

        var response = await RecoverAsync(client, id, workoutId, startedAt, bench.Id, [new(8, 60, 2), new(7, 60, 1)]);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var detail = await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{id}");
        Assert.Equal("Push", detail!.WorkoutName);
        Assert.Equal(2, Assert.Single(detail.Exercises).Sets.Count);
        Assert.Equal(id, Assert.Single((await client.GetFromJsonAsync<SessionHistoryDto>("/api/sessions"))!.Items).Id);
    }

    [Fact]
    public async Task Recover_StoresNoLength_BecauseTheTimeOfTheSetsIsUnknown()
    {
        var (client, bench, workoutId) = await ArrangeAsync("ana@example.com");
        var id = Guid.NewGuid();

        var response = await RecoverAsync(client, id, workoutId, _factory.Time.GetUtcNow().AddMinutes(-50), bench.Id, [new(8, 60, 2)]);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var detail = await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{id}");
        Assert.Null(detail!.DurationSeconds);
        Assert.Null((await client.GetFromJsonAsync<PendingRatingDto>("/api/sessions/pending-rating"))?.SessionId);
    }

    [Fact]
    public async Task Recover_AcceptsAnExerciseThatWasArchivedMeanwhile()
    {
        var (client, _, workoutId) = await ArrangeAsync("ana@example.com");
        var created = await client.PostAsJsonAsync("/api/exercises", new { name = "Old curl", mainMuscle = "Biceps", equipment = "Dumbbells" });
        var custom = (await created.Content.ReadFromJsonAsync<GymRatService.Common.DTOs.Exercises.ExerciseDto>())!;
        (await client.DeleteAsync($"/api/exercises/{custom.Id}")).EnsureSuccessStatusCode();

        var response = await RecoverAsync(client, Guid.NewGuid(), workoutId, _factory.Time.GetUtcNow().AddHours(-2), custom.Id, [new(8, 60, 2)]);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Recover_ChangesNothing_WhenTheSameRequestIsRepeated()
    {
        var (client, bench, workoutId) = await ArrangeAsync("ana@example.com");
        var id = Guid.NewGuid();
        var startedAt = _factory.Time.GetUtcNow().AddHours(-14);
        await RecoverAsync(client, id, workoutId, startedAt, bench.Id, [new(8, 60, 2)]);

        var response = await RecoverAsync(client, id, workoutId, startedAt, bench.Id, [new(8, 60, 2)]);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Single(Assert.Single((await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{id}"))!.Exercises).Sets);
    }

    [Fact]
    public async Task Recover_AnswersSetsChanged_WhenTheSessionExistsWithOtherSets()
    {
        var (client, bench, workoutId) = await ArrangeAsync("ana@example.com");
        var id = Guid.NewGuid();
        var startedAt = _factory.Time.GetUtcNow().AddHours(-14);
        await RecoverAsync(client, id, workoutId, startedAt, bench.Id, [new(8, 60, 2)]);

        var response = await RecoverAsync(client, id, workoutId, startedAt, bench.Id, [new(9, 60, 2)]);

        await AssertBadRequestAsync(response, ErrorCodes.SetsChanged);
    }

    [Fact]
    public async Task Recover_AnswersNotFound_WhenTheIdBelongsToAnotherUser()
    {
        var (ana, bench, workoutId) = await ArrangeAsync("ana@example.com");
        var id = Guid.NewGuid();
        var startedAt = _factory.Time.GetUtcNow().AddHours(-14);
        await RecoverAsync(ana, id, workoutId, startedAt, bench.Id, [new(8, 60, 2)]);
        var bob = _factory.CreateBearerClient(await _factory.RegisterAndLoginAsync(new RegisterRequest("bob@example.com", "password123", "Bob", null, WeightUnit.Kilograms)));

        var response = await RecoverAsync(bob, id, null, startedAt, bench.Id, [new(8, 60, 2)]);

        await AssertBadRequestAsync(response, ErrorCodes.SessionNotFound);
    }

    [Fact]
    public async Task Recover_UsesTheGivenName_WhenTheWorkoutIsGoneOrNotTheUsers()
    {
        var (ana, bench, workoutId) = await ArrangeAsync("ana@example.com");
        var bob = _factory.CreateBearerClient(await _factory.RegisterAndLoginAsync(new RegisterRequest("bob@example.com", "password123", "Bob", null, WeightUnit.Kilograms)));
        var id = Guid.NewGuid();

        var response = await bob.PostAsJsonAsync("/api/sessions/recovered", new RecoveredSessionRequest(
            id, workoutId, "Pull day", _factory.Time.GetUtcNow().AddHours(-2), [new(bench.Id, [new(8, 60, 2)])]));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var detail = await bob.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{id}");
        Assert.Equal("Pull day", detail!.WorkoutName);
    }

    [Fact]
    public async Task Recover_Refuses_AnEmptyListAStartInTheFutureOrOlderThanThirtyDays()
    {
        var (client, bench, workoutId) = await ArrangeAsync("ana@example.com");
        var now = _factory.Time.GetUtcNow();

        var empty = await client.PostAsJsonAsync("/api/sessions/recovered", new RecoveredSessionRequest(Guid.NewGuid(), workoutId, null, now.AddHours(-2), []));
        var noSets = await client.PostAsJsonAsync("/api/sessions/recovered", new RecoveredSessionRequest(Guid.NewGuid(), workoutId, null, now.AddHours(-2), [new(bench.Id, [])]));
        var future = await RecoverAsync(client, Guid.NewGuid(), workoutId, now.AddHours(2), bench.Id, [new(8, 60, 2)]);
        var old = await RecoverAsync(client, Guid.NewGuid(), workoutId, now.AddDays(-31), bench.Id, [new(8, 60, 2)]);

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noSets.StatusCode);
        await AssertBadRequestAsync(future, ErrorCodes.RecoveredSessionOutOfRange);
        await AssertBadRequestAsync(old, ErrorCodes.RecoveredSessionOutOfRange);
        Assert.Empty((await client.GetFromJsonAsync<SessionHistoryDto>("/api/sessions"))!.Items);
    }

    [Fact]
    public async Task Recover_Refuses_AnExerciseOfAnotherUsersCatalogue()
    {
        var (client, _, workoutId) = await ArrangeAsync("ana@example.com");

        var response = await RecoverAsync(client, Guid.NewGuid(), workoutId, _factory.Time.GetUtcNow().AddHours(-2), Guid.NewGuid(), [new(8, 60, 2)]);

        await AssertBadRequestAsync(response, ErrorCodes.ExerciseNotFound);
    }

    private static Task<HttpResponseMessage> RecoverAsync(
        HttpClient client, Guid id, Guid? workoutId, DateTimeOffset startedAt, Guid exerciseId, SessionSetRequest[] sets) =>
        client.PostAsJsonAsync("/api/sessions/recovered", new RecoveredSessionRequest(id, workoutId, null, startedAt, [new(exerciseId, sets)]));

    private static async Task AssertBadRequestAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(code, error?.Code);
    }

    private async Task<(HttpClient Client, ExerciseCard Bench, Guid WorkoutId)> ArrangeAsync(string email)
    {
        var bench = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Equipment = Equipment.Barbell };
        await _factory.SeedAsync(context => context.Exercises.Add(bench));
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", null, WeightUnit.Kilograms));
        var client = _factory.CreateBearerClient(accessToken);
        var workout = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var workoutId = (await workout.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        (await client.PutAsJsonAsync(
            $"/api/workouts/{workoutId}/exercises",
            new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(bench.Id, 3)]))).EnsureSuccessStatusCode();

        return (client, bench, workoutId);
    }
}
