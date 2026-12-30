using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Chat;
using GymRatService.Common.Enums;
using GymRatService.Repository.Entities;
using Microsoft.Extensions.AI;

namespace GymRatService.IntegrationTests.Chat;

public sealed class ChatBuildWorkoutEndpointsTests : IDisposable
{
    private static readonly MuscleGroup[] UpperBody = [MuscleGroup.Chest, MuscleGroup.Back, MuscleGroup.Shoulders, MuscleGroup.Biceps, MuscleGroup.Triceps];

    private readonly GymRatApiFactory _factory = new();
    private readonly ScriptedChatClient _chat = new();
    private readonly ExerciseCard _bench = new() { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Difficulty = Difficulty.Intermediate };

    public ChatBuildWorkoutEndpointsTests()
    {
        _factory.ChatClient = _chat;
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task SendMessage_SavesTheWorkout_WhenTheCoachLooksUpOneMuscleGroupAtATime()
    {
        // Arrange
        var client = await ArrangeAsync();
        _chat.Script = (messages, options) =>
        {
            var done = ScriptedChatClient.ToolResults(messages).Count();

            if (options?.Tools is not { Count: > 0 } || done > UpperBody.Length)
            {
                return ScriptedChatClient.Reply("Done.");
            }

            return done < UpperBody.Length
                ? ScriptedChatClient.CallTool("search_exercises", new { muscles = new[] { UpperBody[done].ToString() } })
                : CreateUpper();
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Create me an upper workout", null));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<ChatMessageResponse>())!.WorkoutsChanged);
        var workouts = await client.GetFromJsonAsync<JsonElement>("/api/workouts");
        Assert.Equal(1, workouts.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task SendMessage_ReturnsEveryAskedMuscleGroup_FromOneSearch()
    {
        // Arrange
        var client = await ArrangeAsync();
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Any()
            ? ScriptedChatClient.Reply("ok")
            : ScriptedChatClient.CallTool("search_exercises", new { muscles = UpperBody.Select(muscle => muscle.ToString()) });

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("What can I train?", null));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = ScriptedChatClient.LastToolElement(_chat.Calls[^1]);
        var found = result.GetProperty("exercises").EnumerateArray().Select(entry => entry.GetProperty("mainMuscle").GetString()).ToList();
        Assert.Equal(UpperBody.Select(muscle => muscle.ToString()).Order(), found.Distinct().Order());
        Assert.All(found.GroupBy(muscle => muscle), group => Assert.Equal(6, group.Count()));
        Assert.Equal(UpperBody.Length * 8, result.GetProperty("total").GetInt32() - 1);
    }

    private ChatResponse CreateUpper() =>
        ScriptedChatClient.CallTool("create_workout", new { name = "Upper", exercises = new[] { new { exerciseId = _bench.Id, targetSets = 3 } } });

    private async Task<HttpClient> ArrangeAsync()
    {
        await _factory.SeedAsync(context =>
        {
            context.Exercises.Add(_bench);

            foreach (var muscle in UpperBody)
            {
                for (var number = 0; number < 8; number++)
                {
                    context.Exercises.Add(new ExerciseCard { Name = $"{muscle} {number}", MainMuscle = muscle, Difficulty = Difficulty.Intermediate });
                }
            }
        });
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest("ana@example.com", "password123", "Ana", null, WeightUnit.Kilograms));

        return _factory.CreateBearerClient(accessToken);
    }
}
