using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Chat;
using GymRatService.Common.DTOs.Deloads;
using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;
using Microsoft.Extensions.AI;

namespace GymRatService.IntegrationTests.Chat;

public sealed class CoachEngineStateEndpointsTests : IDisposable
{
    private const string Email = "ana@example.com";

    private const string Password = "password123";

    private readonly GymRatApiFactory _factory = new();
    private readonly ScriptedChatClient _chat = new();

    public CoachEngineStateEndpointsTests()
    {
        _factory.ChatClient = _chat;
        _factory.Settings["AiCoach:RateLimitRequests"] = "20";
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Targets_CarryTheStallEvidenceFailureCountsAndTrainingLoad()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeWorkoutAsync();
        var firstDay = Today();
        foreach (var _ in Enumerable.Range(0, 5))
        {
            await LogSessionAsync(client, workoutId, bench, Sets(10, 2));
        }

        // Act
        var state = await ReadStateAsync(client, workoutId);

        // Assert
        var exercise = Assert.Single(state.GetProperty("exercises").EnumerateArray());
        var target = exercise.GetProperty("target");
        Assert.Equal(bench, target.GetProperty("exerciseId").GetGuid());
        Assert.Equal(nameof(ProgressionReason.ReducedVolume), target.GetProperty("reason").GetString());
        Assert.Equal((2, 3), (target.GetProperty("sets").GetInt32(), target.GetProperty("plannedSets").GetInt32()));
        Assert.Equal(nameof(StrengthConfidence.High), target.GetProperty("confidence").GetString());
        Assert.False(target.TryGetProperty("setAdjustment", out _));
        var trend = exercise.GetProperty("trend");
        Assert.Equal("Stalled", trend.GetProperty("state").GetString());
        Assert.Equal(["NoMeaningfulImprovement"], Strings(trend.GetProperty("evidence")));
        Assert.Equal(5, trend.GetProperty("comparableSessions").GetInt32());
        var compared = Strings(trend.GetProperty("comparedOldestFirst"));
        Assert.Equal(4, compared.Length);
        Assert.All(compared, session => Assert.EndsWith(" 100kg 10reps RIR2 3sets", session, StringComparison.Ordinal));
        Assert.InRange(DateOnly.ParseExact(compared[^1][..10], "yyyy-MM-dd", CultureInfo.InvariantCulture), firstDay, Today());
        Assert.False(target.TryGetProperty("reasonDetails", out _));
        Assert.False(target.TryGetProperty("confidenceReasons", out _));
        Assert.False(target.TryGetProperty("modifiers", out _));
        var failures = exercise.GetProperty("failures");
        Assert.Equal((15, 0, 0), Counts(failures.GetProperty("recent")));
        Assert.False(failures.GetProperty("recent").TryGetProperty("withoutEffort", out _));
        Assert.Equal((15, 0, 0), Counts(failures.GetProperty("baseline")));
        var load = state.GetProperty("trainingLoad");
        Assert.Equal("ShortHistory", load.GetProperty("comparison").GetString());
        var recent = load.GetProperty("recent");
        Assert.Equal((7, 5, 5), (recent.GetProperty("days").GetInt32(), recent.GetProperty("sessions").GetInt32(), recent.GetProperty("sessionsWithoutRpe").GetInt32()));
        Assert.Equal(0, recent.GetProperty("sessionsWithLoad").GetInt32());
        Assert.False(recent.TryGetProperty("knownLoad", out _));
        Assert.Equal(28, load.GetProperty("baseline").GetProperty("days").GetInt32());
        Assert.False(load.TryGetProperty("recentToBaselineRatio", out _));
        Assert.DoesNotContain("Private setup note", state.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Targets_ShowTheDeloadOfferWithItsEvidence_ThenTheAcceptedDeload()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeWorkoutAsync();
        foreach (var (reps, repsInReserve) in new[] { (10, 2), (10, 2), (10, 2), (9, 0), (8, 0) })
        {
            await LogSessionAsync(client, workoutId, bench, Sets(reps, repsInReserve));
        }

        _factory.Time.Advance(TimeSpan.FromHours(1));

        // Act
        var offered = (await ReadStateAsync(client, workoutId)).GetProperty("exercises")[0];
        var accepted = await client.PostAsJsonAsync("/api/deloads", new DeloadOfferRequest(workoutId, bench));
        accepted.EnsureSuccessStatusCode();
        var running = (await ReadStateAsync(client, workoutId)).GetProperty("exercises")[0];

        // Assert
        Assert.Equal(nameof(DeloadTrigger.RepeatedDeclines), offered.GetProperty("target").GetProperty("deloadOffer").GetProperty("trigger").GetString());
        Assert.False(offered.GetProperty("target").TryGetProperty("deload", out _));
        Assert.Equal("Stalled", offered.GetProperty("trend").GetProperty("state").GetString());
        Assert.Equal(["RepeatedHighEffortDeclines"], Strings(offered.GetProperty("trend").GetProperty("evidence")));
        Assert.Equal((15, 6, 0), Counts(offered.GetProperty("failures").GetProperty("recent")));
        Assert.Equal(nameof(ProgressionReason.Deload), running.GetProperty("target").GetProperty("reason").GetString());
        Assert.True(running.GetProperty("target").TryGetProperty("deload", out _));
        Assert.False(running.GetProperty("target").TryGetProperty("deloadOffer", out _));
        Assert.False(offered.TryGetProperty("deloadTrigger", out _));
        Assert.Equal(nameof(DeloadTrigger.RepeatedDeclines), running.GetProperty("deloadTrigger").GetString());
        Assert.False(running.GetProperty("trend").TryGetProperty("restartedAtDeload", out _));
    }

    [Fact]
    public async Task Targets_KeepTheDeloadTriggerAndSayWhereTheTrendRestarted_OnceADeloadSessionIsLogged()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeWorkoutAsync();
        foreach (var (reps, repsInReserve) in new[] { (10, 2), (10, 2), (10, 2), (9, 0), (8, 0) })
        {
            await LogSessionAsync(client, workoutId, bench, Sets(reps, repsInReserve));
        }

        _factory.Time.Advance(TimeSpan.FromHours(1));
        var accepted = await client.PostAsJsonAsync("/api/deloads", new DeloadOfferRequest(workoutId, bench));
        accepted.EnsureSuccessStatusCode();
        var firstDay = Today();
        await LogSessionAsync(client, workoutId, bench, Sets(6, 3));

        // Act
        var exercise = (await ReadStateAsync(client, workoutId)).GetProperty("exercises")[0];

        // Assert
        Assert.Equal(nameof(ProgressionReason.Deload), exercise.GetProperty("target").GetProperty("reason").GetString());
        Assert.Equal(nameof(DeloadTrigger.RepeatedDeclines), exercise.GetProperty("deloadTrigger").GetString());
        var trend = exercise.GetProperty("trend");
        Assert.Equal(("NotEnoughData", 0), (trend.GetProperty("state").GetString(), trend.GetProperty("comparableSessions").GetInt32()));
        Assert.InRange(
            DateOnly.ParseExact(trend.GetProperty("restartedAtDeload").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            firstDay,
            Today());
    }

    [Fact]
    public async Task Targets_SayThatEffortIsMissing_WhenAFlatRunHasNone()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeWorkoutAsync();
        foreach (var _ in Enumerable.Range(0, 5))
        {
            await LogSessionAsync(client, workoutId, bench, Sets(10, null));
        }

        // Act
        var exercise = (await ReadStateAsync(client, workoutId)).GetProperty("exercises")[0];

        // Assert
        Assert.Equal(nameof(StrengthConfidence.Low), exercise.GetProperty("target").GetProperty("confidence").GetString());
        var trend = exercise.GetProperty("trend");
        Assert.Equal("Flat", trend.GetProperty("state").GetString());
        Assert.Equal(["NoMeaningfulImprovement", "NotEnoughEffortData"], Strings(trend.GetProperty("evidence")));
        Assert.EndsWith(" 100kg 10reps 3sets", trend.GetProperty("comparedOldestFirst")[0].GetString(), StringComparison.Ordinal);
        Assert.Equal((15, 0, 15), Counts(exercise.GetProperty("failures").GetProperty("recent")));
    }

