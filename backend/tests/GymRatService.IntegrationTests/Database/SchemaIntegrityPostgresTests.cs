using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Users;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Filtering;
using Npgsql;

namespace GymRatService.IntegrationTests.Database;

[Trait("Category", "Postgres")]
[Collection("Postgres")]
public sealed class SchemaIntegrityPostgresTests : IDisposable
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(8);

    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [PostgresFact]
    public async Task ReplaceExercises_StoresEachExerciseOnce_WhenTwoSavesOverlap()
    {
        // Arrange
        var (client, exerciseId, workoutId) = await ArrangeAsync();
        await using var holder = await HoldAsync("""LOCK TABLE "WorkoutExercises" IN SHARE ROW EXCLUSIVE MODE""", null);
        var request = new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(exerciseId, 4)]);

        // Act
        var first = client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", request);
        var second = client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", request);
        await WaitUntilWaitingAsync(2, first, second);
        await holder.CommitAsync();
        var responses = await Task.WhenAll(first, second);

        // Assert
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));
        Assert.Equal(1, await ScalarAsync("""SELECT count(*) FROM "WorkoutExercises" WHERE "WorkoutId" = @id""", workoutId));
    }

    [PostgresFact]
    public async Task Changeset027_KeepsTheNewestCopy_WhenRowsAreDoubled()
    {
        // Arrange
        var (client, exerciseId, workoutId) = await ArrangeAsync();
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{exerciseId}/sets", new SaveExerciseSetsRequest([new(8, 60)]))).EnsureSuccessStatusCode();
        var cleaning = ChangesetSql("027-1-unique-sets-and-positions");
        await using var connection = new NpgsqlConnection(GymRatApiFactory.PostgresConnection);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecuteAsync(connection, transaction, """
            LOCK TABLE "SessionSets", "WorkoutExercises" IN SHARE ROW EXCLUSIVE MODE;
            DROP INDEX "UX_SessionSets_SessionId_ExerciseId_SetNumber";
            CREATE INDEX "IX_SessionSets_SessionId_ExerciseId_SetNumber" ON "SessionSets" ("SessionId", "ExerciseId", "SetNumber");
            DROP INDEX "UX_WorkoutExercises_WorkoutId_Position";
            CREATE INDEX "IX_WorkoutExercises_WorkoutId_Position" ON "WorkoutExercises" ("WorkoutId", "Position");
            """, sessionId, workoutId);
        await ExecuteAsync(connection, transaction, """SELECT pg_sleep(0.02)""", sessionId, workoutId);
        await ExecuteAsync(connection, transaction, """
            INSERT INTO "SessionSets" ("SessionId", "ExerciseId", "SetNumber", "Reps", "WeightKg")
                SELECT "SessionId", "ExerciseId", "SetNumber", 9, "WeightKg" FROM "SessionSets" WHERE "SessionId" = @session;
            INSERT INTO "WorkoutExercises" ("WorkoutId", "ExerciseId", "Position", "TargetSets", "RepsMin", "RepsMax", "RirMin", "RirMax", "WeightStepKg")
                SELECT "WorkoutId", "ExerciseId", "Position", 5, "RepsMin", "RepsMax", "RirMin", "RirMax", "WeightStepKg" FROM "WorkoutExercises" WHERE "WorkoutId" = @workout;
            SET CONSTRAINTS ALL IMMEDIATE;
            """, sessionId, workoutId);

        // Act
        await ExecuteAsync(connection, transaction, cleaning, sessionId, workoutId);

        // Assert
        Assert.Equal(9, await InTransactionAsync(connection, transaction, """SELECT "Reps" FROM "SessionSets" WHERE "SessionId" = @session""", sessionId, workoutId));
        Assert.Equal(5, await InTransactionAsync(connection, transaction, """SELECT "TargetSets" FROM "WorkoutExercises" WHERE "WorkoutId" = @workout""", sessionId, workoutId));
        Assert.Equal(2, await InTransactionAsync(connection, transaction, """
            SELECT count(*) FROM pg_indexes WHERE indexname IN ('UX_SessionSets_SessionId_ExerciseId_SetNumber', 'UX_WorkoutExercises_WorkoutId_Position')
            """, sessionId, workoutId));
        await transaction.RollbackAsync();
    }

    [PostgresFact]
    public async Task DeleteAccount_Succeeds_WhenACustomExerciseWasTrained()
    {
        // Arrange
        var email = $"{Guid.NewGuid():N}@example.com";
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", null, WeightUnit.Kilograms));
        var client = _factory.CreateBearerClient(accessToken);
        var created = await client.PostAsJsonAsync("/api/exercises", new SaveCustomExerciseRequest("Own curl", MuscleGroup.Biceps, Equipment.Dumbbells, null, null));
        var exerciseId = (await created.Content.ReadFromJsonAsync<ExerciseDto>())!.Id;
        var workoutId = await CreateWorkoutAsync(client, exerciseId);
        var sessionId = await StartAndLogAsync(client, workoutId, exerciseId);

        // Act
        var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/users/me")
        {
            Content = JsonContent.Create(new DeleteAccountRequest("password123")),
        });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, await ScalarAsync("""SELECT count(*) FROM "WorkoutSessions" WHERE "Id" = @id""", sessionId));
        Assert.Equal(0, await ScalarAsync("""SELECT count(*) FROM "ExerciseCards" WHERE "Id" = @id""", exerciseId));
        Assert.Equal(0, await ScalarAsync("""SELECT count(*) FROM "SessionSets" WHERE "ExerciseId" = @id""", exerciseId));
    }

    [PostgresFact]
    public async Task DeletingACatalogueExercise_IsRefused_WhenItWasTrained()
    {
        // Arrange
        var (client, exerciseId, workoutId) = await ArrangeAsync();
        await StartAndLogAsync(client, workoutId, exerciseId);
        await using var connection = new NpgsqlConnection(GymRatApiFactory.PostgresConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""DELETE FROM "ExerciseCards" WHERE "Id" = @id""", connection);
        command.Parameters.AddWithValue("id", exerciseId);

        // Act
        var exception = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

        // Assert
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
        Assert.Equal(1, await ScalarAsync("""SELECT count(*) FROM "ExerciseCards" WHERE "Id" = @id""", exerciseId));
    }

    private static string ChangesetSql(string changeSetId)
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "database", "changelog", "db.changelog-master.xml")))
        {
            root = Directory.GetParent(root)?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
        }

        var xml = File.ReadAllText(Path.Combine(root, "database", "changelog", "changes", "027-session-integrity.xml"));
        var match = Regex.Match(xml, $"""<changeSet id="{changeSetId}".*?<sql>(.*?)</sql>""", RegexOptions.Singleline);

        return System.Net.WebUtility.HtmlDecode(match.Groups[1].Value);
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

    private static async Task<Guid> StartAndLogAsync(HttpClient client, Guid workoutId, Guid exerciseId)
    {
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{exerciseId}/sets", new SaveExerciseSetsRequest([new(8, 60)]))).EnsureSuccessStatusCode();

        return sessionId;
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

    private static async Task<HeldLock> HoldAsync(string statement, Guid? id)
    {
        var connection = new NpgsqlConnection(GymRatApiFactory.PostgresConnection);
        await connection.OpenAsync();
        var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(statement, connection, transaction);
        if (id is { } value)
        {
            command.Parameters.AddWithValue("id", value);
        }

        await command.ExecuteNonQueryAsync();

        return new HeldLock(connection, transaction);
    }

    private static async Task WaitUntilWaitingAsync(int requests, params Task[] tasks)
    {
        var deadline = DateTime.UtcNow + WaitLimit;
        while (DateTime.UtcNow < deadline)
        {
            await using var connection = new NpgsqlConnection(GymRatApiFactory.PostgresConnection);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                """
                SELECT count(*) FROM pg_stat_activity
                WHERE datname = current_database() AND wait_event_type = 'Lock'
                  AND (query LIKE '%"Workouts"%' OR query LIKE '%"WorkoutExercises"%')
                """, connection);
            var waiting = Convert.ToInt32(await command.ExecuteScalarAsync());
            if (tasks.Count(task => task.IsCompleted) + waiting >= requests)
            {
                return;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("The requests did not overlap on the held lock.");
    }

    private static async Task<long> ScalarAsync(string statement, Guid id)
    {
        await using var connection = new NpgsqlConnection(GymRatApiFactory.PostgresConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(statement, connection);
        command.Parameters.AddWithValue("id", id);

        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string statement, Guid session, Guid workout)
    {
        await using var command = new NpgsqlCommand(statement, connection, transaction);
        if (statement.Contains("@session"))
        {
            command.Parameters.AddWithValue("session", session);
        }

        if (statement.Contains("@workout"))
        {
            command.Parameters.AddWithValue("workout", workout);
        }

        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> InTransactionAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string statement, Guid session, Guid workout)
    {
        await using var command = new NpgsqlCommand(statement, connection, transaction);
        if (statement.Contains("@session"))
        {
            command.Parameters.AddWithValue("session", session);
        }

        if (statement.Contains("@workout"))
        {
            command.Parameters.AddWithValue("workout", workout);
        }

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
