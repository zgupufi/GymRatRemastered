using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Chat;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;
using Microsoft.Extensions.AI;
using AiChatRole = Microsoft.Extensions.AI.ChatRole;
using ChatRole = GymRatService.Common.Enums.ChatRole;

namespace GymRatService.IntegrationTests.Chat;

public sealed class ChatSafeSaveEndpointsTests : IDisposable
{
    private const string Primary = "primary-model";

    private const string Fallback = "fallback-model";

    private readonly GymRatApiFactory _factory = new();
    private readonly ScriptedChatClient _chat = new();

    public ChatSafeSaveEndpointsTests()
    {
        _factory.ChatClient = _chat;
        _factory.Settings["AiCoach:Model"] = Primary;
        _factory.Settings["AiCoach:FallbackModel"] = Fallback;
        _factory.Settings["AiCoach:MaximumToolIterations"] = "8";
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task SendMessage_ReportsTheNewWorkout_WhenTheProviderFailsAfterCreatingIt()
    {
        // Arrange
        var (client, bench) = await ArrangeAsync();
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Any()
            ? throw new HttpRequestException("busy", null, HttpStatusCode.TooManyRequests)
            : ScriptedChatClient.CallTool("create_workout", new { name = "Push", exercises = new[] { new { exerciseId = bench.Id, targetSets = 3 } } });

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Build a push day", null));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<ChatMessageResponse>())!;
        Assert.True(body.WorkoutsChanged);
        Assert.Equal("I saved your new workouts: Push. I could not finish my answer. Check them before you ask again.", body.Reply);
        var workouts = await client.GetFromJsonAsync<JsonElement>("/api/workouts");
        Assert.Equal(1, workouts.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task SendMessage_NamesTheSavedWorkoutInRomanian_WhenTheClientAsksForIt()
    {
        // Arrange
        var (client, bench) = await ArrangeAsync();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ro");
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Any()
            ? throw new HttpRequestException("busy", null, HttpStatusCode.BadGateway)
            : ScriptedChatClient.CallTool("create_workout", new { name = "Push", exercises = new[] { new { exerciseId = bench.Id, targetSets = 3 } } });

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Fa-mi un antrenament", null));

        // Assert
        var body = (await response.Content.ReadFromJsonAsync<ChatMessageResponse>())!;
        Assert.StartsWith("Am salvat antrenamentele noi: Push.", body.Reply);
    }

    [Fact]
    public async Task SendMessage_ReportsTheCard_WhenTheProviderFailsAfterProposingIt()
    {
        // Arrange
        var (client, bench) = await ArrangeAsync();
        var workoutId = await CreateWorkoutAsync(client, "Push", bench.Id);
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Any()
            ? throw new HttpRequestException("busy", null, HttpStatusCode.BadGateway)
            : ScriptedChatClient.CallTool("propose_workout_deletion", new { workoutId, rationale = "Unused.", requestQuote = "Do I need Push?" });

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Do I need Push?", null));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<ChatMessageResponse>())!;
        Assert.False(body.WorkoutsChanged);
        Assert.Single(body.Suggestions);
        Assert.Equal("Here is my suggestion. I could not finish my answer.", body.Reply);
    }

    [Fact]
    public async Task SendMessage_StaysABadRequest_WhenTheProviderFailsAndNothingWasSaved()
    {
        // Arrange
        var (client, _) = await ArrangeAsync();
        _chat.Script = (_, _) => throw new HttpRequestException("busy", null, HttpStatusCode.BadGateway);

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Hi", null));

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.ChatProviderUnavailable);
    }

    [Fact]
    public async Task SendMessage_ReportsTheNewWorkout_WhenTheLastAnswerIsEmpty()
    {
        // Arrange
        var (client, bench) = await ArrangeAsync();
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Any()
            ? ScriptedChatClient.Reply("")
            : ScriptedChatClient.CallTool("create_workout", new { name = "Push", exercises = new[] { new { exerciseId = bench.Id, targetSets = 3 } } });

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Build a push day", null));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<ChatMessageResponse>())!;
        Assert.True(body.WorkoutsChanged);
        Assert.NotEmpty(body.Reply);
    }

    [Fact]
    public async Task CreateWorkoutTool_SavesNothing_WhenAnExerciseIsUnknown()
    {
        // Arrange
        var (client, bench) = await ArrangeAsync();
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Count() switch
        {
            0 => ScriptedChatClient.CallTool("create_workout", new { name = "Push", exercises = new[] { new { exerciseId = bench.Id, targetSets = 3 }, new { exerciseId = Guid.CreateVersion7(), targetSets = 3 } } }),
            1 => ScriptedChatClient.CallTool("create_workout", new { name = "Push", exercises = new[] { new { exerciseId = bench.Id, targetSets = 3 } } }),
            _ => ScriptedChatClient.Reply("Created Push."),
        };

        // Act
        await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Build a push day", null));

        // Assert
        var workouts = await client.GetFromJsonAsync<JsonElement>("/api/workouts");
        var workout = Assert.Single(workouts.GetProperty("items").EnumerateArray());
        Assert.Equal(1, workout.GetProperty("exerciseCount").GetInt32());
    }

    [Fact]
    public async Task SendMessage_AcceptsABlankAssistantMessageInTheHistory()
    {
        // Arrange
        var (client, _) = await ArrangeAsync();
        _chat.Script = (_, _) => ScriptedChatClient.Reply("Hello again.");
        var history = new List<ChatHistoryItem> { new(ChatRole.User, "Hi"), new(ChatRole.Assistant, "") };

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Still there?", history));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["Hi", "Still there?"], _chat.Calls[0].Where(message => message.Role != AiChatRole.System).Select(message => message.Text));
    }

    [Fact]
    public async Task SendMessage_ReturnsInvalidReply_WhenBothModelsAnswerWithNothing()
    {
        // Arrange
        var (client, _) = await ArrangeAsync();
        _chat.Script = (_, _) => ScriptedChatClient.Reply("");

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Hi", null));

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.ChatInvalidReply);
    }

    [Fact]
    public async Task SendMessage_ReturnsOnlyTheLastText_WhenTheModelWritesNotesBetweenTools()
    {
        // Arrange
        var (client, _) = await ArrangeAsync();
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Count() switch
        {
            0 => WithNote("Let me look that up.", ScriptedChatClient.CallTool("list_workouts")),
            1 => WithNote("One more check.", ScriptedChatClient.CallTool("read_split")),
            _ => ScriptedChatClient.Reply("You have no workouts yet."),
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("What do I have?", null));

        // Assert
        var body = await response.Content.ReadFromJsonAsync<ChatMessageResponse>();
        Assert.Equal("You have no workouts yet.", body?.Reply);
    }

    [Fact]
    public async Task SendMessage_ReturnsInvalidReply_WhenNotesHideAnEmptyLastAnswer()
    {
        // Arrange
        var (client, _) = await ArrangeAsync();
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Any()
            ? ScriptedChatClient.Reply("")
            : WithNote("Step 1.", ScriptedChatClient.CallTool("list_workouts"));

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("What do I have?", null));

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.ChatInvalidReply);
    }

    [Fact]
    public async Task SendMessage_AddsASentence_WhenTheFinalTextWasCutAtTheTokenLimit()
    {
        // Arrange
        var (client, _) = await ArrangeAsync();
        _chat.Script = (_, _) =>
        {
            var reply = ScriptedChatClient.Reply("Start with squats and");
            reply.FinishReason = ChatFinishReason.Length;

            return reply;
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Plan?", null));

        // Assert
        var body = await response.Content.ReadFromJsonAsync<ChatMessageResponse>();
        Assert.Equal("Start with squats and My answer was cut off. Ask me to continue.", body?.Reply);
    }

    [Fact]
    public async Task SendMessage_TriesTheFallbackModel_WhenAToolCallWasCutAtTheTokenLimit()
    {
        // Arrange
        var (client, _) = await ArrangeAsync();
        _chat.Script = (messages, options) =>
        {
            if (ScriptedChatClient.ToolResults(messages).Any())
            {
                return ScriptedChatClient.Reply("Listed.");
            }

            var call = ScriptedChatClient.CallTool("list_workouts");
            call.FinishReason = options?.ModelId == Primary ? ChatFinishReason.Length : ChatFinishReason.ToolCalls;

            return call;
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("List", null));

        // Assert
        var body = await response.Content.ReadFromJsonAsync<ChatMessageResponse>();
        Assert.Equal("Listed.", body?.Reply);
        Assert.Equal([Primary, Fallback], _chat.Options.Take(2).Select(options => options?.ModelId));
    }

    private static ChatResponse WithNote(string note, ChatResponse call)
    {
        call.Messages[0].Contents.Insert(0, new TextContent(note));

        return call;
    }

    private static async Task AssertBadRequestAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(code, error?.Code);
    }

    private static async Task<Guid> CreateWorkoutAsync(HttpClient client, string name, Guid exerciseId)
    {
        var response = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest(name));
        var created = (await response.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!;
        await client.PutAsJsonAsync($"/api/workouts/{created.Id}/exercises", new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(exerciseId, 3)]));

        return created.Id;
    }

    private async Task<(HttpClient Client, ExerciseCard Bench)> ArrangeAsync()
    {
        var bench = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Difficulty = Difficulty.Intermediate };
        await _factory.SeedAsync(context => context.Exercises.Add(bench));
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest("ana@example.com", "password123", "Ana", null, WeightUnit.Kilograms));

        return (_factory.CreateBearerClient(accessToken), bench);
    }
}
