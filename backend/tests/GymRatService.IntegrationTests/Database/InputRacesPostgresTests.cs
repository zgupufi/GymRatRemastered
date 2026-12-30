using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.DTOs.Split;
using GymRatService.Common.Enums;
using Npgsql;

namespace GymRatService.IntegrationTests.Database;

[Trait("Category", "Postgres")]
[Collection("Postgres")]
public sealed class InputRacesPostgresTests : IDisposable
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(8);

    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [PostgresFact]
    public async Task ZeroCharacter_ReturnsBadRequest()
    {
        var client = await CreateClientAsync();

        var name = await client.PostAsJsonAsync("/api/exercises", new { name = "Row\u0000", mainMuscle = "Back", equipment = "Cable" });
        var search = await client.GetAsync("/api/exercises?search.term=%00");
        var login = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest("a\u0000@example.com", "password123"));

        Assert.Equal(HttpStatusCode.BadRequest, name.StatusCode);
        Assert.NotEqual(HttpStatusCode.InternalServerError, search.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
    }

    [PostgresFact]
    public async Task AssignSplitDay_Succeeds_WhenTwoFirstAssignmentsOverlap()
    {
        var client = await CreateClientAsync();
        var created = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var workoutId = (await created.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        await using var connection = new NpgsqlConnection(GymRatApiFactory.PostgresConnection);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var lockCommand = new NpgsqlCommand("""LOCK TABLE "SplitDays" IN SHARE ROW EXCLUSIVE MODE""", connection, transaction))
        {
            await lockCommand.ExecuteNonQueryAsync();
        }

        var first = client.PutAsJsonAsync("/api/split/3", new AssignSplitDayRequest(workoutId));
        var second = client.PutAsJsonAsync("/api/split/3", new AssignSplitDayRequest(workoutId));
        await WaitUntilWaitingAsync(2, first, second);
        await transaction.CommitAsync();
        var responses = await Task.WhenAll(first, second);

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));
    }

    private async Task<HttpClient> CreateClientAsync()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", null, WeightUnit.Kilograms));

        return _factory.CreateBearerClient(accessToken);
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
                WHERE datname = current_database() AND wait_event_type = 'Lock' AND query LIKE '%"SplitDays"%'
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
}
