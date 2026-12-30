using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Chat;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;
using Microsoft.Extensions.AI;
using AiChatRole = Microsoft.Extensions.AI.ChatRole;

namespace GymRatService.IntegrationTests.Chat;

public sealed class ChatFactsEndpointsTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();
    private readonly ScriptedChatClient _chat = new();

    public ChatFactsEndpointsTests()
    {
        _factory.ChatClient = _chat;
        _factory.Settings["AiCoach:FallbackModel"] = "";
        _factory.Settings["AiCoach:MaximumToolIterations"] = "8";
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task SendMessage_TellsTheCoachTodaysDateInTheZoneOfTheUser()
    {
        // Arrange
        var target = new DateTimeOffset(2026, 12, 25, 23, 30, 0, TimeSpan.Zero);
        _factory.Time.Advance(target - _factory.Time.GetUtcNow());
        _chat.Script = (_, _) => ScriptedChatClient.Reply("ok");
        var client = await CreateClientAsync();

        // Act
        await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Today?", null, "Europe/Bucharest"));

        // Assert
        var notice = _chat.Calls[0].Where(message => message.Role == AiChatRole.System).Select(message => message.Text).First(text => text.StartsWith("Today is"));
        Assert.Contains("Saturday, 2026-12-26", notice);
    }

    [Fact]
    public async Task SendMessage_UsesUtcAndSaysSo_WhenNoZoneIsGiven()
    {
        // Arrange
        _chat.Script = (_, _) => ScriptedChatClient.Reply("ok");
        var client = await CreateClientAsync();

        // Act
        await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Today?", null));

        // Assert
        var notice = _chat.Calls[0].Where(message => message.Role == AiChatRole.System).Select(message => message.Text).First(text => text.StartsWith("Today is"));
        Assert.Contains("UTC", notice);
    }

    [Fact]
    public async Task SendMessage_FallsBackToUtc_WhenTheTimeZoneIsUnknown()
    {
        // Arrange
        _chat.Script = (_, _) => ScriptedChatClient.Reply("ok");
        var client = await CreateClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Today?", null, "Mars/Base"));

        // Assert
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        var notice = _chat.Calls[0].Where(message => message.Role == AiChatRole.System).Select(message => message.Text).First(text => text.StartsWith("Today is"));
        Assert.Contains("UTC", notice);
    }

    [Fact]
    public void TimeZones_AreAvailableOnThisMachine()
    {
        // Act
        var found = TimeZoneInfo.TryFindSystemTimeZoneById("Europe/Bucharest", out _);

        // Assert
        Assert.True(found);
    }

    [Fact]
    public async Task ReadSplitTool_NamesTheDays()
    {
        // Arrange
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Any() ? ScriptedChatClient.Reply("ok") : ScriptedChatClient.CallTool("read_split");
        var client = await CreateClientAsync();

        // Act
        await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("My week?", null));

        // Assert
        var days = ScriptedChatClient.LastToolElement(_chat.Calls[^1]);
        Assert.Equal("Monday", days[0].GetProperty("dayName").GetString());
        Assert.Equal("Sunday", days[6].GetProperty("dayName").GetString());
    }

    [Fact]
    public async Task SearchExercisesTool_ListsTheMuscleGroupsAndReportsTheTotal()
    {
        // Arrange
        await _factory.SeedAsync(context => context.Exercises.AddRange(Enumerable.Range(1, 25).Select(index => new ExerciseCard
        {
            Name = $"Press {index}",
            MainMuscle = MuscleGroup.Chest,
            Difficulty = Difficulty.Intermediate,
        })));
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Any() ? ScriptedChatClient.Reply("ok") : ScriptedChatClient.CallTool("search_exercises", new { muscles = new[] { "Chest" } });
        var client = await CreateClientAsync();

        // Act
        await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Chest?", null));

        // Assert
        var result = ScriptedChatClient.LastToolElement(_chat.Calls[^1]);
        Assert.Equal(20, result.GetProperty("shown").GetInt32());
        Assert.Equal(25, result.GetProperty("total").GetInt32());
        var tool = _chat.Options[0]!.Tools!.OfType<AIFunctionDeclaration>().Single(entry => entry.Name == "search_exercises");
        var muscles = tool.JsonSchema.GetProperty("properties").GetProperty("muscles").ToString();
        foreach (var name in Enum.GetNames<MuscleGroup>())
        {
            Assert.Contains(name, muscles);
        }
    }

    [Fact]
    public async Task CreateWorkoutTool_ExplainsHowToCorrectAnUnknownExercise()
    {
        // Arrange
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Any()
            ? ScriptedChatClient.Reply("ok")
            : ScriptedChatClient.CallTool("create_workout", new { name = "Push", exercises = new[] { new { exerciseId = Guid.CreateVersion7(), targetSets = 3 } } });
        var client = await CreateClientAsync();

        // Act
        await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Push", null));

        // Assert
        var result = ScriptedChatClient.LastToolElement(_chat.Calls[^1]);
        Assert.Equal(ErrorCodes.WorkoutExerciseNotFound, result.GetProperty("error").GetString());
        Assert.Contains("search_exercises", result.GetProperty("hint").GetString());
    }

    [Fact]
    public async Task TargetsTool_NamesTheExercise()
    {
        // Arrange
        var bench = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Difficulty = Difficulty.Intermediate };
        await _factory.SeedAsync(context => context.Exercises.Add(bench));
        var client = await CreateClientAsync();
        var created = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var workoutId = (await created.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        (await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(bench.Id, 3)]))).EnsureSuccessStatusCode();
        _chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Any() ? ScriptedChatClient.Reply("ok") : ScriptedChatClient.CallTool("get_targets", new { workoutId });

        // Act
        await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("How is bench?", null));

        // Assert
        var state = ScriptedChatClient.LastToolElement(_chat.Calls[^1]);
        Assert.Equal("Bench Press", state.GetProperty("exercises")[0].GetProperty("exerciseName").GetString());
    }

    [Theory]
    [InlineData("BusinessLogicExceptionMiddleware.resx")]
    [InlineData("BusinessLogicExceptionMiddleware.ro.resx")]
    public void CoachServiceTexts_ShowNoIdToTheUser(string file)
    {
        // Arrange
        var path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "GymRatService.API", "Resources", "Middleware", file);

        // Act
        var texts = XDocument.Load(path).Descendants("data")
            .Where(entry => entry.Attribute("name")!.Value.StartsWith("BLException_CoachService_", StringComparison.Ordinal))
            .Select(entry => entry.Element("value")!.Value)
            .ToList();

        // Assert
        Assert.NotEmpty(texts);
        Assert.All(texts, text => Assert.DoesNotContain("{0}", text));
    }

    private async Task<HttpClient> CreateClientAsync()
    {
        await _factory.SeedAsync(_ => { });
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest("ana@example.com", "password123", "Ana", null, WeightUnit.Kilograms));

        return _factory.CreateBearerClient(accessToken);
    }
}
