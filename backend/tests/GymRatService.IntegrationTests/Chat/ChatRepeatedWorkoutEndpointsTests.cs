using System.Net.Http.Json;
using System.Text.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Chat;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;

namespace GymRatService.IntegrationTests.Chat;

public sealed class ChatRepeatedWorkoutEndpointsTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();
    private readonly ScriptedChatClient _chat = new();
    private readonly ExerciseCard _bench = new() { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Difficulty = Difficulty.Intermediate };
    private readonly ExerciseCard _row = new() { Name = "Row", MainMuscle = MuscleGroup.Back, Difficulty = Difficulty.Intermediate };

    public ChatRepeatedWorkoutEndpointsTests()
    {
        _factory.ChatClient = _chat;
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task CreateWorkoutTool_SavesOnce_WhenTheSameWorkoutIsAskedForAgain()
    {
        // Arrange
        var client = await ArrangeAsync();
        await CreateThroughCoachAsync(client, "Upper", _bench, _row);

        // Act
        await CreateThroughCoachAsync(client, " upper ", _bench, _row);

        // Assert
        Assert.Equal(1, await CountWorkoutsAsync(client));
        var result = ScriptedChatClient.LastToolElement(_chat.Calls[^1]);
        Assert.Equal(ErrorCodes.CoachWorkoutAlreadySaved, result.GetProperty("error").GetString());
        var saved = await client.GetFromJsonAsync<JsonElement>("/api/workouts");
        Assert.Equal(saved.GetProperty("items")[0].GetProperty("id").GetGuid(), result.GetProperty("workoutId").GetGuid());
    }

    [Fact]
    public async Task CreateWorkoutTool_SavesAnEmptyWorkoutOnce_WhenItIsAskedForAgain()
    {
        // Arrange
        var client = await ArrangeAsync();
        await CreateThroughCoachAsync(client, "Upper");

        // Act
        await CreateThroughCoachAsync(client, "Upper");

        // Assert
        Assert.Equal(1, await CountWorkoutsAsync(client));
    }

    [Fact]
    public async Task CreateWorkoutTool_SavesASecondWorkout_UnderAnotherName()
    {
        // Arrange
        var client = await ArrangeAsync();
        await CreateThroughCoachAsync(client, "Upper", _bench);

        // Act
        await CreateThroughCoachAsync(client, "Upper 2", _bench);

        // Assert
        Assert.Equal(2, await CountWorkoutsAsync(client));
    }

    [Fact]
    public async Task CreateWorkoutTool_SavesASecondWorkout_WithOtherExercises()
    {
        // Arrange
        var client = await ArrangeAsync();
        await CreateThroughCoachAsync(client, "Upper", _bench, _row);

        // Act
        await CreateThroughCoachAsync(client, "Upper", _row, _bench);

        // Assert
        Assert.Equal(2, await CountWorkoutsAsync(client));
    }

    [Fact]
    public async Task CreateWorkoutTool_SavesASecondWorkout_AfterHalfAnHour()
    {
        // Arrange
        var client = await ArrangeAsync();
        await CreateThroughCoachAsync(client, "Upper", _bench);
        _factory.Time.Advance(TimeSpan.FromMinutes(31));

        // Act
        await CreateThroughCoachAsync(client, "Upper", _bench);

        // Assert
        Assert.Equal(2, await CountWorkoutsAsync(client));
    }

    private async Task CreateThroughCoachAsync(HttpClient client, string name, params ExerciseCard[] exercises)
    {
        var entries = exercises.Select(exercise => new { exerciseId = exercise.Id, targetSets = 3 }).ToArray();
        var before = _chat.Calls.Count;
        _chat.Script = (_, _) => _chat.Calls.Count == before + 1
            ? ScriptedChatClient.CallTool("create_workout", new { name, exercises = entries })
            : ScriptedChatClient.Reply("ok");

        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Build it", null));
        response.EnsureSuccessStatusCode();
    }

    private static async Task<int> CountWorkoutsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/workouts")).GetProperty("items").GetArrayLength();

    private async Task<HttpClient> ArrangeAsync()
    {
        await _factory.SeedAsync(context => context.Exercises.AddRange(_bench, _row));
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest("ana@example.com", "password123", "Ana", null, WeightUnit.Kilograms));

        return _factory.CreateBearerClient(accessToken);
    }
}
