using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Export;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;

namespace GymRatService.IntegrationTests.Sessions;

public sealed class SessionsEndpointsTests : IDisposable
{
    private const string AnyId = "00000000-0000-0000-0000-000000000001";

    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData("POST", "/api/sessions")]
    [InlineData("GET", "/api/sessions")]
    [InlineData("GET", $"/api/sessions/{AnyId}")]
    [InlineData("PUT", $"/api/sessions/{AnyId}")]
    [InlineData("DELETE", $"/api/sessions/{AnyId}")]
    [InlineData("GET", "/api/sessions/active")]
    [InlineData("PUT", $"/api/sessions/{AnyId}/exercises/{AnyId}/sets")]
    [InlineData("PUT", $"/api/sessions/{AnyId}/readiness")]
    [InlineData("PUT", $"/api/sessions/{AnyId}/rating")]
    [InlineData("GET", "/api/sessions/pending-rating")]
    [InlineData("POST", $"/api/sessions/{AnyId}/finish")]
    [InlineData("GET", $"/api/workouts/{AnyId}/last-session")]
    [InlineData("GET", $"/api/exercises/{AnyId}/progress")]
    public async Task SessionEndpoints_ReturnUnauthorized_WhenTheCallerIsNotAuthenticated(string method, string url)
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateClient();

        // Act
        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url));

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task History_PagesFinishedSessionsAndMarksEveryLocalDay()
    {
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var older = await FinishSessionAsync(client, workoutId, bench.Id, new SessionSetRequest(8, 60));
        var newer = await FinishSessionAsync(client, workoutId, bench.Id, new SessionSetRequest(8, 60));
        var open = await StartSessionAsync(client, workoutId);
        await _factory.SeedAsync(context =>
        {
            context.WorkoutSessions.Single(session => session.Id == older).StartedAt =
                new DateTimeOffset(2026, 10, 31, 22, 30, 0, TimeSpan.Zero);
            context.WorkoutSessions.Single(session => session.Id == newer).StartedAt =
                new DateTimeOffset(2026, 11, 4, 13, 0, 0, TimeSpan.Zero);
            context.WorkoutSessions.Single(session => session.Id == open).StartedAt =
                new DateTimeOffset(2026, 11, 5, 13, 0, 0, TimeSpan.Zero);
        });

        var result = await client.GetFromJsonAsync<JsonElement>(
            "/api/sessions?from=2026-11-01&to=2026-12-01&timeZone=Europe%2FBucharest&pagination.pageSize=1");

        Assert.Equal(2, result.GetProperty("totalCount").GetInt32());
        Assert.Equal(newer, result.GetProperty("items")[0].GetProperty("id").GetGuid());
        Assert.Equal(["2026-11-01", "2026-11-04"],
            result.GetProperty("days").EnumerateArray().Select(day => day.GetProperty("date").GetString()));
    }

    [Fact]
    public async Task History_CorrectsSetsAndDeletesProgressAfterTheWorkoutWasDeleted()
    {
        var (bench, _) = await SeedExercisesAsync();
        var owner = await CreateClientAsync("owner@example.com");
        var other = await CreateClientAsync("other@example.com");
        var workoutId = await CreateWorkoutAsync(owner, "Push");
        var sessionId = await FinishSessionAsync(owner, workoutId, bench.Id, new SessionSetRequest(8, 60, 2));
        var path = $"/api/sessions/{sessionId}";
        var change = new { Sets = new[] { new { ExerciseId = bench.Id, SetNumber = 1, Reps = 10, WeightKg = 65, RepsInReserve = 1 } } };

        await AssertBadRequestAsync(await other.GetAsync(path), ErrorCodes.SessionNotFound);
        await AssertBadRequestAsync(await other.PutAsJsonAsync(path, change), ErrorCodes.SessionNotFound);
        await AssertBadRequestAsync(await other.DeleteAsync(path), ErrorCodes.SessionNotFound);
        var invalid = new CorrectSessionRequest([
            new(bench.Id, 1, 9, 60, 2),
            new(bench.Id, 2, 9, 60, 2),
        ]);
        await AssertBadRequestAsync(await owner.PutAsJsonAsync(path, invalid), ErrorCodes.InvalidRequest);
        var unchanged = await owner.GetFromJsonAsync<SessionDetailDto>(path);
        Assert.Equal(8, Assert.Single(Assert.Single(unchanged!.Exercises).Sets).Reps);
        (await owner.DeleteAsync($"/api/workouts/{workoutId}")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutAsJsonAsync(path, change)).StatusCode);

        var detail = await owner.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal("Push", detail.GetProperty("workoutName").GetString());
        var exercise = detail.GetProperty("exercises")[0];
        Assert.Equal(bench.Name, exercise.GetProperty("exerciseName").GetString());
        Assert.Equal(10, exercise.GetProperty("sets")[0].GetProperty("reps").GetInt32());
        var chart = $"/api/exercises/{bench.Id}/progress";
        Assert.Single((await owner.GetFromJsonAsync<JsonElement>(chart)).GetProperty("points").EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync(path)).StatusCode);
        Assert.Empty((await owner.GetFromJsonAsync<JsonElement>(chart)).GetProperty("points").EnumerateArray());
    }

    [Fact]
    public async Task StartSession_ReturnsCreatedWithTheNewId()
    {
        // Arrange
        await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");

        // Act
        var response = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<StartSessionResponse>();
        Assert.NotNull(created);
        Assert.Equal(7, created.Id.Version);
        Assert.Equal($"/api/sessions/{created.Id}", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task StartSession_ReturnsBadRequestWithValidationErrors_WhenTheWorkoutIdIsEmpty()
    {
        // Arrange
        await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");

        // Act
        var response = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(Guid.Empty));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ErrorCodes.InvalidRequest, error?.Code);
        Assert.Equal("WorkoutId", Assert.Single(error!.Errors!).Property);
    }

    [Fact]
    public async Task StartSession_ReturnsWorkoutNotFound_WhenTheWorkoutBelongsToAnotherUser()
    {
        // Arrange
        await SeedExercisesAsync();
        var owner = await CreateClientAsync("owner@example.com");
        var intruder = await CreateClientAsync("intruder@example.com");
        var workoutId = await CreateWorkoutAsync(owner, "Push");

        // Act
        var response = await intruder.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.WorkoutNotFound);
    }

    [Fact]
    public async Task GetActiveSession_ReturnsTheUnfinishedSessionWithItsSavedSets()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench.Id, new SessionSetRequest(8, 60, 2), new SessionSetRequest(6, 62.5m));

        // Act
        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");

        // Assert
        Assert.NotNull(active);
        Assert.Equal(sessionId, active.SessionId);
        Assert.Equal(workoutId, active.WorkoutId);
        Assert.NotNull(active.StartedAt);
        var exercise = Assert.Single(active.Exercises);
        Assert.Equal(bench.Id, exercise.ExerciseId);
        Assert.Equal([new SessionSetDto(1, 8, 60, 2), new SessionSetDto(2, 6, 62.5m)], exercise.Sets);
    }

    [Fact]
    public async Task StartSession_ReturnsTheSameId_WhenTheWorkoutAlreadyHasAnOpenSession()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var first = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, first, bench.Id, new SessionSetRequest(8, 60));

        // Act
        var second = await StartSessionAsync(client, workoutId);

        // Assert
        Assert.Equal(first, second);
        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");
        Assert.Equal(first, active?.SessionId);
        Assert.Equal([new SessionSetDto(1, 8, 60)], Assert.Single(active!.Exercises).Sets);
    }

    [Fact]
    public async Task StartSession_FinishesTheOpenSessionWithSets_WhenAnotherWorkoutIsStarted()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var pushId = await CreateWorkoutAsync(client, "Push");
        var pullId = await CreateWorkoutAsync(client, "Pull");
        var push = await StartSessionAsync(client, pushId);
        await SaveSetsAsync(client, push, bench.Id, new SessionSetRequest(8, 60));

        // Act
        var pull = await StartSessionAsync(client, pullId);

        // Assert
        Assert.NotEqual(push, pull);
        var last = await client.GetFromJsonAsync<LastSessionDto>($"/api/workouts/{pushId}/last-session");
        Assert.Equal(push, last?.SessionId);
        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");
        Assert.Equal(pull, active?.SessionId);
    }

    [Fact]
    public async Task StartSession_ReturnsANewId_WhenThePreviousSessionWasFinished()
    {
        // Arrange
        await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var first = await StartSessionAsync(client, workoutId);
        (await client.PostAsync($"/api/sessions/{first}/finish", null)).EnsureSuccessStatusCode();

        // Act
        var second = await StartSessionAsync(client, workoutId);

        // Assert
        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task GetActiveSession_ReturnsTheUnfinishedSession_WhenNoSetsAreSavedYet()
    {
        // Arrange
        await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var sessionId = await StartSessionAsync(client, workoutId);

        // Act
        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");

        // Assert
        Assert.Equal(sessionId, active?.SessionId);
        Assert.Equal(workoutId, active?.WorkoutId);
        Assert.Empty(active!.Exercises);
    }

    [Fact]
    public async Task GetActiveSession_ReturnsAnEmptyResult_WhenTheWorkoutWasDeleted()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench.Id, new SessionSetRequest(8, 60));
        (await client.DeleteAsync($"/api/workouts/{workoutId}")).EnsureSuccessStatusCode();

        // Act
        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");

        // Assert
        Assert.Null(active?.SessionId);
        Assert.Empty(active!.Exercises);
    }

    [Fact]
    public async Task GetActiveSession_ReturnsAnEmptyResult_WhenTheSessionWasFinished()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench.Id, new SessionSetRequest(8, 60));
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();

        // Act
        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");

        // Assert
        Assert.Null(active?.SessionId);
        Assert.Null(active?.WorkoutId);
        Assert.Null(active?.StartedAt);
        Assert.Empty(active!.Exercises);
    }

    [Fact]
    public async Task GetActiveSession_DoesNotReturnTheSessionOfAnotherUser()
    {
        // Arrange
        await SeedExercisesAsync();
        var owner = await CreateClientAsync("owner@example.com");
        var intruder = await CreateClientAsync("intruder@example.com");
        var workoutId = await CreateWorkoutAsync(owner, "Push");
        await StartSessionAsync(owner, workoutId);

        // Act
        var active = await intruder.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");

        // Assert
        Assert.Null(active?.SessionId);
        Assert.Empty(active!.Exercises);
    }

    [Fact]
    public async Task SaveSets_ReplacesThePreviousSetsOfThatExerciseOnly()
    {
        // Arrange
        var (bench, squat) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench.Id, new SessionSetRequest(8, 60), new SessionSetRequest(8, 60), new SessionSetRequest(6, 62.5m));
        await SaveSetsAsync(client, sessionId, squat.Id, new SessionSetRequest(5, 100));

        // Act
        var response = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(10, 55)]));
        await client.PostAsync($"/api/sessions/{sessionId}/finish", null);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var last = await client.GetFromJsonAsync<LastSessionDto>($"/api/workouts/{workoutId}/last-session");
        Assert.NotNull(last);
        var benchSets = Assert.Single(last.Exercises, exercise => exercise.ExerciseId == bench.Id);
        Assert.Equal([new SessionSetDto(1, 10, 55)], benchSets.Sets);
        var squatSets = Assert.Single(last.Exercises, exercise => exercise.ExerciseId == squat.Id);
        Assert.Equal([new SessionSetDto(1, 5, 100)], squatSets.Sets);
    }

    [Fact]
    public async Task SaveSets_ClearsTheSets_WhenAnEmptyListIsSent()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench.Id, new SessionSetRequest(8, 60));

        // Act
        await SaveSetsAsync(client, sessionId, bench.Id);

        // Assert
        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");
        Assert.Equal(sessionId, active?.SessionId);
        Assert.Empty(active!.Exercises);
    }

    [Fact]
    public async Task SaveSets_ReturnsBadRequestWithValidationErrors_WhenASetIsInvalid()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await StartSessionAsync(client, await CreateWorkoutAsync(client, "Push"));

        // Act
        var response = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(0, 60)]));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ErrorCodes.InvalidRequest, error?.Code);
        Assert.Equal("Sets[0].Reps", Assert.Single(error!.Errors!).Property);
    }

    [Fact]
    public async Task SaveSets_ReturnsSessionNotFound_WhenTheSessionBelongsToAnotherUser()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var owner = await CreateClientAsync("owner@example.com");
        var intruder = await CreateClientAsync("intruder@example.com");
        var sessionId = await StartSessionAsync(owner, await CreateWorkoutAsync(owner, "Push"));

        // Act
        var response = await intruder.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(8, 60)]));

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.SessionNotFound);
    }

    [Fact]
    public async Task SaveSets_ReturnsExerciseNotFound_WhenTheExerciseDoesNotExist()
    {
        // Arrange
        await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await StartSessionAsync(client, await CreateWorkoutAsync(client, "Push"));

        // Act
        var response = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{Guid.CreateVersion7()}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(8, 60)]));

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.ExerciseNotFound);
    }

    [Fact]
    public async Task SaveSets_ReturnsSessionAlreadyFinished_WhenTheSessionIsClosed()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await StartSessionAsync(client, await CreateWorkoutAsync(client, "Push"));
        await SaveSetsAsync(client, sessionId, bench.Id, new SessionSetRequest(8, 60));
        await client.PostAsync($"/api/sessions/{sessionId}/finish", null);

        // Act
        var response = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(8, 60)]));

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.SessionAlreadyFinished);
    }

    [Fact]
    public async Task FinishSession_StoresTheDurationShownInTheLastSession()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench.Id, new SessionSetRequest(8, 60));
        await _factory.SeedAsync(context => context.WorkoutSessions.Single(session => session.Id == sessionId).StartedAt = DateTimeOffset.UtcNow.AddMinutes(-45));

        // Act
        var response = await client.PostAsync($"/api/sessions/{sessionId}/finish", null);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var last = await client.GetFromJsonAsync<LastSessionDto>($"/api/workouts/{workoutId}/last-session");
        Assert.Equal(sessionId, last?.SessionId);
        Assert.InRange(last!.DurationSeconds!.Value, 2700, 2705);
    }

    [Fact]
    public async Task FinishSession_ReturnsSessionAlreadyFinished_WhenCalledTwice()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await StartSessionAsync(client, await CreateWorkoutAsync(client, "Push"));
        await SaveSetsAsync(client, sessionId, bench.Id, new SessionSetRequest(8, 60));
        await client.PostAsync($"/api/sessions/{sessionId}/finish", null);

        // Act
        var response = await client.PostAsync($"/api/sessions/{sessionId}/finish", null);

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.SessionAlreadyFinished);
    }

    [Fact]
    public async Task FinishSession_ReturnsSessionNotFound_WhenTheSessionBelongsToAnotherUser()
    {
        // Arrange
        await SeedExercisesAsync();
        var owner = await CreateClientAsync("owner@example.com");
        var intruder = await CreateClientAsync("intruder@example.com");
        var sessionId = await StartSessionAsync(owner, await CreateWorkoutAsync(owner, "Push"));

        // Act
        var response = await intruder.PostAsync($"/api/sessions/{sessionId}/finish", null);

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.SessionNotFound);
    }

    [Fact]
    public async Task GetLastSession_ReturnsAnEmptySession_WhenTheWorkoutWasNeverFinished()
    {
        // Arrange
        await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        await StartSessionAsync(client, workoutId);

        // Act
        var last = await client.GetFromJsonAsync<LastSessionDto>($"/api/workouts/{workoutId}/last-session");

        // Assert
        Assert.NotNull(last);
        Assert.Null(last.SessionId);
        Assert.Null(last.DurationSeconds);
        Assert.Empty(last.Exercises);
    }

    [Fact]
    public async Task FinishSession_DiscardsASessionWithoutSets_AndKeepsTheEarlierOneAsTheLast()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var logged = await FinishSessionAsync(client, workoutId, bench.Id, new SessionSetRequest(8, 60));
        var unused = await StartSessionAsync(client, workoutId);

        // Act
        var response = await client.PostAsync($"/api/sessions/{unused}/finish", null);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var last = await client.GetFromJsonAsync<LastSessionDto>($"/api/workouts/{workoutId}/last-session");
        Assert.Equal(logged, last?.SessionId);
        Assert.Equal([new SessionSetDto(1, 8, 60)], Assert.Single(last!.Exercises).Sets);
        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");
        Assert.Null(active?.SessionId);
        await AssertBadRequestAsync(await client.PostAsync($"/api/sessions/{unused}/finish", null), ErrorCodes.SessionNotFound);
    }

    [Fact]
    public async Task GetLastSession_ReturnsTheMostRecentFinishedSession()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var first = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, first, bench.Id, new SessionSetRequest(8, 60));
        await client.PostAsync($"/api/sessions/{first}/finish", null);
        var second = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, second, bench.Id, new SessionSetRequest(6, 65), new SessionSetRequest(5, 67.5m));
        await client.PostAsync($"/api/sessions/{second}/finish", null);
        var open = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, open, bench.Id, new SessionSetRequest(1, 200));

        // Act
        var last = await client.GetFromJsonAsync<LastSessionDto>($"/api/workouts/{workoutId}/last-session");

        // Assert
        Assert.NotNull(last);
        Assert.Equal(second, last.SessionId);
        var exercise = Assert.Single(last.Exercises);
        Assert.Equal(bench.Id, exercise.ExerciseId);
        Assert.Equal([new SessionSetDto(1, 6, 65), new SessionSetDto(2, 5, 67.5m)], exercise.Sets);
    }

    [Fact]
    public async Task GetLastSession_ReturnsWorkoutNotFound_WhenTheWorkoutBelongsToAnotherUser()
    {
        // Arrange
        await SeedExercisesAsync();
        var owner = await CreateClientAsync("owner@example.com");
        var intruder = await CreateClientAsync("intruder@example.com");
        var workoutId = await CreateWorkoutAsync(owner, "Push");

        // Act
        var response = await intruder.GetAsync($"/api/workouts/{workoutId}/last-session");

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.WorkoutNotFound);
    }

    [Fact]
    public async Task GetExerciseProgress_ReturnsTheBestSetAndEpleyEstimatePerDayFromTheCallersSessionsOnly()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var ana = await CreateClientAsync("ana@example.com");
        var other = await CreateClientAsync("other@example.com");
        var workoutId = await CreateWorkoutAsync(ana, "Push");
        var otherWorkoutId = await CreateWorkoutAsync(other, "Push");
        var dayOne = await StartSessionAsync(ana, workoutId);
        await SaveSetsAsync(ana, dayOne, bench.Id, new SessionSetRequest(10, 80), new SessionSetRequest(5, 100), new SessionSetRequest(3, 100));
        await ana.PostAsync($"/api/sessions/{dayOne}/finish", null);
        var otherSession = await StartSessionAsync(other, otherWorkoutId);
        await SaveSetsAsync(other, otherSession, bench.Id, new SessionSetRequest(1, 300));
        await _factory.SeedAsync(context => context.WorkoutSessions.Single(session => session.Id == dayOne).StartedAt = DateTimeOffset.UtcNow.AddDays(-2));
        var dayTwo = await StartSessionAsync(ana, workoutId);
        await SaveSetsAsync(ana, dayTwo, bench.Id, new SessionSetRequest(1, 105));
        await ana.PostAsync($"/api/sessions/{dayTwo}/finish", null);

        // Act
        var progress = await GetProgressAsync(ana, $"/api/exercises/{bench.Id}/progress");

        // Assert
        Assert.NotNull(progress);
        Assert.Equal(2, progress.Count);
        Assert.Equal(new BestSetDto(5, 100), progress[0].BestSet);
        Assert.Equal(116.67m, progress[0].EstimatedOneRepMax);
        Assert.Equal(progress[0].Date.AddDays(2), progress[1].Date);
        Assert.Equal(new BestSetDto(1, 105), progress[1].BestSet);
        Assert.Equal(105m, progress[1].EstimatedOneRepMax);
    }

    [Fact]
    public async Task GetExerciseProgress_BucketsTheSessionByTheCallersTimeZone_WhenItStartedJustAfterLocalMidnight()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var lateEvening = new DateTimeOffset(DateTimeOffset.UtcNow.Date.AddDays(-10).AddHours(22).AddMinutes(30), TimeSpan.Zero);
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench.Id, new SessionSetRequest(5, 100));
        await client.PostAsync($"/api/sessions/{sessionId}/finish", null);
        await _factory.SeedAsync(context => context.WorkoutSessions.Single(session => session.Id == sessionId).StartedAt = lateEvening);

        // Act
        var utc = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress");
        var empty = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress?timeZone=");
        var bucharest = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress?timeZone=Europe%2FBucharest");

        // Assert
        Assert.Equal(DateOnly.FromDateTime(lateEvening.UtcDateTime), Assert.Single(utc!).Date);
        Assert.Equal(DateOnly.FromDateTime(lateEvening.UtcDateTime), Assert.Single(empty!).Date);
        Assert.Equal(DateOnly.FromDateTime(lateEvening.UtcDateTime).AddDays(1), Assert.Single(bucharest!).Date);
    }

    [Fact]
    public async Task GetExerciseProgress_IgnoresSessionsThatWereNeverFinished()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var unfinished = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, unfinished, bench.Id, new SessionSetRequest(5, 200));

        // Act
        var progress = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress");

        // Assert
        Assert.Empty(progress!);
    }

    [Fact]
    public async Task GetExerciseProgress_PicksTheBestSetByEstimatedOneRepMax()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench.Id, new SessionSetRequest(1, 110), new SessionSetRequest(10, 85));
        await client.PostAsync($"/api/sessions/{sessionId}/finish", null);

        // Act
        var progress = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress");

        // Assert
        var day = Assert.Single(progress!);
        Assert.Equal(new BestSetDto(10, 85), day.BestSet);
        Assert.Equal(113.33m, day.EstimatedOneRepMax);
    }

    [Fact]
    public async Task GetExerciseProgress_ScoresOnlySetsWithRepsInReserveUpToTwelveReps_AndFlagsTheRest()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var scored = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, scored, bench.Id, new SessionSetRequest(20, 80, 0), new SessionSetRequest(6, 80, 1));
        await client.PostAsync($"/api/sessions/{scored}/finish", null);
        await _factory.SeedAsync(context => context.WorkoutSessions.Single(session => session.Id == scored).StartedAt = DateTimeOffset.UtcNow.AddDays(-3));
        var unscored = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, unscored, bench.Id, new SessionSetRequest(5, 100));
        await client.PostAsync($"/api/sessions/{unscored}/finish", null);

        // Act
        var progress = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress");

        // Assert
        Assert.Equal(2, progress!.Count);
        Assert.Equal(new BestSetDto(6, 80), progress[0].BestSet);
        Assert.Equal(98.67m, progress[0].EstimatedOneRepMax);
        Assert.False(progress[0].IsLowConfidence);
        Assert.Equal(new BestSetDto(5, 100), progress[1].BestSet);
        Assert.True(progress[1].IsLowConfidence);
    }

    [Fact]
    public async Task GetExerciseProgress_DefaultsToTheLastYear_AndHonoursTheRequestedRange()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var recent = await FinishSessionAsync(client, workoutId, bench.Id, new SessionSetRequest(5, 100));
        var sixMonths = await FinishSessionAsync(client, workoutId, bench.Id, new SessionSetRequest(5, 90));
        var twoYears = await FinishSessionAsync(client, workoutId, bench.Id, new SessionSetRequest(5, 80));
        await _factory.SeedAsync(context =>
        {
            context.WorkoutSessions.Single(session => session.Id == recent).StartedAt = DateTimeOffset.UtcNow.AddDays(-20);
            context.WorkoutSessions.Single(session => session.Id == sixMonths).StartedAt = DateTimeOffset.UtcNow.AddMonths(-6);
            context.WorkoutSessions.Single(session => session.Id == twoYears).StartedAt = DateTimeOffset.UtcNow.AddYears(-2);
        });

        // Act
        var byDefault = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress");
        var threeMonths = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress?range=ThreeMonths");
        var oneYear = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress?range=OneYear");
        var all = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress?range=All");

        // Assert
        Assert.Equal([80m, 90m, 100m], all!.Select(point => point.BestSet.WeightKg).Order());
        Assert.Equal([90m, 100m], byDefault!.Select(point => point.BestSet.WeightKg));
        Assert.Equal([90m, 100m], oneYear!.Select(point => point.BestSet.WeightKg));
        Assert.Equal([100m], threeMonths!.Select(point => point.BestSet.WeightKg));
    }

    [Fact]
    public async Task GetExerciseProgress_ReturnsOneBestSetPerDay_WhenTwoSessionsShareTheDay()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var morning = await FinishSessionAsync(client, workoutId, bench.Id, new SessionSetRequest(5, 100), new SessionSetRequest(5, 100), new SessionSetRequest(8, 70));
        var evening = await FinishSessionAsync(client, workoutId, bench.Id, new SessionSetRequest(3, 110));
        var day = DateTimeOffset.UtcNow.Date.AddDays(-3);
        await _factory.SeedAsync(context =>
        {
            context.WorkoutSessions.Single(session => session.Id == morning).StartedAt = new DateTimeOffset(day.AddHours(8), TimeSpan.Zero);
            context.WorkoutSessions.Single(session => session.Id == evening).StartedAt = new DateTimeOffset(day.AddHours(18), TimeSpan.Zero);
        });

        // Act
        var progress = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress");

        // Assert
        var point = Assert.Single(progress!);
        Assert.Equal(DateOnly.FromDateTime(day), point.Date);
        Assert.Equal(new BestSetDto(3, 110), point.BestSet);
        Assert.Equal(121m, point.EstimatedOneRepMax);
    }

    [Fact]
    public async Task GetExerciseProgress_ReturnsASingleBestSet_WhenSeveralSetsAreIdentical()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        await FinishSessionAsync(client, workoutId, bench.Id, new SessionSetRequest(5, 100), new SessionSetRequest(5, 100), new SessionSetRequest(5, 100));

        // Act
        var progress = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress");

        // Assert
        var point = Assert.Single(progress!);
        Assert.Equal(new BestSetDto(5, 100), point.BestSet);
        Assert.Equal(116.67m, point.EstimatedOneRepMax);
    }

    [Fact]
    public async Task GetExerciseProgress_PicksTheHeavierSet_WhenTwoSetsHaveTheSameEstimatedOneRepMax()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        await FinishSessionAsync(client, workoutId, bench.Id, new SessionSetRequest(15, 80), new SessionSetRequest(6, 100));

        // Act
        var progress = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress");

        // Assert
        var point = Assert.Single(progress!);
        Assert.Equal(new BestSetDto(6, 100), point.BestSet);
        Assert.Equal(120m, point.EstimatedOneRepMax);
    }

    [Fact]
    public async Task GetExerciseProgress_ReturnsBadRequest_WhenTheRangeIsUnknown()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");

        // Act
        var response = await client.GetAsync($"/api/exercises/{bench.Id}/progress?range=42");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetExerciseProgress_ReturnsBadRequest_WhenTheTimeZoneIsUnknown()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");

        // Act
        var response = await client.GetAsync($"/api/exercises/{bench.Id}/progress?timeZone=Mars%2FOlympus");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetExerciseProgress_KeepsTheHistory_WhenTheWorkoutIsDeleted()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench.Id, new SessionSetRequest(8, 60));
        await client.PostAsync($"/api/sessions/{sessionId}/finish", null);

        // Act
        var deleted = await client.DeleteAsync($"/api/workouts/{workoutId}");
        var progress = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        var day = Assert.Single(progress!);
        Assert.Equal(new BestSetDto(8, 60), day.BestSet);
        Assert.Equal(76m, day.EstimatedOneRepMax);
    }

    [Fact]
    public async Task GetExerciseProgress_ReturnsAnEmptyList_WhenTheCallerNeverTrainedTheExercise()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");

        // Act
        var progress = await GetProgressAsync(client, $"/api/exercises/{bench.Id}/progress");

        // Assert
        Assert.Empty(progress!);
    }

    [Fact]
    public async Task GetExerciseProgress_ReturnsExerciseNotFound_WhenTheExerciseDoesNotExist()
    {
        // Arrange
        await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");

        // Act
        var response = await client.GetAsync($"/api/exercises/{Guid.CreateVersion7()}/progress");

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.ExerciseNotFound);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public async Task SaveReadiness_StoresTheValueOnTheOpenSession(int readiness)
    {
        // Arrange
        await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await StartSessionAsync(client, await CreateWorkoutAsync(client, "Push"));

        // Act
        var response = await SaveReadinessAsync(client, sessionId, readiness);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");
        Assert.Equal(readiness, active?.Readiness);
    }

    [Fact]
    public async Task SaveReadiness_ReplacesTheEarlierValue()
    {
        // Arrange
        await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await StartSessionAsync(client, await CreateWorkoutAsync(client, "Push"));
        await SaveReadinessAsync(client, sessionId, 2);

        // Act
        await SaveReadinessAsync(client, sessionId, 4);

        // Assert
        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");
        Assert.Equal(4, active?.Readiness);
    }

    [Fact]
    public async Task GetActiveSession_ReturnsNoReadiness_WhenItWasNeverAnswered()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await StartSessionAsync(client, await CreateWorkoutAsync(client, "Push"));
        await SaveSetsAsync(client, sessionId, bench.Id, new SessionSetRequest(8, 60));

        // Act
        var active = await client.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");

        // Assert
        Assert.Equal(sessionId, active?.SessionId);
        Assert.Null(active?.Readiness);
    }

    [Theory]
    [InlineData("{\"readiness\":0}")]
    [InlineData("{\"readiness\":6}")]
    [InlineData("{}")]
    public async Task SaveReadiness_ReturnsBadRequestWithValidationErrors_WhenTheValueIsOutOfRange(string body)
    {
        // Arrange
        await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await StartSessionAsync(client, await CreateWorkoutAsync(client, "Push"));

        // Act
        var response = await client.PutAsync(
            $"/api/sessions/{sessionId}/readiness",
            new StringContent(body, Encoding.UTF8, "application/json"));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ErrorCodes.InvalidRequest, error?.Code);
        Assert.Equal("Readiness", Assert.Single(error!.Errors!).Property);
    }

    [Fact]
    public async Task SaveReadiness_ReturnsSessionNotFound_WhenTheSessionBelongsToAnotherUser()
    {
        // Arrange
        await SeedExercisesAsync();
        var owner = await CreateClientAsync("owner@example.com");
        var intruder = await CreateClientAsync("intruder@example.com");
        var sessionId = await StartSessionAsync(owner, await CreateWorkoutAsync(owner, "Push"));

        // Act
        var response = await SaveReadinessAsync(intruder, sessionId, 3);

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.SessionNotFound);
        var active = await owner.GetFromJsonAsync<ActiveSessionDto>("/api/sessions/active");
        Assert.Null(active?.Readiness);
    }

    [Fact]
    public async Task SaveReadiness_ReturnsSessionAlreadyFinished_WhenTheSessionIsClosed()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await FinishSessionAsync(client, await CreateWorkoutAsync(client, "Push"), bench.Id, new SessionSetRequest(8, 60));

        // Act
        var response = await SaveReadinessAsync(client, sessionId, 3);

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.SessionAlreadyFinished);
    }

    [Fact]
    public async Task GetPendingRating_ReturnsTheFinishedSessionAndBecomesDueAfterThirtyMinutes()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await FinishSessionAsync(client, await CreateWorkoutAsync(client, "Push"), bench.Id, new SessionSetRequest(8, 60));

        // Act
        var early = await GetPendingRatingAsync(client);
        _factory.Time.Advance(TimeSpan.FromMinutes(30));
        var later = await GetPendingRatingAsync(client);

        // Assert
        Assert.Equal(sessionId, early.SessionId);
        Assert.Equal("Push", early.WorkoutName);
        Assert.NotNull(early.FinishedAt);
        Assert.InRange(early.RecordedDurationSeconds!.Value, 0, 60);
        Assert.False(early.DurationNeedsCheck);
        Assert.False(early.IsDue);
        Assert.Equal(early with { IsDue = true, Exercises = later.Exercises, Recent = later.Recent }, later);
        Assert.Equal(early.Exercises.Select(exercise => exercise.ExerciseId), later.Exercises.Select(exercise => exercise.ExerciseId));
    }

    [Fact]
    public async Task GetPendingRating_FlagsATimerThatRanOverFourHours()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await StartSessionAsync(client, await CreateWorkoutAsync(client, "Push"));
        await SaveSetsAsync(client, sessionId, bench.Id, new SessionSetRequest(8, 60));
        _factory.Time.Advance(TimeSpan.FromHours(9));
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();

        // Act
        var pending = await GetPendingRatingAsync(client);

        // Assert
        Assert.Equal(sessionId, pending.SessionId);
        Assert.True(pending.DurationNeedsCheck);
        Assert.InRange(pending.RecordedDurationSeconds!.Value, 32400, 32460);
    }

    [Fact]
    public async Task GetPendingRating_ReturnsNothing_WhenOnlyAnOpenOrAnotherUsersSessionExists()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var other = await CreateClientAsync("other@example.com");
        await FinishSessionAsync(other, await CreateWorkoutAsync(other, "Push"), bench.Id, new SessionSetRequest(8, 60));
        var client = await CreateClientAsync("ana@example.com");
        var open = await StartSessionAsync(client, await CreateWorkoutAsync(client, "Push"));
        await SaveSetsAsync(client, open, bench.Id, new SessionSetRequest(8, 60));

        // Act
        var pending = await GetPendingRatingAsync(client);

        // Assert
        Assert.Equal(new PendingRatingDto(null, null, null, null, false, false, []) with { Exercises = pending.Exercises }, pending);
        Assert.Empty(pending.Exercises);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(10, 65)]
    public async Task SaveRating_StoresTheRatingAndMovesOnToTheEarlierUnratedSession(int rpe, int? minutes)
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var first = await FinishSessionAsync(client, workoutId, bench.Id, new SessionSetRequest(8, 60));
        var second = await FinishSessionAsync(client, workoutId, bench.Id, new SessionSetRequest(8, 60));

        // Act
        var response = await SaveRatingAsync(client, second, rpe, minutes);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(first, (await GetPendingRatingAsync(client)).SessionId);
        var rated = await ExportedSessionAsync(client, second);
        Assert.Equal(rpe, rated.SessionRpe);
        Assert.Equal(minutes * 60, rated.DurationOverrideSeconds);
        Assert.InRange(rated.SessionRpeRecordedAt!.Value, rated.FinishedAt!.Value, _factory.Time.GetUtcNow());
    }

    [Fact]
    public async Task SaveRating_ReplacesTheRatingAndKeepsTheCorrectedDuration_WhenTheDurationIsOmitted()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await FinishSessionAsync(client, await CreateWorkoutAsync(client, "Push"), bench.Id, new SessionSetRequest(8, 60));
        await SaveRatingAsync(client, sessionId, 4, 70);
        var firstRecordedAt = (await ExportedSessionAsync(client, sessionId)).SessionRpeRecordedAt;
        _factory.Time.Advance(TimeSpan.FromHours(1));

        // Act
        var response = await SaveRatingAsync(client, sessionId, 7, null);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var rated = await ExportedSessionAsync(client, sessionId);
        Assert.Equal(7, rated.SessionRpe);
        Assert.Equal(4200, rated.DurationOverrideSeconds);
        Assert.True(rated.SessionRpeRecordedAt > firstRecordedAt);
    }

    [Fact]
    public async Task SaveRating_ReturnsRatingWindowClosed_AndNothingWaits_AfterFortyEightHours()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await FinishSessionAsync(client, await CreateWorkoutAsync(client, "Push"), bench.Id, new SessionSetRequest(8, 60));
        _factory.Time.Advance(TimeSpan.FromHours(48) + TimeSpan.FromMinutes(1));

        // Act
        var response = await SaveRatingAsync(client, sessionId, 5, null);

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.SessionRatingWindowClosed);
        Assert.Null((await GetPendingRatingAsync(client)).SessionId);
    }

    [Fact]
    public async Task SaveRating_ReturnsSessionNotFinished_WhenTheSessionIsOpen()
    {
        // Arrange
        await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await StartSessionAsync(client, await CreateWorkoutAsync(client, "Push"));

        // Act
        var response = await SaveRatingAsync(client, sessionId, 5, null);

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.SessionNotFinished);
    }

    [Fact]
    public async Task SaveRating_ReturnsSessionNotFound_WhenTheSessionBelongsToAnotherUser()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var owner = await CreateClientAsync("owner@example.com");
        var intruder = await CreateClientAsync("intruder@example.com");
        var sessionId = await FinishSessionAsync(owner, await CreateWorkoutAsync(owner, "Push"), bench.Id, new SessionSetRequest(8, 60));

        // Act
        var response = await SaveRatingAsync(intruder, sessionId, 5, null);

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.SessionNotFound);
        Assert.Equal(sessionId, (await GetPendingRatingAsync(owner)).SessionId);
    }

    [Theory]
    [InlineData("{}", "SessionRpe")]
    [InlineData("{\"sessionRpe\":-1}", "SessionRpe")]
    [InlineData("{\"sessionRpe\":11}", "SessionRpe")]
    [InlineData("{\"sessionRpe\":5,\"durationMinutes\":0}", "DurationMinutes")]
    [InlineData("{\"sessionRpe\":5,\"durationMinutes\":361}", "DurationMinutes")]
    public async Task SaveRating_ReturnsBadRequestWithValidationErrors_WhenAValueIsOutOfRange(string body, string property)
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await FinishSessionAsync(client, await CreateWorkoutAsync(client, "Push"), bench.Id, new SessionSetRequest(8, 60));

        // Act
        var response = await client.PutAsync(
            $"/api/sessions/{sessionId}/rating",
            new StringContent(body, Encoding.UTF8, "application/json"));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ErrorCodes.InvalidRequest, error?.Code);
        Assert.Equal(property, Assert.Single(error!.Errors!).Property);
    }

    [Fact]
    public async Task SaveRating_KeepsTheTimeTheRatingWasGiven_WhenOnlyTheDurationChanges()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var sessionId = await FinishSessionAsync(client, await CreateWorkoutAsync(client, "Push"), bench.Id, new SessionSetRequest(8, 60));
        await SaveRatingAsync(client, sessionId, 4, null);
        var givenAt = (await ExportedSessionAsync(client, sessionId)).SessionRpeRecordedAt;
        _factory.Time.Advance(TimeSpan.FromHours(1));

        // Act
        var response = await SaveRatingAsync(client, sessionId, 4, 50);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var rated = await ExportedSessionAsync(client, sessionId);
        Assert.Equal(3000, rated.DurationOverrideSeconds);
        Assert.NotNull(givenAt);
        Assert.Equal(givenAt, rated.SessionRpeRecordedAt);
    }

    [Fact]
    public async Task GetPendingRating_ReturnsTheNextSessionThatWasNotSkipped()
    {
        // Arrange
        var (bench, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, "Push");
        var first = await FinishSessionAsync(client, workoutId, bench.Id, new SessionSetRequest(8, 60));
        var second = await FinishSessionAsync(client, workoutId, bench.Id, new SessionSetRequest(8, 60));

        // Act
        var older = await client.GetFromJsonAsync<PendingRatingDto>($"/api/sessions/pending-rating?skippedSessionIds={second}");
        var none = await client.GetFromJsonAsync<PendingRatingDto>($"/api/sessions/pending-rating?skippedSessionIds={second}&skippedSessionIds={first}");

        // Assert
        Assert.Equal(first, older?.SessionId);
        Assert.Null(none?.SessionId);
    }

    [Fact]
    public async Task GetPendingRating_ReturnsBadRequestWithValidationErrors_WhenTooManySessionsAreSkipped()
    {
        // Arrange
        await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var query = string.Join('&', Enumerable.Range(0, 11).Select(_ => $"skippedSessionIds={Guid.CreateVersion7()}"));

        // Act
        var response = await client.GetAsync($"/api/sessions/pending-rating?{query}");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ErrorCodes.InvalidRequest, error?.Code);
        Assert.Equal("SkippedSessionIds", Assert.Single(error!.Errors!).Property);
    }

    private static Task<HttpResponseMessage> SaveRatingAsync(HttpClient client, Guid sessionId, int rpe, int? minutes) =>
        client.PutAsJsonAsync($"/api/sessions/{sessionId}/rating", new SaveSessionRatingRequest(rpe, minutes));

    private static async Task<PendingRatingDto> GetPendingRatingAsync(HttpClient client) =>
        await client.GetFromJsonAsync<PendingRatingDto>("/api/sessions/pending-rating")
            ?? throw new InvalidOperationException("Pending rating returned nothing.");

    private static async Task<ExportSessionDto> ExportedSessionAsync(HttpClient client, Guid sessionId)
    {
        var export = await client.GetFromJsonAsync<UserExportDto>("/api/users/me/export");

        return export!.Sessions.Single(session => session.Id == sessionId);
    }

    private static Task<HttpResponseMessage> SaveReadinessAsync(HttpClient client, Guid sessionId, int readiness) =>
        client.PutAsJsonAsync($"/api/sessions/{sessionId}/readiness", new SaveReadinessRequest(readiness));

    private static async Task AssertBadRequestAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(code, error?.Code);
    }

    private async Task<HttpClient> CreateClientAsync(string email)
    {
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", null, WeightUnit.Kilograms));

        return _factory.CreateBearerClient(accessToken);
    }

    private async Task<(ExerciseCard Bench, ExerciseCard Squat)> SeedExercisesAsync()
    {
        var bench = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest };
        var squat = new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs };
        await _factory.SeedAsync(context => context.Exercises.AddRange(bench, squat));

        return (bench, squat);
    }

    private static async Task<Guid> CreateWorkoutAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest(name));
        var created = await response.Content.ReadFromJsonAsync<CreateWorkoutResponse>();

        return created?.Id ?? throw new InvalidOperationException("Create workout did not return an id.");
    }

    private static async Task<List<ExerciseProgressDto>> GetProgressAsync(HttpClient client, string url) =>
        (await client.GetFromJsonAsync<ExerciseProgressResponseDto>(url))!.Points.ToList();

    private static async Task<Guid> FinishSessionAsync(HttpClient client, Guid workoutId, Guid exerciseId, params SessionSetRequest[] sets)
    {
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, exerciseId, sets);
        var finish = await client.PostAsync($"/api/sessions/{sessionId}/finish", null);
        finish.EnsureSuccessStatusCode();

        return sessionId;
    }

    private static async Task<Guid> StartSessionAsync(HttpClient client, Guid workoutId)
    {
        var response = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var created = await response.Content.ReadFromJsonAsync<StartSessionResponse>();

        return created?.Id ?? throw new InvalidOperationException("Start session did not return an id.");
    }

    private static async Task SaveSetsAsync(HttpClient client, Guid sessionId, Guid exerciseId, params SessionSetRequest[] sets)
    {
        var response = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{exerciseId}/sets",
            new SaveExerciseSetsRequest(sets));

        response.EnsureSuccessStatusCode();
    }
}
