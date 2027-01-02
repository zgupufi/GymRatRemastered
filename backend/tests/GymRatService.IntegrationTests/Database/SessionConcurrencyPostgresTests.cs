using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Filtering;
using Npgsql;

namespace GymRatService.IntegrationTests.Database;

[Trait("Category", "Postgres")]
[Collection("Postgres")]
public sealed class SessionConcurrencyPostgresTests : IDisposable
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(8);

    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [PostgresFact]
    public async Task SaveSets_StoresEachSetOnce_WhenTwoSavesOverlap()
    {
        // Arrange
        var (client, exerciseId, workoutId) = await ArrangeAsync();
        var sessionId = await StartAsync(client, workoutId);
        await using var holder = await HoldAsync("""SELECT 1 FROM "WorkoutSessions" WHERE "Id" = @id FOR UPDATE""", sessionId);

        // Act
        var first = SaveAsync(client, sessionId, exerciseId, new SessionSetRequest(8, 60), new SessionSetRequest(8, 60), new SessionSetRequest(7, 60));
        var second = SaveAsync(client, sessionId, exerciseId, new SessionSetRequest(8, 60), new SessionSetRequest(8, 60), new SessionSetRequest(7, 60));
        await WaitUntilSettledAsync(2, first, second);
        await holder.CommitAsync();
        var responses = await Task.WhenAll(first, second);

        // Assert
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));
        Assert.Equal(3, await CountAsync("""SELECT count(*) FROM "SessionSets" WHERE "SessionId" = @id""", sessionId));
    }

    [PostgresFact]
    public async Task SaveSets_StoresOneListAndRefusesTheOther_WhenTwoSavesWithPreviousSetsOverlap()
    {
        // Arrange
        var (client, exerciseId, workoutId) = await ArrangeAsync();
        var sessionId = await StartAsync(client, workoutId);
        (await SaveAsync(client, sessionId, exerciseId, new SessionSetRequest(8, 60))).EnsureSuccessStatusCode();
        await using var holder = await HoldAsync("""SELECT 1 FROM "WorkoutSessions" WHERE "Id" = @id FOR UPDATE""", sessionId);
        var previous = new[] { new SessionSetRequest(8, 60) };

        // Act
        var first = client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{exerciseId}/sets",
            new SaveExerciseSetsRequest([new(8, 60), new(8, 65)], null, previous));
        var second = client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{exerciseId}/sets",
            new SaveExerciseSetsRequest([new(8, 60), new(6, 70)], null, previous));
        await WaitUntilSettledAsync(2, first, second);
        await holder.CommitAsync();
        var responses = await Task.WhenAll(first, second);

        // Assert
        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.NoContent));
        var refused = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.BadRequest);
        Assert.Equal("BLException_SessionsService_SetsChanged", (await refused.Content.ReadFromJsonAsync<GymRatService.Common.Errors.ErrorResponse>())!.Code);
        Assert.Equal(2, await CountAsync("""SELECT count(*) FROM "SessionSets" WHERE "SessionId" = @id""", sessionId));
    }

    [PostgresFact]
    public async Task SaveSets_IsKeptOrRefused_WhenFinishOverlaps()
    {
        // Arrange
        var (client, exerciseId, workoutId) = await ArrangeAsync();
        var sessionId = await StartAsync(client, workoutId);
        await using var holder = await HoldAsync("""SELECT 1 FROM "WorkoutSessions" WHERE "Id" = @id FOR KEY SHARE""", sessionId);

        // Act
        var finish = client.PostAsync($"/api/sessions/{sessionId}/finish", null);
        await WaitUntilSettledAsync(1, finish);
        var save = SaveAsync(client, sessionId, exerciseId, new SessionSetRequest(8, 60));
        await WaitUntilSettledAsync(2, finish, save);
        await holder.CommitAsync();
        var saved = await save;
        await finish;

        // Assert
        if (saved.StatusCode == HttpStatusCode.NoContent)
        {
            Assert.Equal(1, await CountAsync("""SELECT count(*) FROM "SessionSets" WHERE "SessionId" = @id""", sessionId));
            Assert.Equal(1, await CountAsync("""SELECT count(*) FROM "WorkoutSessions" WHERE "Id" = @id AND "FinishedAt" IS NOT NULL""", sessionId));
        }
        else
        {
            Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);
            Assert.Equal(0, await CountAsync("""SELECT count(*) FROM "SessionSets" WHERE "SessionId" = @id""", sessionId));
        }
    }

    [PostgresFact]
    public async Task SaveSets_IsKeptOrRefused_WhenAnotherWorkoutStarts()
    {
        // Arrange
        var (client, exerciseId, workoutId) = await ArrangeAsync();
        var otherWorkoutId = await CreateWorkoutAsync(client, exerciseId);
        var sessionId = await StartAsync(client, workoutId);
        await using var holder = await HoldAsync("""SELECT 1 FROM "WorkoutSessions" WHERE "Id" = @id FOR KEY SHARE""", sessionId);

        // Act
        var start = client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(otherWorkoutId));
        await WaitUntilSettledAsync(1, start);
        var save = SaveAsync(client, sessionId, exerciseId, new SessionSetRequest(8, 60));
        await WaitUntilSettledAsync(2, start, save);
        await holder.CommitAsync();
        var saved = await save;
        var started = await start;

        // Assert
        Assert.Equal(HttpStatusCode.Created, started.StatusCode);
        if (saved.StatusCode == HttpStatusCode.NoContent)
        {
            Assert.Equal(1, await CountAsync("""SELECT count(*) FROM "SessionSets" WHERE "SessionId" = @id""", sessionId));
            Assert.Equal(1, await CountAsync("""SELECT count(*) FROM "WorkoutSessions" WHERE "Id" = @id AND "FinishedAt" IS NOT NULL""", sessionId));
        }
        else
        {
            Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);
            Assert.Equal(0, await CountAsync("""SELECT count(*) FROM "SessionSets" WHERE "SessionId" = @id""", sessionId));
        }
    }

    [PostgresFact]
    public async Task StartSession_ReturnsOneSession_WhenTwoStartsOverlap()
    {
        // Arrange
        var (client, _, workoutId) = await ArrangeAsync();
        await using var holder = await HoldAsync("""SELECT 1 FROM "Workouts" WHERE "Id" = @id FOR UPDATE""", workoutId);

        // Act
        var first = client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var second = client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        await WaitUntilSettledAsync(2, first, second);
        await holder.CommitAsync();
        var responses = await Task.WhenAll(first, second);

        // Assert
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var ids = await Task.WhenAll(responses.Select(async response => (await response.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id));
        Assert.Single(ids.Distinct());
        Assert.Equal(1, await CountAsync("""SELECT count(*) FROM "WorkoutSessions" WHERE "WorkoutId" = @id""", workoutId));
    }

    [PostgresFact]
    public async Task ActiveSession_ClosesAForgottenSessionOnce_WhenTwoReadsOverlap()
    {
        // Arrange
        var (client, exerciseId, workoutId) = await ArrangeAsync();
        var sessionId = await StartAsync(client, workoutId);
        (await SaveAsync(client, sessionId, exerciseId, new SessionSetRequest(8, 60))).EnsureSuccessStatusCode();
        _factory.Time.Advance(TimeSpan.FromHours(13));
        await using var holder = await HoldAsync("""SELECT 1 FROM "WorkoutSessions" WHERE "Id" = @id FOR UPDATE""", sessionId);

        // Act
        var first = client.GetAsync("/api/sessions/active");
        var second = client.GetAsync("/api/sessions/active");
        await WaitUntilSettledAsync(2, first, second);
        await holder.CommitAsync();
        var responses = await Task.WhenAll(first, second);

        // Assert
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(1, await CountAsync("""SELECT count(*) FROM "WorkoutSessions" WHERE "Id" = @id AND "FinishedAt" IS NOT NULL""", sessionId));
        Assert.Equal(1, await CountAsync("""SELECT count(*) FROM "SessionSets" WHERE "SessionId" = @id""", sessionId));
    }

    [PostgresFact]
    public async Task SaveJointAches_Succeeds_WhenTwoSavesOverlap()
    {
        // Arrange
        var (client, exerciseId, workoutId) = await ArrangeAsync();
        var sessionId = await StartAsync(client, workoutId);
        (await SaveAsync(client, sessionId, exerciseId, new SessionSetRequest(8, 60))).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();
        await using var holder = await HoldAsync("""SELECT 1 FROM "WorkoutSessions" WHERE "Id" = @id FOR UPDATE""", sessionId);

        // Act
        var first = client.PutAsJsonAsync($"/api/sessions/{sessionId}/joint-aches", new SaveJointAchesRequest([exerciseId]));
        var second = client.PutAsJsonAsync($"/api/sessions/{sessionId}/joint-aches", new SaveJointAchesRequest([exerciseId]));
        await WaitUntilSettledAsync(2, first, second);
        await holder.CommitAsync();
        var responses = await Task.WhenAll(first, second);

        // Assert
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));
        Assert.Equal(1, await CountAsync("""SELECT count(*) FROM "SessionJointAches" WHERE "SessionId" = @id""", sessionId));
    }

    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, Guid sessionId, Guid exerciseId, params SessionSetRequest[] sets) =>
        client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{exerciseId}/sets", new SaveExerciseSetsRequest(sets));

    private static async Task<Guid> StartAsync(HttpClient client, Guid workoutId)
    {
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));

        return (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
    }

    private static async Task<Guid> CreateWorkoutAsync(HttpClient client, Guid exerciseId)
    {
        var created = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var workoutId = (await created.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        (await client.PutAsJsonAsync(
            $"/api/workouts/{workoutId}/exercises",
            new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(exerciseId, 3)]))).EnsureSuccessStatusCode();

        return workoutId;
    }

    private async Task<(HttpClient Client, Guid ExerciseId, Guid WorkoutId)> ArrangeAsync()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", null, WeightUnit.Kilograms));
        var client = _factory.CreateBearerClient(accessToken);
        var page = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?pagination.pageSize=1");
        var exerciseId = page!.Items[0].Id;

        return (client, exerciseId, await CreateWorkoutAsync(client, exerciseId));
    }

    private static async Task<HeldLock> HoldAsync(string statement, Guid id)
    {
        var connection = new NpgsqlConnection(GymRatApiFactory.PostgresConnection);
        await connection.OpenAsync();
        var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(statement, connection, transaction);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteScalarAsync();

        return new HeldLock(connection, transaction);
    }

    private static async Task WaitUntilSettledAsync(int requests, params Task[] tasks)
    {
        var deadline = DateTime.UtcNow + WaitLimit;
        while (DateTime.UtcNow < deadline)
        {
            var finished = tasks.Count(task => task.IsCompleted);
            var waiting = await CountLockWaitersAsync();
            if (finished + waiting >= requests)
            {
                return;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("The requests did not overlap on the held lock.");
    }

    private static async Task<int> CountLockWaitersAsync()
    {
        await using var connection = new NpgsqlConnection(GymRatApiFactory.PostgresConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND query LIKE '%WorkoutSessions%'", connection);

        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<long> CountAsync(string statement, Guid id)
    {
        await using var connection = new NpgsqlConnection(GymRatApiFactory.PostgresConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(statement, connection);
        command.Parameters.AddWithValue("id", id);

        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private sealed class HeldLock(NpgsqlConnection connection, NpgsqlTransaction transaction) : IAsyncDisposable
    {
        public async Task CommitAsync() => await transaction.CommitAsync();

        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
