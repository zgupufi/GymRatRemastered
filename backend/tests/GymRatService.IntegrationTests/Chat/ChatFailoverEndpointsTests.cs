using System.ClientModel;
using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Chat;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;

namespace GymRatService.IntegrationTests.Chat;

public sealed class ChatFailoverEndpointsTests : IDisposable
{
    private const string Primary = "primary-model";

    private const string Fallback = "fallback-model";

    private readonly GymRatApiFactory _factory = new();
    private readonly ScriptedChatClient _chat = new();

    public ChatFailoverEndpointsTests()
    {
        _factory.ChatClient = _chat;
        _factory.Settings["AiCoach:Model"] = Primary;
        _factory.Settings["AiCoach:FallbackModel"] = Fallback;
    }

    public void Dispose() => _factory.Dispose();

    public static TheoryData<Exception> FailoverExceptions() =>
    [
        new HttpRequestException("too many", null, HttpStatusCode.TooManyRequests),
        new HttpRequestException("bad gateway", null, HttpStatusCode.BadGateway),
        new HttpRequestException("network down"),
        new TimeoutException(),
        new ArgumentOutOfRangeException("value", "Unknown ChatFinishReason value."),
        new TaskCanceledException("timed out"),
        new ClientResultException(new StatusPipelineResponse(429)),
        new ClientResultException(new StatusPipelineResponse(503)),
        new ClientResultException("no response"),
    ];

