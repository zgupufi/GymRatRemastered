using System.Net;
using System.Net.Http.Json;
using System.Text;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;

namespace GymRatService.IntegrationTests.Sessions;

public sealed class InputLimitsTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData("/api/exercises")]
    [InlineData("/api/workouts")]
    [InlineData("/api/deloads")]
    [InlineData("/api/sessions")]
    public async Task List_ReturnsBadRequest_WhenThePageIsHuge(string path)
    {
        var client = await CreateClientAsync();

        var response = await client.GetAsync($"{path}?pagination.page=2147483647&pagination.pageSize=100");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SaveSets_ReturnsBadRequest_WhenAnItemIsNull()
    {
        var (client, sessionId, exerciseId) = await StartAsync();

        var response = await client.PutAsync(
            $"/api/sessions/{sessionId}/exercises/{exerciseId}/sets",
            new StringContent("""{"sets":[null]}""", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ReplaceExercises_ReturnsBadRequest_WhenAnItemIsNull()
    {
        var client = await CreateClientAsync();
        var created = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var id = (await created.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;

        var response = await client.PutAsync(
            $"/api/workouts/{id}/exercises",
            new StringContent("""{"exercises":[null,null]}""", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SaveSets_AcceptsAnArchivedExercise_WhenTheSessionAlreadyHasSetsForItOrTheListIsEmpty()
    {
        var client = await CreateClientAsync();
        var created = await client.PostAsJsonAsync("/api/exercises", new { name = "Old curl", mainMuscle = "Biceps", equipment = "Dumbbells" });
        var custom = (await created.Content.ReadFromJsonAsync<ExerciseDto>())!;
        var workout = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Arms"));
        var workoutId = (await workout.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        (await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(custom.Id, 3)]))).EnsureSuccessStatusCode();
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{custom.Id}/sets", new SaveExerciseSetsRequest([new(8, 20)]))).EnsureSuccessStatusCode();
        (await client.DeleteAsync($"/api/workouts/{workoutId}")).EnsureSuccessStatusCode();
        (await client.DeleteAsync($"/api/exercises/{custom.Id}")).EnsureSuccessStatusCode();

        var changed = await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{custom.Id}/sets", new SaveExerciseSetsRequest([new(9, 20)]));
        var emptied = await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{custom.Id}/sets", new SaveExerciseSetsRequest([]));

        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, emptied.StatusCode);
    }

    private async Task<(HttpClient Client, Guid SessionId, Guid ExerciseId)> StartAsync()
    {
        var client = await CreateClientAsync();
        var page = await client.GetFromJsonAsync<GymRatService.Common.Filtering.PagedResult<ExerciseDto>>("/api/exercises?pagination.pageSize=1");
        var exerciseId = page!.Items[0].Id;
        var workout = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var workoutId = (await workout.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        (await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(exerciseId, 3)]))).EnsureSuccessStatusCode();
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));

        return (client, (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id, exerciseId);
    }

    private async Task<HttpClient> CreateClientAsync()
    {
        await _factory.SeedAsync(context => context.Exercises.Add(new GymRatService.Repository.Entities.ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Equipment = Equipment.Barbell }));
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest("ana@example.com", "password123", "Ana", null, WeightUnit.Kilograms));

        return _factory.CreateBearerClient(accessToken);
    }
}
