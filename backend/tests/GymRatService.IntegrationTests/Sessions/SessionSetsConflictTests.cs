using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace GymRatService.IntegrationTests.Sessions;

public sealed class SessionSetsConflictTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task SaveSets_StoresTheSets_WhenPreviousSetsEqualTheStoredList()
    {
        var (client, sessionId, bench, _) = await ArrangeAsync();
        await SaveAsync(client, sessionId, bench.Id, [new(8, 60, 2)], null);

        var response = await SaveAsync(client, sessionId, bench.Id, [new(8, 60, 2), new(8, 60, 1)], [new(8, 60, 2)]);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(2, (await StoredSetsAsync(sessionId, bench.Id)).Count);
    }

    [Fact]
    public async Task SaveSets_StoresTheSets_WhenPreviousSetsAreLeftOut()
    {
        var (client, sessionId, bench, _) = await ArrangeAsync();
        await SaveAsync(client, sessionId, bench.Id, [new(8, 60, 2)], null);

        var response = await SaveAsync(client, sessionId, bench.Id, [new(10, 62.5m)], null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var stored = Assert.Single(await StoredSetsAsync(sessionId, bench.Id));
        Assert.Equal((10, 62.5m), (stored.Reps, stored.WeightKg));
    }

    [Fact]
    public async Task SaveSets_ReturnsSetsChangedAndStoresNothing_WhenPreviousSetsAreNotTheStoredList()
    {
        var (client, sessionId, bench, _) = await ArrangeAsync();
        await SaveAsync(client, sessionId, bench.Id, [new(8, 60, 2), new(8, 60, 1), new(7, 60, 0)], null);

        var response = await SaveAsync(client, sessionId, bench.Id, [new(8, 60, 2), new(5, 60, 0)], [new(8, 60, 2)]);

        await AssertBadRequestAsync(response, ErrorCodes.SetsChanged);
        Assert.Equal(3, (await StoredSetsAsync(sessionId, bench.Id)).Count);
    }

    [Fact]
    public async Task SaveSets_ReturnsNoContent_WhenTheStoredListAlreadyEqualsTheNewOne()
    {
        var (client, sessionId, bench, _) = await ArrangeAsync();
        await SaveAsync(client, sessionId, bench.Id, [new(8, 60, 2), new(8, 60, 1)], null);

        var response = await SaveAsync(client, sessionId, bench.Id, [new(8, 60, 2), new(8, 60, 1)], [new(8, 60, 2)]);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(2, (await StoredSetsAsync(sessionId, bench.Id)).Count);
    }

    [Fact]
    public async Task SaveSets_ComparesWeightsByValue_WhenTheStoredWeightHasFewerDecimals()
    {
        var (client, sessionId, bench, _) = await ArrangeAsync();
        await SaveAsync(client, sessionId, bench.Id, [new(8, 60)], null);

        var response = await SaveAsync(client, sessionId, bench.Id, [new(8, 60), new(8, 62.5m)], [new(8, 60.00m)]);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(2, (await StoredSetsAsync(sessionId, bench.Id)).Count);
    }

    [Fact]
    public async Task SaveSets_TreatsAMissingEffortAndNullAsEqual()
    {
        var (client, sessionId, bench, _) = await ArrangeAsync();
        await SaveAsync(client, sessionId, bench.Id, [new(8, 60)], null);

        var response = await SaveAsync(client, sessionId, bench.Id, [new(8, 60, 1)], [new(8, 60, null)]);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task SaveSets_ReturnsSetsChanged_WhenAnEmptyPreviousListMeetsStoredSets()
    {
        var (client, sessionId, bench, _) = await ArrangeAsync();
        await SaveAsync(client, sessionId, bench.Id, [new(8, 60)], null);

        var empty = await SaveAsync(client, sessionId, bench.Id, [new(8, 60), new(6, 60)], []);

        await AssertBadRequestAsync(empty, ErrorCodes.SetsChanged);
    }

    [Fact]
    public async Task SaveSets_StoresTheFirstSets_WhenAnEmptyPreviousListMeetsNothingStored()
    {
        var (client, sessionId, bench, _) = await ArrangeAsync();

        var response = await SaveAsync(client, sessionId, bench.Id, [new(8, 60)], []);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Single(await StoredSetsAsync(sessionId, bench.Id));
    }

    [Fact]
    public async Task SaveSets_RefusesMoreThanFiftyPreviousSets()
    {
        var (client, sessionId, bench, _) = await ArrangeAsync();

        var response = await SaveAsync(client, sessionId, bench.Id, [new(8, 60)], [.. Enumerable.Repeat(new SessionSetRequest(8, 60), 51)]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetSession_ListsExercisesInTheOrderTheyWereFirstLogged()
    {
        var (client, sessionId, bench, squat) = await ArrangeAsync();
        await SaveAsync(client, sessionId, bench.Id, [new(8, 60)], null);
        await SaveAsync(client, sessionId, squat.Id, [new(5, 100)], null);
        await SaveAsync(client, sessionId, bench.Id, [new(8, 60), new(7, 60)], null);
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();

        var detail = await client.GetFromJsonAsync<SessionDetailDto>($"/api/sessions/{sessionId}");

        Assert.Equal([bench.Id, squat.Id], detail!.Exercises.Select(exercise => exercise.ExerciseId));
    }

    [Fact]
    public async Task SaveSets_KeepsTheStoredIds_WhenTheSaveChangesNothing()
    {
        var (client, sessionId, bench, _) = await ArrangeAsync();
        await SaveAsync(client, sessionId, bench.Id, [new(8, 60, 2), new(8, 60, 1)], null);
        var before = (await StoredSetsAsync(sessionId, bench.Id)).Select(set => set.Id).ToList();

        await SaveAsync(client, sessionId, bench.Id, [new(8, 60, 2), new(8, 60, 1)], null);
        await SaveAsync(client, sessionId, bench.Id, [new(8, 60, 2), new(9, 60, 1)], null);

        var after = (await StoredSetsAsync(sessionId, bench.Id)).Select(set => set.Id).ToList();
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task SaveSets_RemovesTheLeftoverSets_WhenTheListGetsShorter()
    {
        var (client, sessionId, bench, _) = await ArrangeAsync();
        await SaveAsync(client, sessionId, bench.Id, [new(8, 60), new(8, 60), new(8, 60)], null);

        await SaveAsync(client, sessionId, bench.Id, [new(8, 60)], null);

        Assert.Equal([1], (await StoredSetsAsync(sessionId, bench.Id)).Select(set => set.SetNumber));
    }

    [Fact]
    public async Task SaveSets_StoresNothing_WhenTheStepAfterTheSaveFails()
    {
        var (client, sessionId, bench, _) = await ArrangeAsync();
        await SaveAsync(client, sessionId, bench.Id, [new(8, 60)], null);
        var userId = await UserOfAsync(sessionId);

        using var scope = _factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<ISessionsRepository>();
        var replacement = new List<SessionSet>
        {
            new() { SessionId = sessionId, ExerciseId = bench.Id, SetNumber = 1, Reps = 12, WeightKg = 70 },
            new() { SessionId = sessionId, ExerciseId = bench.Id, SetNumber = 2, Reps = 12, WeightKg = 70 },
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.SaveSetsAsync(
            userId, sessionId, bench.Id, replacement, null, _ => throw new InvalidOperationException("deload step failed"), CancellationToken.None));

        var stored = Assert.Single(await StoredSetsAsync(sessionId, bench.Id));
        Assert.Equal((8, 60m), (stored.Reps, stored.WeightKg));
    }

    [Fact]
    public async Task SaveSets_KeepsTheNewestCopy_WhenASetNumberIsStoredTwice()
    {
        var (client, sessionId, bench, _) = await ArrangeAsync();
        await SaveAsync(client, sessionId, bench.Id, [new(8, 60)], null);
        await _factory.SeedAsync(context =>
        {
            context.Database.ExecuteSqlRaw("DROP INDEX UX_SessionSets_SessionId_ExerciseId_SetNumber");
            context.SessionSets.Add(new SessionSet
            {
                SessionId = sessionId,
                ExerciseId = bench.Id,
                SetNumber = 1,
                Reps = 5,
                WeightKg = 50,
            });
        });

        var response = await SaveAsync(client, sessionId, bench.Id, [new(9, 62.5m)], null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var stored = Assert.Single(await StoredSetsAsync(sessionId, bench.Id));
        Assert.Equal((9, 62.5m), (stored.Reps, stored.WeightKg));
    }

    private static Task<HttpResponseMessage> SaveAsync(
        HttpClient client, Guid sessionId, Guid exerciseId, SessionSetRequest[] sets, SessionSetRequest[]? previousSets) =>
        client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{exerciseId}/sets",
            new SaveExerciseSetsRequest(sets, null, previousSets));

    private static async Task AssertBadRequestAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(code, error?.Code);
    }

    private async Task<Guid> UserOfAsync(Guid sessionId)
    {
        var userId = Guid.Empty;
        await _factory.SeedAsync(context => userId = context.WorkoutSessions.Single(session => session.Id == sessionId).UserId);

        return userId;
    }

    private async Task<List<SessionSet>> StoredSetsAsync(Guid sessionId, Guid exerciseId)
    {
        var sets = new List<SessionSet>();
        await _factory.SeedAsync(context => sets = [.. context.SessionSets
            .Where(set => set.SessionId == sessionId && set.ExerciseId == exerciseId)
            .OrderBy(set => set.SetNumber)
            .ToList()]);

        return sets;
    }

    private async Task<(HttpClient Client, Guid SessionId, ExerciseCard Bench, ExerciseCard Squat)> ArrangeAsync()
    {
        var bench = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest };
        var squat = new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs };
        await _factory.SeedAsync(context => context.Exercises.AddRange(bench, squat));
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest("ana@example.com", "password123", "Ana", null, WeightUnit.Kilograms));
        var client = _factory.CreateBearerClient(accessToken);
        var workout = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var workoutId = (await workout.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;

        return (client, sessionId, bench, squat);
    }
}