    [Fact]
    public async Task Targets_LeaveOutTheComparedSessions_WhenTheExerciseIsProgressing()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeWorkoutAsync();
        foreach (var reps in new[] { 8, 9, 10, 11 })
        {
            await LogSessionAsync(client, workoutId, bench, Sets(reps, 2));
        }

        // Act
        var trend = (await ReadStateAsync(client, workoutId)).GetProperty("exercises")[0].GetProperty("trend");

        // Assert
        Assert.Equal("Progressing", trend.GetProperty("state").GetString());
        Assert.Equal(4, trend.GetProperty("comparableSessions").GetInt32());
        Assert.False(trend.TryGetProperty("evidence", out _));
        Assert.False(trend.TryGetProperty("comparedOldestFirst", out _));
    }

    [Fact]
    public async Task Targets_ReportNotEnoughDataAndNoCounts_WhenNothingIsLogged()
    {
        // Arrange
        var (client, workoutId, _) = await ArrangeWorkoutAsync();

        // Act
        var state = await ReadStateAsync(client, workoutId);

        // Assert
        var exercise = state.GetProperty("exercises")[0];
        Assert.Equal(nameof(ProgressionReason.NoHistory), exercise.GetProperty("target").GetProperty("reason").GetString());
        Assert.False(exercise.GetProperty("target").TryGetProperty("confidence", out _));
        Assert.Equal("NotEnoughData", exercise.GetProperty("trend").GetProperty("state").GetString());
        Assert.Equal(0, exercise.GetProperty("trend").GetProperty("comparableSessions").GetInt32());
        Assert.Equal((0, 0, 0), Counts(exercise.GetProperty("failures").GetProperty("baseline")));
        var recent = state.GetProperty("trainingLoad").GetProperty("recent");
        Assert.Equal((0, 0m), (recent.GetProperty("sessions").GetInt32(), recent.GetProperty("knownLoad").GetDecimal()));
    }

    [Theory]
    [InlineData("01a17eb2-f807-7e3c-a4ac-1c1dacfa3216")]
    [InlineData("01a17eb2-f837-750f-a94b-6ecfb2d41104")]
    public async Task Targets_GiveNoTrendAndNoProposal_ForAnAssistedExercise(string exerciseId)
    {
        // Arrange
        var (client, workoutId, _) = await ArrangeWorkoutAsync();
        var assisted = Guid.Parse(exerciseId);
        await _factory.SeedAsync(context => context.Exercises.Add(new ExerciseCard { Id = assisted, Name = "Assisted", MainMuscle = MuscleGroup.Back, Equipment = Equipment.Machine }));
        (await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(assisted, 3)])))
            .EnsureSuccessStatusCode();
        foreach (var _ in Enumerable.Range(0, 6))
        {
            await LogSessionAsync(client, workoutId, assisted, [new(10, 40, 0), new(10, 40, 0), new(10, 40, 0)]);
        }

        // Act
        var state = await ReadStateAsync(client, workoutId);

        // Assert
        var exercise = Assert.Single(state.GetProperty("exercises").EnumerateArray());
        Assert.Equal("NotEnoughData", exercise.GetProperty("trend").GetProperty("state").GetString());
        Assert.Equal(0, exercise.GetProperty("trend").GetProperty("comparableSessions").GetInt32());
        Assert.False(exercise.TryGetProperty("proposals", out _));
        Assert.True(exercise.GetProperty("target").GetProperty("isAssisted").GetBoolean());
    }

    [Fact]
    public async Task Targets_CompareTheTrainingLoad_WhenEnoughSessionsAreRated()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeWorkoutAsync();
        await LogSessionAsync(client, workoutId, bench, Sets(8, 2), 5);
        foreach (var rpe in new[] { 5, 5, 5, 8 })
        {
            _factory.Time.Advance(TimeSpan.FromDays(8));
            client = await LoginAsync();
            await LogSessionAsync(client, workoutId, bench, Sets(8, 2), rpe);
        }

        // Act
        var load = (await ReadStateAsync(client, workoutId)).GetProperty("trainingLoad");

        // Assert
        Assert.Equal("Available", load.GetProperty("comparison").GetString());
        Assert.Equal(480m, load.GetProperty("estimatedRecentLoad").GetDecimal());
        Assert.Equal(345m, load.GetProperty("estimatedBaselineWeeklyLoad").GetDecimal());
        Assert.Equal(1.39m, load.GetProperty("recentToBaselineRatio").GetDecimal());
        Assert.Equal(1380m, load.GetProperty("baseline").GetProperty("knownLoad").GetDecimal());
        Assert.Equal((12, 0, 0), Counts(load.GetProperty("baseline").GetProperty("failures")));
    }

    [Fact]
    public async Task Targets_ReturnOnlyAnError_ForAnotherUsersWorkout()
    {
        // Arrange
        var (_, workoutId, _) = await ArrangeWorkoutAsync();
        var token = await _factory.RegisterAndLoginAsync(new RegisterRequest("bob@example.com", Password, "Bob", null, WeightUnit.Kilograms));

        // Act
        var result = await ReadStateAsync(_factory.CreateBearerClient(token), workoutId);

        // Assert
        Assert.Equal(ErrorCodes.WorkoutNotFound, result.GetProperty("error").GetString());
        Assert.False(result.TryGetProperty("trainingLoad", out _));
    }

    [Fact]
    public async Task SendMessage_TellsTheModelToStateUncertaintyAndNeverInventNumbers()
    {
        // Arrange
        var (client, _, _) = await ArrangeWorkoutAsync();
        _chat.Script = (_, _) => ScriptedChatClient.Reply("Hello.");

        // Act
        await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Hi", null));

        // Assert
        var system = _chat.Calls[^1][0].Text;
        Assert.Contains("say that the advice is uncertain and why", system, StringComparison.Ordinal);
        Assert.Contains("Never invent or estimate measurements", system, StringComparison.Ordinal);
        Assert.Contains("never present the ratio as an injury risk", system, StringComparison.Ordinal);
        Assert.Contains("the engine is already responding", system, StringComparison.Ordinal);
        Assert.Contains("propose no further cut", system, StringComparison.Ordinal);
        Assert.Contains("deloadTrigger", system, StringComparison.Ordinal);
        Assert.Contains(nameof(DeloadTrigger.DeclinesWithLowReadiness), system, StringComparison.Ordinal);
        var tool = _chat.Options[^1]!.Tools!.OfType<AIFunctionDeclaration>().Single(entry => entry.Name == "get_targets");
        Assert.Contains("when that is absent it has not started and begins with the next session", tool.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Targets_KeepTheTrendOfAWeightIncreaseThatWasOnlyHeldForReadiness()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeWorkoutAsync();
        foreach (var repsInReserve in new[] { 2, 2, 2, 2, 2, 0, 0, 2 })
        {
            await LogSessionAsync(client, workoutId, bench, Sets(12, repsInReserve));
        }

        var before = await ReadStateAsync(client, workoutId);
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/readiness", new SaveReadinessRequest(1))).EnsureSuccessStatusCode();

        // Act
        var after = await ReadStateAsync(client, workoutId);

        // Assert
        var normal = Assert.Single(before.GetProperty("exercises").EnumerateArray());
        var held = Assert.Single(after.GetProperty("exercises").EnumerateArray());
        Assert.Equal(nameof(ProgressionReason.IncreaseWeight), normal.GetProperty("target").GetProperty("reason").GetString());
        Assert.Equal(nameof(ProgressionReason.Hold), held.GetProperty("target").GetProperty("reason").GetString());
        Assert.Contains(nameof(TargetModifier.ReadinessHeldWeight), Strings(held.GetProperty("target").GetProperty("modifiers")));
        Assert.Equal("Flat", normal.GetProperty("trend").GetProperty("state").GetString());
        Assert.Equal("Flat", held.GetProperty("trend").GetProperty("state").GetString());
    }

    private static SessionSetRequest[] Sets(int reps, int? repsInReserve) =>
        Enumerable.Repeat(new SessionSetRequest(reps, 100, repsInReserve), 3).ToArray();

    private static string[] Strings(JsonElement array) => array.EnumerateArray().Select(entry => entry.GetString()!).ToArray();

    private static (int Sets, int AtFailure, int WithoutEffort) Counts(JsonElement count) => (
        count.GetProperty("sets").GetInt32(),
        count.GetProperty("atFailure").GetInt32(),
        count.TryGetProperty("withoutEffort", out var withoutEffort) ? withoutEffort.GetInt32() : 0);

    private DateOnly Today() => DateOnly.FromDateTime(_factory.Time.GetUtcNow().UtcDateTime);

    private async Task<JsonElement> ReadStateAsync(HttpClient client, Guid workoutId)
    {
        _chat.Script = (messages, _) => messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().Any()
            ? ScriptedChatClient.Reply("Done.")
            : ScriptedChatClient.CallTool("get_targets", new { workoutId });

        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("How am I doing?", null));
        response.EnsureSuccessStatusCode();

        using var state = JsonDocument.Parse(ScriptedChatClient.LastToolResult(_chat.Calls[^1]).GetString()!);

        return state.RootElement.Clone();
    }

    private async Task<(HttpClient Client, Guid WorkoutId, Guid ExerciseId)> ArrangeWorkoutAsync()
    {
        await _factory.SeedAsync(_ => { });
        var token = await _factory.RegisterAndLoginAsync(new RegisterRequest(Email, Password, "Ana", null, WeightUnit.Kilograms));
        var client = _factory.CreateBearerClient(token);
        var custom = new { name = "Cable Press", mainMuscle = "Chest", equipment = "Cable", note = "Private setup note" };
        var exercise = await client.PostAsJsonAsync("/api/exercises", custom);
        exercise.EnsureSuccessStatusCode();
        var exerciseId = (await exercise.Content.ReadFromJsonAsync<ExerciseDto>())!.Id;
        var response = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var workoutId = (await response.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        var replace = await client.PutAsJsonAsync(
            $"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(exerciseId, 3)]));
        replace.EnsureSuccessStatusCode();

        return (client, workoutId, exerciseId);
    }

    private async Task<HttpClient> LoginAsync()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(Email, Password));
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();

        return _factory.CreateBearerClient(login!.AccessToken);
    }

    private static async Task LogSessionAsync(HttpClient client, Guid workoutId, Guid exerciseId, SessionSetRequest[] sets, int? rpe = null)
    {
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        var saved = await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{exerciseId}/sets", new SaveExerciseSetsRequest(sets));
        saved.EnsureSuccessStatusCode();
        var finished = await client.PostAsync($"/api/sessions/{sessionId}/finish", null);
        finished.EnsureSuccessStatusCode();

        if (rpe is not null)
        {
            var rated = await client.PutAsJsonAsync($"/api/sessions/{sessionId}/rating", new SaveSessionRatingRequest(rpe, 60));
            rated.EnsureSuccessStatusCode();
        }
    }
}
