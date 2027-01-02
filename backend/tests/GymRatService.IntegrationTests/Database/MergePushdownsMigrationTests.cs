using System.Net.Http.Json;
using System.Xml.Linq;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Users;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using Npgsql;

namespace GymRatService.IntegrationTests.Database;

[Trait("Category", "Postgres")]
public sealed class MergePushdownsMigrationTests : IDisposable
{
    private static readonly Guid KeptId = Guid.Parse("01a17eb2-f7fb-72e4-ac3a-f9ef33bd40ca");

    private static readonly Guid DroppedId = Guid.CreateVersion7();

    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [PostgresFact]
    public async Task Merge_KeepsEverySetAndMovesEveryReference_WhenAUserHasBothExercises()
    {
        // Arrange
        var email = $"{Guid.NewGuid():N}@example.com";
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", null, WeightUnit.Kilograms));
        using var client = _factory.CreateBearerClient(accessToken);
        var userId = (await client.GetFromJsonAsync<UserProfileDto>("/api/users/me"))!.Id;
        var workoutId = await CreateWorkoutAsync(client, KeptId);
        var onlyOldWorkoutId = await CreateWorkoutAsync(client, KeptId);
        var sessionId = (await (await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId))).Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
        (await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{KeptId}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(10, 40m)]))).EnsureSuccessStatusCode();
        var beforeJson = "[{\"ExerciseId\":\"" + DroppedId + "\"}]";
        var afterJson = "[{\"ExerciseId\":\"" + DroppedId + "\"},{\"ExerciseId\":\"" + KeptId + "\"}]";
        await using var connection = new NpgsqlConnection(GymRatApiFactory.PostgresConnection);
        await connection.OpenAsync();
        await ExecuteAsync(connection, $"""
            CREATE TEMP TABLE "CopyCards" AS SELECT * FROM "ExerciseCards" WHERE "Id" = '{KeptId}';
            UPDATE "CopyCards" SET "Id" = '{DroppedId}', "Name" = 'Triceps Pushdowns';
            INSERT INTO "ExerciseCards" SELECT * FROM "CopyCards";
            CREATE TEMP TABLE "CopyEntries" AS SELECT * FROM "WorkoutExercises" WHERE "WorkoutId" = '{workoutId}' AND "ExerciseId" = '{KeptId}';
            UPDATE "CopyEntries" SET "Id" = uuid_generate_v7(), "ExerciseId" = '{DroppedId}', "Position" = "Position" + 1, "TargetSets" = 5, "WeightStepChosenAt" = now();
            INSERT INTO "WorkoutExercises" SELECT * FROM "CopyEntries";
            UPDATE "WorkoutExercises" SET "ExerciseId" = '{DroppedId}' WHERE "WorkoutId" = '{onlyOldWorkoutId}';
            CREATE TEMP TABLE "CopySets" AS SELECT kept.* FROM "SessionSets" kept CROSS JOIN generate_series(1, 3) WHERE kept."SessionId" = '{sessionId}' AND kept."ExerciseId" = '{KeptId}';
            UPDATE "CopySets" SET "Id" = uuid_generate_v7(), "ExerciseId" = '{DroppedId}';
            UPDATE "CopySets" copied SET "SetNumber" = numbered.n FROM (SELECT ctid AS row_id, row_number() OVER () AS n FROM "CopySets") numbered WHERE copied.ctid = numbered.row_id;
            INSERT INTO "SessionSets" SELECT * FROM "CopySets";
            INSERT INTO "SessionJointAches" ("Id", "UserId", "SessionId", "ExerciseId", "RecordedAt")
            VALUES (uuid_generate_v7(), '{userId}', '{sessionId}', '{KeptId}', now()), (uuid_generate_v7(), '{userId}', '{sessionId}', '{DroppedId}', now());
            INSERT INTO "Deloads" ("Id", "UserId", "ExerciseId", "Status", "Trigger", "CreatedAt", "AvailableFrom")
            VALUES (uuid_generate_v7(), '{userId}', '{KeptId}', 0, 0, now(), now()), (uuid_generate_v7(), '{userId}', '{DroppedId}', 0, 0, now(), now());
            INSERT INTO "CoachSuggestions" ("Id", "UserId", "WorkoutId", "Kind", "ExerciseId", "NewExerciseId", "BeforeTargetSets", "BeforeRepsMin", "BeforeRepsMax", "BeforeWeightStepKg", "Rationale", "Status", "CreatedAt", "BeforeExercises", "AfterExercises")
            VALUES (uuid_generate_v7(), '{userId}', '{workoutId}', 3, '{DroppedId}', '{DroppedId}', 3, 8, 12, 2.5, 'x', 0, now(), '{beforeJson}', '{afterJson}');
            """);

        // Act
        await ExecuteAsync(connection, ReadChangeSetSql());

        // Assert
        Assert.Equal(0L, await ScalarAsync(connection, $"""SELECT COUNT(*) FROM "ExerciseCards" WHERE "Id" = '{DroppedId}'"""));
        Assert.Equal(1L, await ScalarAsync(connection, $"""SELECT COUNT(*) FROM "ExerciseCards" WHERE "Id" = '{KeptId}'"""));
        Assert.Equal("1,2,3,4", await TextAsync(connection, $"""SELECT string_agg("SetNumber"::text, ',' ORDER BY "SetNumber") FROM "SessionSets" WHERE "SessionId" = '{sessionId}' AND "ExerciseId" = '{KeptId}'"""));
        Assert.Equal(0L, await ScalarAsync(connection, $"""SELECT COUNT(*) FROM "SessionSets" WHERE "ExerciseId" = '{DroppedId}'"""));
        Assert.Equal("1", await TextAsync(connection, $"""SELECT string_agg("Position"::text, ',' ORDER BY "Position") FROM "WorkoutExercises" WHERE "WorkoutId" = '{workoutId}'"""));
        Assert.Equal("5", await TextAsync(connection, $"""SELECT "TargetSets"::text FROM "WorkoutExercises" WHERE "WorkoutId" = '{workoutId}'"""));
        Assert.Equal(KeptId.ToString(), await TextAsync(connection, $"""SELECT "ExerciseId"::text FROM "WorkoutExercises" WHERE "WorkoutId" = '{onlyOldWorkoutId}'"""));
        Assert.Equal(1L, await ScalarAsync(connection, $"""SELECT COUNT(*) FROM "SessionJointAches" WHERE "SessionId" = '{sessionId}' AND "ExerciseId" = '{KeptId}'"""));
        Assert.Equal(1L, await ScalarAsync(connection, $"""SELECT COUNT(*) FROM "Deloads" WHERE "UserId" = '{userId}' AND "ExerciseId" = '{KeptId}'"""));
        Assert.Equal(0L, await ScalarAsync(connection, $"""SELECT COUNT(*) FROM "CoachSuggestions" WHERE "UserId" = '{userId}' AND ("ExerciseId" = '{DroppedId}' OR "NewExerciseId" = '{DroppedId}' OR "BeforeExercises" LIKE '%{DroppedId}%' OR "AfterExercises" LIKE '%{DroppedId}%')"""));
        Assert.Equal(1L, await ScalarAsync(connection, $"""SELECT COUNT(*) FROM "CoachSuggestions" WHERE "UserId" = '{userId}' AND "NewExerciseId" = '{KeptId}' AND "BeforeExercises" LIKE '%{KeptId}%'"""));
        Assert.Equal(1L, await ScalarAsync(connection, $"""SELECT jsonb_array_length("AfterExercises"::jsonb) FROM "CoachSuggestions" WHERE "UserId" = '{userId}'"""));
    }

    [PostgresFact]
    public async Task Merge_StopsWithAnError_WhenOnlyTheDuplicateExists()
    {
        // Arrange
        await using var connection = new NpgsqlConnection(GymRatApiFactory.PostgresConnection);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecuteAsync(connection, $"""
            UPDATE "ExerciseCards" SET "Name" = 'Tricep Pushdown Renamed' WHERE "Id" = '{KeptId}';
            CREATE TEMP TABLE "CopyCards" ON COMMIT DROP AS SELECT * FROM "ExerciseCards" WHERE "Id" = '{KeptId}';
            UPDATE "CopyCards" SET "Id" = uuid_generate_v7(), "Name" = 'Triceps Pushdowns';
            INSERT INTO "ExerciseCards" SELECT * FROM "CopyCards";
            """);

        // Act
        var merge = () => ExecuteAsync(connection, ReadChangeSetSql());

        // Assert
        var exception = await Assert.ThrowsAsync<PostgresException>(merge);
        Assert.Contains("cannot be merged", exception.MessageText);
        await transaction.RollbackAsync();
    }

    [PostgresFact]
    public async Task Merge_DoesNothing_WhenTheDuplicateIsAlreadyGone()
    {
        // Arrange
        await using var connection = new NpgsqlConnection(GymRatApiFactory.PostgresConnection);
        await connection.OpenAsync();
        var before = await ScalarAsync(connection, """SELECT COUNT(*) FROM "ExerciseCards" WHERE "OwnerId" IS NULL""");

        // Act
        await ExecuteAsync(connection, ReadChangeSetSql());

        // Assert
        Assert.Equal(before, await ScalarAsync(connection, """SELECT COUNT(*) FROM "ExerciseCards" WHERE "OwnerId" IS NULL"""));
    }

    private static string ReadChangeSetSql()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "infra")))
        {
            directory = directory.Parent;
        }

        var path = Path.Combine(directory!.FullName, "database", "changelog", "changes", "032-4-merge-pushdowns.xml");
        XNamespace ns = "http://www.liquibase.org/xml/ns/dbchangelog";

        return XDocument.Load(path).Descendants(ns + "changeSet").Single().Element(ns + "sql")!.Value;
    }

    private static async Task CreateWorkoutEntryAsync(HttpClient client, Guid workoutId, Guid exerciseId)
    {
        var replaced = await client.PutAsJsonAsync(
            $"/api/workouts/{workoutId}/exercises",
            new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(exerciseId, 3)]));
        replaced.EnsureSuccessStatusCode();
    }

    private static async Task<Guid> CreateWorkoutAsync(HttpClient client, Guid exerciseId)
    {
        var created = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var workoutId = (await created.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        await CreateWorkoutEntryAsync(client, workoutId, exerciseId);

        return workoutId;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ScalarAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);

        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private static async Task<string?> TextAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);

        return (string?)await command.ExecuteScalarAsync();
    }
}
