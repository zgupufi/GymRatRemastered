using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Chat;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;
using Microsoft.Extensions.AI;

namespace GymRatService.IntegrationTests.Chat;

public sealed class ChatLimitsEndpointsTests : IDisposable
{
    private static readonly ChatMessageRequest Message = new("Hi", null);

    private readonly GymRatApiFactory _factory = new();
    private readonly ScriptedChatClient _chat = new();

    public ChatLimitsEndpointsTests()
    {
        _factory.ChatClient = _chat;
        _factory.Settings["AiCoach:FallbackModel"] = "";
        _factory.Settings["AiCoach:MaximumToolIterations"] = "8";
        _chat.Script = (_, _) => ScriptedChatClient.Reply("ok");
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task SearchExercisesTool_ReturnsSmallRecords_WhenTheExercisesHaveLongTexts()
    {
        // Arrange
        await _factory.SeedAsync(context => context.Exercises.AddRange(Enumerable.Range(1, 20).Select(index => new ExerciseCard
        {
            Name = $"Exercise {index}",
            MainMuscle = MuscleGroup.Chest,
            Difficulty = Difficulty.Intermediate,
        })));
        var client = await CreateClientAsync("ana@example.com");
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Any()
            ? ScriptedChatClient.Reply("Done.")
            : ScriptedChatClient.CallTool("search_exercises", new { muscles = new[] { "Chest" } });

        // Act
        await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Chest?", null));

        // Assert
        var result = Assert.IsType<string>(ScriptedChatClient.ToolResults(_chat.Calls[^1]).Last());
        Assert.True(result.Length < 4000);
        Assert.DoesNotContain("\n", result);
        var first = ScriptedChatClient.LastToolElement(_chat.Calls[^1]).GetProperty("exercises")[0];
        Assert.Equal(["id", "name", "mainMuscle", "equipment", "movementPattern"], first.EnumerateObject().Select(property => property.Name));
    }

    [Fact]
    public async Task SendMessage_AnswersWithoutToolsOnceTheMessageHasUsedItsTokens()
    {
        // Arrange
        _factory.Settings["AiCoach:MaximumTokensPerMessage"] = "30000";
        _factory.Settings["AiCoach:DailyTokenBudget"] = "200000";
        _chat.Script = (_, options) => options?.Tools is { Count: > 0 }
            ? WithTokens(ScriptedChatClient.CallTool("list_workouts"), 20000)
            : ScriptedChatClient.Reply("Here is my answer.", totalTokens: 20000);
        var client = await CreateClientAsync("ana@example.com");

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Loop", null));

        // Assert
        Assert.Equal("Here is my answer.", (await response.Content.ReadFromJsonAsync<ChatMessageResponse>())?.Reply);
        Assert.Equal(3, _chat.Calls.Count);
        Assert.Null(_chat.Options[^1]?.Tools);
        Assert.NotEmpty(_chat.Options[0]!.Tools!);
    }

    [Fact]
    public async Task SendMessage_RefusesTheSecondUserWithoutACall_WhenTheAppLimitIsSpent()
    {
        // Arrange
        _factory.Settings["AiCoach:AppDailyCallLimit"] = "3";
        _factory.Settings["AiCoach:RateLimitRequests"] = "50";
        var ana = await CreateClientAsync("ana@example.com");
        var bob = await RegisterClientAsync("bob@example.com");
        for (var index = 0; index < 3; index++)
        {
            (await ana.PostAsJsonAsync("/api/chat/messages", Message)).EnsureSuccessStatusCode();
        }

        // Act
        var refused = await bob.PostAsJsonAsync("/api/chat/messages", Message);

        // Assert
        await AssertBadRequestAsync(refused, ErrorCodes.ChatAppLimitReached);
        Assert.Equal(3, _chat.Calls.Count);
    }

    [Fact]
    public async Task SendMessage_CountsTheAppLimitAgainOnTheNextUtcDay()
    {
        // Arrange
        _factory.Settings["AiCoach:AppDailyCallLimit"] = "1";
        _factory.Settings["AiCoach:RateLimitRequests"] = "50";
        var client = await CreateClientAsync("ana@example.com");
        await client.PostAsJsonAsync("/api/chat/messages", Message);
        var sameDay = await client.PostAsJsonAsync("/api/chat/messages", Message);
        _factory.Time.Advance(TimeSpan.FromDays(1));

        // Act
        var nextDay = await client.PostAsJsonAsync("/api/chat/messages", Message);

        // Assert
        await AssertBadRequestAsync(sameDay, ErrorCodes.ChatAppLimitReached);
        Assert.Equal(HttpStatusCode.OK, nextDay.StatusCode);
    }

    [Fact]
    public async Task SendMessage_AnswersBusyWithoutACall_WhenTheAppCallsPerMinuteAreSpent()
    {
        // Arrange
        _factory.Settings["AiCoach:AppCallsPerMinute"] = "1";
        _factory.Settings["AiCoach:RateLimitRequests"] = "50";
        var client = await CreateClientAsync("ana@example.com");
        await client.PostAsJsonAsync("/api/chat/messages", Message);

        // Act
        var second = await client.PostAsJsonAsync("/api/chat/messages", Message);
        _factory.Time.Advance(TimeSpan.FromMinutes(2));
        var third = await client.PostAsJsonAsync("/api/chat/messages", Message);

        // Assert
        await AssertBadRequestAsync(second, ErrorCodes.ChatProviderBusy);
        Assert.Equal(HttpStatusCode.OK, third.StatusCode);
        Assert.Equal(2, _chat.Calls.Count);
    }

    [Fact]
    public async Task SendMessage_PausesTheCalls_WhenTheProviderIsBusy()
    {
        // Arrange
        _factory.Settings["AiCoach:RateLimitRequests"] = "50";
        var client = await CreateClientAsync("ana@example.com");
        _chat.Script = (_, _) => throw new System.ClientModel.ClientResultException(new StatusPipelineResponse(429));
        var busy = await client.PostAsJsonAsync("/api/chat/messages", Message);
        _chat.Script = (_, _) => ScriptedChatClient.Reply("ok");

        // Act
        var paused = await client.PostAsJsonAsync("/api/chat/messages", Message);
        _factory.Time.Advance(TimeSpan.FromSeconds(61));
        var resumed = await client.PostAsJsonAsync("/api/chat/messages", Message);

        // Assert
        await AssertBadRequestAsync(busy, ErrorCodes.ChatProviderBusy);
        await AssertBadRequestAsync(paused, ErrorCodes.ChatProviderBusy);
        Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        Assert.Equal(2, _chat.Calls.Count);
    }

    [Fact]
    public async Task CreateWorkoutTool_CreatesAtMostSevenWorkoutsInOneMessage()
    {
        // Arrange
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Count() switch
        {
            < 8 => ScriptedChatClient.CallTool("create_workout", new { name = $"Day {ScriptedChatClient.ToolResults(messages).Count() + 1}" }),
            _ => ScriptedChatClient.Reply("Done."),
        };
        var client = await CreateClientAsync("ana@example.com");

        // Act
        await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Plan my week", null));

        // Assert
        var workouts = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/workouts");
        Assert.Equal(7, workouts.GetProperty("items").GetArrayLength());
        var results = ScriptedChatClient.ToolResultElements(_chat.Calls[^1]);
        Assert.Equal(ErrorCodes.CoachTooManyWorkoutEdits, results[^1].GetProperty("error").GetString());
    }

    private static ChatResponse WithTokens(ChatResponse response, long tokens)
    {
        response.Usage = new UsageDetails { TotalTokenCount = tokens };

        return response;
    }

    private static async Task AssertBadRequestAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ErrorResponse>())?.Code);
    }

    private async Task<HttpClient> CreateClientAsync(string email)
    {
        await _factory.SeedAsync(_ => { });

        return await RegisterClientAsync(email);
    }

    private async Task<HttpClient> RegisterClientAsync(string email)
    {
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", null, WeightUnit.Kilograms));

        return _factory.CreateBearerClient(accessToken);
    }
}
