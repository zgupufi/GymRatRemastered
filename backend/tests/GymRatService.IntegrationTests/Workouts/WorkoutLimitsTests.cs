using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;

namespace GymRatService.IntegrationTests.Workouts;

public sealed class WorkoutLimitsTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task ReplaceExercises_AnswersWorkoutChanged_WhenThePreviousListDiffers()
    {
        var (client, workoutId, bench, squat) = await ArrangeAsync();

        var response = await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new(squat.Id, 3)], [squat.Id]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ErrorCodes.WorkoutChanged, (await response.Content.ReadFromJsonAsync<ErrorResponse>())!.Code);
        Assert.Equal([bench.Id], await StoredIdsAsync(client, workoutId));
    }

    [Fact]
    public async Task ReplaceExercises_Succeeds_WhenThePreviousListMatchesIsMissingOrTheStoredListIsAlreadyTheNewOne()
    {
        var (client, workoutId, bench, squat) = await ArrangeAsync();

        var matching = await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new(bench.Id, 3), new(squat.Id, 3)], [bench.Id]));
        var repeated = await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new(bench.Id, 4), new(squat.Id, 3)], [bench.Id]));
        var missing = await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new(squat.Id, 3)]));

        Assert.Equal(HttpStatusCode.NoContent, matching.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, repeated.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, missing.StatusCode);
        Assert.Equal([squat.Id], await StoredIdsAsync(client, workoutId));
    }

    [Fact]
    public async Task CreateWorkout_RefusesTheHundredAndFirstWorkout()
    {
        var (client, _, _, _) = await ArrangeAsync();
        await _factory.SeedAsync(context =>
        {
            var userId = context.Workouts.Select(workout => workout.UserId).First();
            context.Workouts.AddRange(Enumerable.Range(0, 98).Select(index => new Workout { UserId = userId, Name = $"W{index}", CreatedAt = DateTimeOffset.UtcNow }));
        });

        var hundredth = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Last"));
        var over = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("One too many"));

        Assert.Equal(HttpStatusCode.Created, hundredth.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, over.StatusCode);
        Assert.Equal(ErrorCodes.TooManyWorkouts, (await over.Content.ReadFromJsonAsync<ErrorResponse>())!.Code);
    }

    [Fact]
    public async Task History_ShowsTheCurrentWorkoutName_AndTheStoredCopyOnceTheWorkoutIsDeleted()
    {
        var (client, workoutId, bench, _) = await ArrangeAsync();
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{bench.Id}/sets", new SaveExerciseSetsRequest([new(8, 60)]))).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();

        (await client.PatchAsJsonAsync($"/api/workouts/{workoutId}", new RenameWorkoutRequest("Pull"))).EnsureSuccessStatusCode();
        var renamedList = await client.GetFromJsonAsync<SessionHistoryDto>("/api/sessions");
        var renamedDetail = await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{sessionId}");
        (await client.DeleteAsync($"/api/workouts/{workoutId}")).EnsureSuccessStatusCode();
        var deletedList = await client.GetFromJsonAsync<SessionHistoryDto>("/api/sessions");
        var deletedDetail = await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{sessionId}");

        Assert.Equal("Pull", Assert.Single(renamedList!.Items).WorkoutName);
        Assert.Equal("Pull", renamedDetail!.WorkoutName);
        Assert.Equal("Push", Assert.Single(deletedList!.Items).WorkoutName);
        Assert.Equal("Push", deletedDetail!.WorkoutName);
    }

    [Fact]
    public async Task SaveSets_RunsTheSameNumberOfQueries_WhateverTheNumberOfExercisesInTheWorkout()
    {
        var (client, workoutId, bench, _) = await ArrangeAsync();
        var many = new List<ExerciseCard>();
        for (var index = 0; index < 9; index++)
        {
            many.Add(new ExerciseCard { Name = $"Extra {index}", MainMuscle = MuscleGroup.Back });
        }

        await _factory.SeedAsync(context => context.Exercises.AddRange(many));
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        var target = new ServedTargetRequest(60, 8, ProgressionReason.AddRep);
        (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{bench.Id}/sets", new SaveExerciseSetsRequest([new(8, 60)], target))).EnsureSuccessStatusCode();
        var beforeSingle = _factory.Queries.Count;
        (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{bench.Id}/sets", new SaveExerciseSetsRequest([new(8, 60), new(7, 60)], target))).EnsureSuccessStatusCode();
        var singleQueries = _factory.Queries.Count - beforeSingle;

        var entries = new List<WorkoutExerciseRequest> { new(bench.Id, 3) };
        entries.AddRange(many.Select(card => new WorkoutExerciseRequest(card.Id, 3)));
        (await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest(entries))).EnsureSuccessStatusCode();
        var beforeMany = _factory.Queries.Count;
        (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{bench.Id}/sets", new SaveExerciseSetsRequest([new(8, 60), new(7, 60), new(6, 60)], target))).EnsureSuccessStatusCode();
        var manyQueries = _factory.Queries.Count - beforeMany;

        Assert.Equal(singleQueries, manyQueries);
    }

    private static async Task<List<Guid>> StoredIdsAsync(HttpClient client, Guid workoutId)
    {
        var workout = await client.GetFromJsonAsync<WorkoutDto>($"/api/workouts/{workoutId}");

        return [.. workout!.Exercises.Select(exercise => exercise.Exercise.Id)];
    }

    private async Task<(HttpClient Client, Guid WorkoutId, ExerciseCard Bench, ExerciseCard Squat)> ArrangeAsync()
    {
        var bench = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Equipment = Equipment.Barbell };
        var squat = new ExerciseCard { Name = "Back Squat", MainMuscle = MuscleGroup.Legs, Equipment = Equipment.Barbell };
        await _factory.SeedAsync(context => context.Exercises.AddRange(bench, squat));
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest("ana@example.com", "password123", "Ana", null, WeightUnit.Kilograms));
        var client = _factory.CreateBearerClient(accessToken);
        var workout = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var workoutId = (await workout.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        (await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(bench.Id, 3)]))).EnsureSuccessStatusCode();

        return (client, workoutId, bench, squat);
    }
}