    [Theory]
    [MemberData(nameof(FailoverExceptions))]
    public async Task SendMessage_AnswersFromTheFallbackModel_WhenThePrimaryFailsTransiently(Exception failure)
    {
        // Arrange
        _chat.Script = (_, options) => options?.ModelId == Primary
            ? throw failure
            : ScriptedChatClient.Reply("from fallback");
        var client = await CreateClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Hi", null));

        // Assert
        var body = await response.Content.ReadFromJsonAsync<ChatMessageResponse>();
        Assert.Equal("from fallback", body?.Reply);
        Assert.Equal([Primary, Fallback], _chat.Options.Select(options => options?.ModelId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SendMessage_AnswersFromTheFallbackModel_WhenThePrimaryReplyIsEmpty(string emptyReply)
    {
        // Arrange
        _chat.Script = (_, options) => ScriptedChatClient.Reply(options?.ModelId == Primary ? emptyReply : "from fallback");
        var client = await CreateClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Hi", null));

        // Assert
        var body = await response.Content.ReadFromJsonAsync<ChatMessageResponse>();
        Assert.Equal("from fallback", body?.Reply);
    }

    [Fact]
    public async Task SendMessage_AnswersFromTheFallbackModel_WhenThePrimaryReturnsToolCallMarkup()
    {
        // Arrange
        _chat.Script = (_, options) => ScriptedChatClient.Reply(options?.ModelId == Primary ? "<ernie:tool_call><invoke name=\"create_workout\"></invoke></ernie:tool_call>" : "from fallback");
        var client = await CreateClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Hi", null));

        // Assert
        var body = await response.Content.ReadFromJsonAsync<ChatMessageResponse>();
        Assert.Equal("from fallback", body?.Reply);
    }

    [Fact]
    public async Task SendMessage_DoesNotTreatAToolCallAsAnEmptyReply()
    {
        // Arrange
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Any()
            ? ScriptedChatClient.Reply("listed")
            : ScriptedChatClient.CallTool("list_workouts");
        var client = await CreateClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("List", null));

        // Assert
        var body = await response.Content.ReadFromJsonAsync<ChatMessageResponse>();
        Assert.Equal("listed", body?.Reply);
        Assert.All(_chat.Options, options => Assert.Equal(Primary, options?.ModelId));
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    public async Task SendMessage_ReturnsProviderUnavailableWithoutFailingOver_WhenThePrimaryRejectsTheRequest(int status)
    {
        // Arrange
        _chat.Script = (_, _) => throw new HttpRequestException("rejected", null, (HttpStatusCode)status);
        var client = await CreateClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Hi", null));

        // Assert
        await AssertProviderUnavailableAsync(response);
        Assert.Single(_chat.Calls);
    }

    [Fact]
    public async Task SendMessage_ReturnsProviderUnavailableWithoutFailingOver_WhenTheErrorIsNotATransportError()
    {
        // Arrange
        _chat.Script = (_, _) => throw new InvalidOperationException("unexpected");
        var client = await CreateClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Hi", null));

        // Assert
        await AssertProviderUnavailableAsync(response);
        Assert.Single(_chat.Calls);
    }

    [Fact]
    public async Task SendMessage_ReturnsProviderUnavailable_WhenBothModelsFail()
    {
        // Arrange
        _chat.Script = (_, _) => throw new TimeoutException();
        var client = await CreateClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Hi", null));

        // Assert
        await AssertProviderUnavailableAsync(response);
        Assert.Equal(2, _chat.Calls.Count);
    }

    [Fact]
    public async Task SendMessage_ReturnsProviderUnavailable_WhenNoFallbackIsConfiguredAndThePrimaryFails()
    {
        // Arrange
        _factory.Settings["AiCoach:FallbackModel"] = "";
        _chat.Script = (_, _) => throw new TimeoutException();
        var client = await CreateClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Hi", null));

        // Assert
        await AssertProviderUnavailableAsync(response);
        Assert.Single(_chat.Calls);
    }

    [Fact]
    public async Task SendMessage_StartsWithTheFallbackModelForTheRestOfTheMessage_WhenThePrimaryFailed()
    {
        // Arrange
        _chat.Script = (messages, options) => options?.ModelId == Primary
            ? throw new HttpRequestException("bad gateway", null, HttpStatusCode.BadGateway)
            : ScriptedChatClient.ToolResults(messages).Count() switch
            {
                0 => ScriptedChatClient.CallTool("list_workouts"),
                1 => ScriptedChatClient.CallTool("read_split"),
                _ => ScriptedChatClient.Reply("Done."),
            };
        var client = await CreateClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Hi", null));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([Primary, Fallback, Fallback, Fallback], _chat.Options.Select(options => options?.ModelId));
    }

    [Fact]
    public async Task SendMessage_StopsAtTheTotalTimeLimit_WhenTheModelKeepsWaiting()
    {
        // Arrange
        _factory.Settings["AiCoach:TotalTimeoutSeconds"] = "1";
        _factory.Settings["AiCoach:FallbackModel"] = "";
        _chat.Delay = TimeSpan.FromSeconds(30);
        var client = await CreateClientAsync();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Hi", null));

        // Assert
        watch.Stop();
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ErrorCodes.ChatProviderUnavailable, (await response.Content.ReadFromJsonAsync<ErrorResponse>())?.Code);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task SendMessage_KeepsAndReportsASavedWorkout_WhenTheTotalTimeLimitPassesAfterwards()
    {
        // Arrange
        _factory.Settings["AiCoach:TotalTimeoutSeconds"] = "1";
        _factory.Settings["AiCoach:FallbackModel"] = "";
        _chat.DelayAfterTools = TimeSpan.FromSeconds(30);
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Any()
            ? ScriptedChatClient.Reply("Created Push.")
            : ScriptedChatClient.CallTool("create_workout", new { name = "Push" });
        var client = await CreateClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Make a Push workout", null));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<ChatMessageResponse>())!;
        Assert.True(body.WorkoutsChanged);
        Assert.NotEqual("Created Push.", body.Reply);
        var workouts = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/workouts");
        Assert.Equal(1, workouts.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task SendMessage_ReturnsInvalidReply_WhenNoFallbackIsConfiguredAndTheReplyIsEmpty()
    {
        // Arrange
        _factory.Settings["AiCoach:FallbackModel"] = "";
        _chat.Script = (_, _) => ScriptedChatClient.Reply("");
        var client = await CreateClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Hi", null));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ErrorCodes.ChatInvalidReply, (await response.Content.ReadFromJsonAsync<ErrorResponse>())?.Code);
        Assert.Single(_chat.Calls);
    }

    [Fact]
    public async Task SendMessage_ReturnsRateLimited_WhenTheDailyRequestLimitIsReached()
    {
        // Arrange
        _chat.Script = (_, _) => ScriptedChatClient.Reply("ok");
        _factory.Settings["AiCoach:DailyRequestLimit"] = "2";
        _factory.Settings["AiCoach:RateLimitRequests"] = "50";
        var client = await CreateClientAsync();
        var message = new ChatMessageRequest("Hi", null);

        // Act
        var first = await client.PostAsJsonAsync("/api/chat/messages", message);
        var second = await client.PostAsJsonAsync("/api/chat/messages", message);
        var third = await client.PostAsJsonAsync("/api/chat/messages", message);

        // Assert
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, third.StatusCode);
        Assert.Equal(ErrorCodes.ChatRateLimited, (await third.Content.ReadFromJsonAsync<ErrorResponse>())?.Code);
    }

    private static async Task AssertProviderUnavailableAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ErrorCodes.ChatProviderUnavailable, (await response.Content.ReadFromJsonAsync<ErrorResponse>())?.Code);
    }

    private async Task<HttpClient> CreateClientAsync()
    {
        await _factory.SeedAsync(_ => { });
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest("ana@example.com", "password123", "Ana", null, WeightUnit.Kilograms));

        return _factory.CreateBearerClient(accessToken);
    }
}
