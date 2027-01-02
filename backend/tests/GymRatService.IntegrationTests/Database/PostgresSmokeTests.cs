using System.Net;
using System.Net.Http.Json;
using GymRatService.API.Health;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Chat;
using GymRatService.Common.DTOs.Coach;
using GymRatService.Common.DTOs.Deloads;
using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.DTOs.Users;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Filtering;
using GymRatService.IntegrationTests.Chat;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Progression;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Npgsql;

namespace GymRatService.IntegrationTests.Database;

[Trait("Category", "Postgres")]
[Collection("Postgres")]
public sealed class PostgresSmokeTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [PostgresFact]
    public async Task Health_ReturnsOk_WhenPostgresIsReachable()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [PostgresFact]
    public async Task Health_ReturnsServiceUnavailable_WhenTheNewestChangesetIsNotApplied()
    {
        using var notMigrated = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton(new SchemaReadiness("999-not-applied"))));
        using var client = notMigrated.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [PostgresFact]
    public async Task Health_ReturnsOk_WhenTheNewestChangesetIsApplied()
    {
        var readiness = new SchemaReadiness(SchemaVersion.RequiredChangesets);
        using var migrated = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton(readiness)));
        using var client = migrated.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(readiness.Confirmed);
    }

    [PostgresFact]
    public async Task Register_StoresTheUserAndTheProfileCanBeRead()
    {
        // Arrange
        var email = $"{Guid.NewGuid():N}@example.com";
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", "Pop", WeightUnit.Pounds));

        // Act
        var profile = await _factory.CreateBearerClient(accessToken).GetFromJsonAsync<UserProfileDto>("/api/users/me");

        // Assert
        Assert.NotNull(profile);
        Assert.Equal(new UserProfileDto(profile.Id, "Ana", "Pop", email, WeightUnit.Pounds, 90, null), profile);
    }

    [PostgresFact]
    public async Task GetExercises_ReturnsTheCatalogSeededByLiquibase()
    {
        // Arrange
        var client = await CreateClientAsync();

        // Act
        var page = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?pagination.pageSize=100");

        // Assert
        Assert.NotNull(page);
        Assert.True(page.TotalCount >= 89);
        Assert.All(page.Items, item => Assert.Equal(7, item.Id.Version));
    }

    [PostgresFact]
    public async Task GetExercises_ReturnsACatalogThatMatchesTheClassProfileAudit()
    {
        // Arrange
        var client = await CreateClientAsync();

        // Act
        var catalog = new List<ExerciseDto>();
        PagedResult<ExerciseDto> page;
        var pageNumber = 1;

        do
        {
            page = (await client.GetFromJsonAsync<PagedResult<ExerciseDto>>(
                $"/api/exercises?pagination.pageSize=100&pagination.page={pageNumber++}"))!;
            catalog.AddRange(page.Items);
        }
        while (page.Items.Count > 0 && catalog.Count < page.TotalCount);

        var counts = catalog
            .Where(exercise => !exercise.IsCustom)
            .GroupBy(exercise => ExerciseClassifier.Classify(exercise.MainMuscle, exercise.MovementPattern))
            .ToDictionary(group => group.Key, group => group.Count());

        // Assert
        Assert.Equal(
            new Dictionary<ExerciseClassProfile, int>
            {
                [new(BodyRegion.Upper, ExerciseMechanic.Compound)] = 45,
                [new(BodyRegion.Upper, ExerciseMechanic.Isolation)] = 49,
                [new(BodyRegion.Lower, ExerciseMechanic.Compound)] = 25,
                [new(BodyRegion.Lower, ExerciseMechanic.Isolation)] = 13,
                [ExerciseClassProfile.Neutral] = 21,
            },
            counts);
    }

    [PostgresFact]
    public async Task ExercisesCompatibilityView_ExposesOnlyThePublicCatalog()
    {
        using var client = await CreateClientAsync();
        var catalogId = await FirstExerciseIdAsync(client);
        using var response = await client.PostAsJsonAsync("/api/exercises",
            new SaveCustomExerciseRequest("Private cable row", MuscleGroup.Back, Equipment.Cable, null, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var custom = (await response.Content.ReadFromJsonAsync<ExerciseDto>())!;
        Assert.True(custom.IsCustom);
        Assert.Equal(7, custom.Id.Version);

        await using var connection = new NpgsqlConnection(GymRatApiFactory.PostgresConnection);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """SELECT "Id" FROM "Exercises" WHERE "Id" = ANY(@ids)""";
        command.Parameters.AddWithValue("ids", new[] { catalogId, custom.Id });
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(catalogId, reader.GetGuid(0));
        Assert.False(await reader.ReadAsync());
    }

    [PostgresFact]
    public async Task WorkoutSession_CanBeStartedLoggedAndFinished()
    {
        // Arrange
        var client = await CreateClientAsync();
        var exerciseId = await FirstExerciseIdAsync(client);
        var workoutId = await CreateWorkoutAsync(client, exerciseId);

        // Act
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        var saved = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{exerciseId}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(8, 62.5m), new SessionSetRequest(6, 65m, 2)]));
        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");
        var finished = await client.PostAsync($"/api/sessions/{sessionId}/finish", null);
        var progress = (await client.GetFromJsonAsync<ExerciseProgressResponseDto>($"/api/exercises/{exerciseId}/progress"))!.Points;
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        // Assert
        Assert.Equal(HttpStatusCode.Created, started.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        Assert.Equal(sessionId, active?.SessionId);
        Assert.Equal(HttpStatusCode.NoContent, finished.StatusCode);
        var day = Assert.Single(progress!);
        Assert.Equal(new BestSetDto(6, 65m), day.BestSet);
        Assert.False(day.IsLowConfidence);
        Assert.NotNull(Assert.Single(targets!).LastWeightKg);

        var from = day.Date.ToString("yyyy-MM-dd");
        var to = day.Date.AddDays(1).ToString("yyyy-MM-dd");
        var history = await client.GetFromJsonAsync<SessionHistoryDto>($"/api/sessions?from={from}&to={to}");
        Assert.Equal(sessionId, Assert.Single(history!.Items).Id);
        Assert.Equal(new SessionHistoryDayDto(day.Date, 1), Assert.Single(history.Days));

        var path = $"/api/sessions/{sessionId}";
        var correction = new CorrectSessionRequest([new(exerciseId, 1, 10, 62.5m, 2)]);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync(path, correction)).StatusCode);
        var detail = await client.GetFromJsonAsync<SessionDetailDto>(path);
        Assert.Equal(10, Assert.Single(detail!.Exercises).Sets[0].Reps);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(path)).StatusCode);
    }

    [PostgresFact]
    public async Task TrainingLoad_ReadsARatedSessionFromPostgres()
    {
        // Arrange
        var email = $"{Guid.NewGuid():N}@example.com";
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", null, WeightUnit.Kilograms));
        var client = _factory.CreateBearerClient(accessToken);
        var exerciseId = await FirstExerciseIdAsync(client);
        var workoutId = await CreateWorkoutAsync(client, exerciseId);
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        (await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{exerciseId}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(8, 62.5m, 0)]))).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/rating", new SaveSessionRatingRequest(6, 45))).EnsureSuccessStatusCode();

        // Act
        using var scope = _factory.Services.CreateScope();
        var state = await scope.ServiceProvider.GetRequiredService<ITrainingLoadService>()
            .GetTrainingLoadAsync(Guid.Parse(new JsonWebToken(accessToken).Subject), CancellationToken.None);

        // Assert
        Assert.Equal(270m, state.Recent.KnownLoad);
        Assert.Equal(new FailureCount(1, 1, 0, 1), state.Baseline.Failures);
        Assert.Equal(TrainingLoadComparisonStatus.ShortHistory, state.Comparison.Status);
    }

    [PostgresFact]
    public async Task Deload_IsOfferedAcceptedStartedAndListedOnPostgres()
    {
        // Arrange
        var client = await CreateClientAsync();
        var exerciseId = await FirstExerciseIdAsync(client);
        var workoutId = await CreateWorkoutAsync(client, exerciseId);
        foreach (var (reps, repsInReserve) in new[] { (10, 2), (10, 2), (10, 2), (9, 1), (8, 1) })
        {
            await CompleteSessionAsync(client, workoutId, exerciseId, new SessionSetRequest(reps, 100, repsInReserve));
        }

        // Act
        var accepted = await client.PostAsJsonAsync("/api/deloads", new DeloadOfferRequest(workoutId, exerciseId));
        var id = (await accepted.Content.ReadFromJsonAsync<CreateDeloadResponse>())!.Id;
        await CompleteSessionAsync(client, workoutId, exerciseId, new SessionSetRequest(6, 90, 3));
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");
        var listed = await client.GetFromJsonAsync<PagedResult<DeloadDto>>("/api/deloads?search.term=a");
        var ended = await client.PostAsync($"/api/deloads/{id}/end", null);

        // Assert
        var target = Assert.Single(targets!);
        Assert.Equal((ProgressionReason.Deload, 100m), (target.Reason, target.LastWeightKg!.Value));
        Assert.NotNull(target.ReliefEndsAt);
        Assert.All(listed!.Items, deload => Assert.Equal(id, deload.Id));
        Assert.Equal(HttpStatusCode.NoContent, ended.StatusCode);
    }

    private static async Task CompleteSessionAsync(HttpClient client, Guid workoutId, Guid exerciseId, SessionSetRequest set)
    {
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        (await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{exerciseId}/sets",
            new SaveExerciseSetsRequest([set]))).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();
    }

    [PostgresFact]
    public async Task StartSession_ReturnsTheOpenSession_WhenTheSameWorkoutIsStartedTwice()
    {
        // Arrange
        var client = await CreateClientAsync();
        var workoutId = await CreateWorkoutAsync(client, await FirstExerciseIdAsync(client));
        var first = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));

        // Act
        var second = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));

        // Assert
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var firstId = (await first.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        var secondId = (await second.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        Assert.Equal(firstId, secondId);
    }

    [PostgresFact]
    public async Task GetExercises_ReturnsADifferentCorrectDescriptionForEveryCatalogExercise()
    {
        // Arrange
        var client = await CreateClientAsync();

        // Act
        var first = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?pagination.pageSize=100&pagination.page=1");
        var second = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?pagination.pageSize=100&pagination.page=2");

        // Assert
        var exercises = first!.Items.Concat(second!.Items).Where(item => !item.IsCustom).ToList();
        Assert.NotEmpty(exercises);
        var descriptions = exercises.Select(item => item.Description).ToList();
        Assert.All(descriptions, description => Assert.False(string.IsNullOrWhiteSpace(description)));
        Assert.Equal(descriptions.Count, descriptions.Distinct().Count());
        AssertDescription(exercises, "Hip Thrust", "glute activation");
        AssertDescription(exercises, "Leg Extensions", "quadriceps");
        AssertDescription(exercises, "Face Pulls", "toward your face");
        AssertDescription(exercises, "Chest Press Machine", "isolates the chest");
        AssertDescription(exercises, "One-Arm Dumbbell Row", "Unilateral");
        AssertDescription(exercises, "Shoulder Shrugs", "upper trapezius");
        AssertDescription(exercises, "Back Extensions", "erector spinae");
        AssertDescription(exercises, "Goblet Squats", "chest height and squat");
    }

    [PostgresFact]
    public async Task CreateCustomExercise_NeverPassesTheLimit_WhenManyRequestsArriveAtOnce()
    {
        // Arrange
        var client = await CreateClientAsync();
        for (var index = 0; index < 295; index++)
        {
            Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/exercises", new { name = $"Custom {index}", mainMuscle = "Back", equipment = "Cable" })).StatusCode);
        }

        // Act
        var responses = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(index => client.PostAsJsonAsync("/api/exercises", new { name = $"Parallel {index}", mainMuscle = "Back", equipment = "Cable" })));

        // Assert
        Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.Equal(15, responses.Count(response => response.StatusCode == HttpStatusCode.BadRequest));
        var customCount = 0;
        for (var page = 1; page <= 6; page++)
        {
            var result = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>($"/api/exercises?pagination.pageSize=100&pagination.page={page}&includeArchived=true");
            customCount += result!.Items.Count(item => item.IsCustom);
        }

        Assert.Equal(300, customCount);
    }

    [PostgresFact]
    public async Task RestoreCustomExercise_Succeeds_WhenRestoredSeveralTimesAtOnce()
    {
        // Arrange
        var client = await CreateClientAsync();
        var created = await client.PostAsJsonAsync("/api/exercises", new { name = "Restore me", mainMuscle = "Back", equipment = "Cable" });
        var id = (await created.Content.ReadFromJsonAsync<ExerciseDto>())!.Id;
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/exercises/{id}")).StatusCode);

        // Act
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.PostAsync($"/api/exercises/{id}/restore", null)));

        // Assert
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));
        Assert.False((await client.GetFromJsonAsync<ExerciseDto>($"/api/exercises/{id}"))!.IsArchived);
    }

    [PostgresFact]
    public async Task ApplyCoachCard_KeepsAPoundStep()
    {
        // Arrange
        var chat = new ScriptedChatClient();
        _factory.ChatClient = chat;
        var accessToken = await _factory.RegisterAndLoginAsync(
            new RegisterRequest($"{Guid.NewGuid():N}@example.com", "password123", "Ana", null, WeightUnit.Pounds));
        var client = _factory.CreateBearerClient(accessToken);
        var catalog = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?pagination.pageSize=100");
        var exerciseId = catalog!.Items.First(item => !item.IsCustom && item.Equipment == Equipment.Barbell).Id;
        var workoutId = await CreateWorkoutAsync(client, exerciseId);
        const string message = "Use a smaller weight step";
        chat.Script = (messages, _) => ScriptedChatClient.ToolResults(messages).Any()
            ? ScriptedChatClient.Reply("Done.")
            : ScriptedChatClient.CallTool(
                "propose_exercise_change",
                new { workoutId, exerciseId, weightStep = 2.5, requestQuote = message, rationale = "Asked." });
        var reply = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest(message, null));
        reply.EnsureSuccessStatusCode();
        var pending = await client.GetFromJsonAsync<PagedResult<CoachSuggestionDto>>("/api/coach/suggestions");
        var card = Assert.Single(pending!.Items);

        // Act
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        Assert.Equal(1.134m, card.WeightStepKg);
        Assert.Equal(HttpStatusCode.NoContent, apply.StatusCode);
        var workout = await client.GetFromJsonAsync<WorkoutDto>($"/api/workouts/{workoutId}");
        Assert.Equal(1.13m, Assert.Single(workout!.Exercises).WeightStepKg);
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");
        Assert.Equal(1.134m, Assert.Single(targets!).WeightStepKg);
    }

    private static void AssertDescription(IEnumerable<ExerciseDto> exercises, string name, string fragment)
    {
        var exercise = Assert.Single(exercises, item => item.Name == name);
        Assert.Contains(fragment, exercise.Description);
    }

    private async Task<HttpClient> CreateClientAsync()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", null, WeightUnit.Kilograms));

        return _factory.CreateBearerClient(accessToken);
    }

    private static async Task<Guid> FirstExerciseIdAsync(HttpClient client)
    {
        var page = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?pagination.pageSize=1");

        return page!.Items[0].Id;
    }

    private static async Task<Guid> CreateWorkoutAsync(HttpClient client, Guid exerciseId)
    {
        var created = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var workoutId = (await created.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        var replaced = await client.PutAsJsonAsync(
            $"/api/workouts/{workoutId}/exercises",
            new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(exerciseId, 3)]));
        replaced.EnsureSuccessStatusCode();

        return workoutId;
    }

    [PostgresFact]
    public async Task GetExercises_ReturnsTheCorrectedTagsOfTheCatalogRows()
    {
        // Arrange
        var client = await CreateClientAsync();

        // Act
        var first = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?pagination.pageSize=100&pagination.page=1");
        var second = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?pagination.pageSize=100&pagination.page=2");

        // Assert
        var exercises = first!.Items.Concat(second!.Items).ToList();
        Assert.Equal(Equipment.Bodyweight, Assert.Single(exercises, item => item.Name == "Back Extensions").Equipment);
        Assert.Equal(Equipment.Bodyweight, Assert.Single(exercises, item => item.Name == "Decline Sit-ups").Equipment);
        Assert.Equal(Difficulty.Intermediate, Assert.Single(exercises, item => item.Name == "Pull-ups").Difficulty);
        Assert.Equal(Equipment.Barbell, Assert.Single(exercises, item => item.Name == "T-Bar Row").Equipment);
    }
}
