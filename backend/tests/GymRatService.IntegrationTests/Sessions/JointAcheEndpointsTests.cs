using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Export;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.DTOs.Users;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;

namespace GymRatService.IntegrationTests.Sessions;

public sealed class JointAcheEndpointsTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task SaveJointAches_ReturnsUnauthorized_WhenTheCallerIsNotAuthenticated()
    {
        // Arrange
        await _factory.SeedAsync(_ => { });

        // Act
        var response = await _factory.CreateClient().PutAsJsonAsync(
            $"/api/sessions/{Guid.CreateVersion7()}/joint-aches", new SaveJointAchesRequest([]));

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SaveJointAches_StoresTheFlags_ShowsThemOnThePendingRatingAndClearsThemWithAnEmptyList()
    {
        // Arrange
        var (client, workoutId, bench, squat) = await ArrangeAsync("ana@example.com");
        var sessionId = await CompleteSessionAsync(client, workoutId, bench, squat);
        _factory.Time.Advance(TimeSpan.FromMinutes(1));

        // Act
        var before = await GetPendingAsync(client);
        var saved = await client.PutAsJsonAsync($"/api/sessions/{sessionId}/joint-aches", new SaveJointAchesRequest([squat, squat]));
        var flagged = await GetPendingAsync(client);
        var exported = (await GetExportAsync(client)).Sessions.Single();
        var cleared = await client.PutAsJsonAsync($"/api/sessions/{sessionId}/joint-aches", new SaveJointAchesRequest([]));
        var after = await GetPendingAsync(client);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, cleared.StatusCode);
        Assert.Equal(["Bench Press", "Back Squat"], before.Exercises.Select(exercise => exercise.Name).Order().Reverse());
        Assert.All(before.Exercises, exercise => Assert.False(exercise.HasJointAche));
        Assert.Equal([squat], flagged.Exercises.Where(exercise => exercise.HasJointAche).Select(exercise => exercise.ExerciseId));
        var exportedAche = Assert.Single(exported.JointAches);
        Assert.Equal((squat, "Back Squat"), (exportedAche.ExerciseId, exportedAche.ExerciseName));
        Assert.All(after.Exercises, exercise => Assert.False(exercise.HasJointAche));
    }

    [Fact]
    public async Task SaveJointAches_RejectsInvalidRequests()
    {
        // Arrange
        var (client, workoutId, bench, squat) = await ArrangeAsync("ana@example.com");
        var stranger = await CreateClientAsync("bob@example.com");
        var finished = await CompleteSessionAsync(client, workoutId, bench, squat);
        var open = await StartSessionAsync(client, workoutId);

        // Act
        var notInSession = await client.PutAsJsonAsync($"/api/sessions/{finished}/joint-aches", new SaveJointAchesRequest([Guid.CreateVersion7()]));
        var foreign = await stranger.PutAsJsonAsync($"/api/sessions/{finished}/joint-aches", new SaveJointAchesRequest([squat]));
        var missing = await client.PutAsJsonAsync($"/api/sessions/{Guid.CreateVersion7()}/joint-aches", new SaveJointAchesRequest([]));
        var notFinished = await client.PutAsJsonAsync($"/api/sessions/{open}/joint-aches", new SaveJointAchesRequest([]));
        var noList = await client.PutAsJsonAsync($"/api/sessions/{finished}/joint-aches", new SaveJointAchesRequest(null));
        var emptyId = await client.PutAsJsonAsync($"/api/sessions/{finished}/joint-aches", new SaveJointAchesRequest([Guid.Empty]));
        _factory.Time.Advance(TimeSpan.FromHours(49));
        var late = await client.PutAsJsonAsync($"/api/sessions/{finished}/joint-aches", new SaveJointAchesRequest([squat]));

        // Assert
        await AssertBadRequestAsync(notInSession, ErrorCodes.SessionExerciseNotFound);
        await AssertBadRequestAsync(foreign, ErrorCodes.SessionNotFound);
        await AssertBadRequestAsync(missing, ErrorCodes.SessionNotFound);
        await AssertBadRequestAsync(notFinished, ErrorCodes.SessionNotFinished);
        await AssertBadRequestAsync(noList, ErrorCodes.InvalidRequest);
        await AssertBadRequestAsync(emptyId, ErrorCodes.InvalidRequest);
        await AssertBadRequestAsync(late, ErrorCodes.SessionRatingWindowClosed);
    }

    [Fact]
    public async Task GetTargets_OffersADeload_WhenTheAcheWasFlaggedInTwoOfTheLastThreeSessions_EvenWhileProgressing()
    {
        // Arrange
        var (client, workoutId, bench, squat) = await ArrangeAsync("ana@example.com");
        var first = await CompleteSessionAsync(client, workoutId, bench, squat);

        // Act
        var none = await GetSquatTargetAsync(client, workoutId, squat);
        await FlagAsync(client, first, squat);
        var one = await GetSquatTargetAsync(client, workoutId, squat);
        var second = await CompleteSessionAsync(client, workoutId, bench, squat);
        var third = await CompleteSessionAsync(client, workoutId, bench, squat);
        await FlagAsync(client, third, squat);
        var two = await GetSquatTargetAsync(client, workoutId, squat);
        await FlagAsync(client, third, bench);
        var benchTarget = await GetTargetAsync(client, workoutId, bench);

        // Assert
        Assert.Null(none.DeloadOffer);
        Assert.Null(one.DeloadOffer);
        Assert.Equal(DeloadTrigger.JointAche, two.DeloadOffer?.Trigger);
        Assert.Equal(ProgressionReason.Hold, two.Reason);
        Assert.Contains(TargetModifier.JointAcheHeldWeight, two.Modifiers);
        Assert.Null(benchTarget.DeloadOffer);
        Assert.NotEqual(Guid.Empty, second);
    }

    [Fact]
    public async Task GetTargets_DoesNotOfferOrHold_WhenOnlyOneOfThreeSessionsWasFlagged()
    {
        // Arrange
        var (client, workoutId, bench, squat) = await ArrangeAsync("ana@example.com");
        await CompleteSessionAsync(client, workoutId, bench, squat);
        var flagged = await CompleteSessionAsync(client, workoutId, bench, squat);
        await FlagAsync(client, flagged, squat);
        await CompleteSessionAsync(client, workoutId, bench, squat);
        _factory.Time.Advance(TimeSpan.FromMinutes(1));

        // Act
        var target = await GetSquatTargetAsync(client, workoutId, squat);

        // Assert
        Assert.Null(target.DeloadOffer);
        Assert.Equal(ProgressionReason.IncreaseWeight, target.Reason);
        Assert.DoesNotContain(TargetModifier.JointAcheHeldWeight, target.Modifiers ?? []);
    }

    [Fact]
    public async Task GetTargets_SendsNoHeavierRule_WhileAnAcheHoldsTheWeight()
    {
        // Arrange
        var (client, workoutId, bench, squat) = await ArrangeAsync("ana@example.com");
        var first = await CompleteSessionAsync(client, workoutId, bench, squat);
        var normal = await GetSquatTargetAsync(client, workoutId, squat);
        await FlagAsync(client, first, squat);
        await FlagAsync(client, await CompleteSessionAsync(client, workoutId, bench, squat), squat);
        _factory.Time.Advance(TimeSpan.FromMinutes(1));
        (await client.PostAsJsonAsync("/api/deloads/decline", new GymRatService.Common.DTOs.Deloads.DeloadOfferRequest(workoutId, squat))).EnsureSuccessStatusCode();

        // Act
        var held = await GetSquatTargetAsync(client, workoutId, squat);

        // Assert
        Assert.Contains(normal.SetAdjustment!.Triggers, trigger => trigger.HeavierFromReps is not null);
        Assert.Null(held.DeloadOffer);
        Assert.Contains(TargetModifier.JointAcheHeldWeight, held.Modifiers!);
        Assert.All(held.SetAdjustment!.Triggers, trigger => Assert.Null(trigger.HeavierFromReps));
    }

    [Fact]
    public async Task GetTargets_DoesNotCountAFlagThatFellOutOfTheLastThreeSessions()
    {
        // Arrange
        var (client, workoutId, bench, squat) = await ArrangeAsync("ana@example.com");
        var first = await CompleteSessionAsync(client, workoutId, bench, squat);
        await FlagAsync(client, first, squat);
        var second = await CompleteSessionAsync(client, workoutId, bench, squat);
        await FlagAsync(client, second, squat);
        await CompleteSessionAsync(client, workoutId, bench, squat);
        await CompleteSessionAsync(client, workoutId, bench, squat);
        _factory.Time.Advance(TimeSpan.FromMinutes(1));

        // Act
        var target = await GetSquatTargetAsync(client, workoutId, squat);

        // Assert
        Assert.Null(target.DeloadOffer);
    }

    [Fact]
    public async Task AcceptingTheJointAcheDeload_StoresTheTrigger_ThenHidesTheOfferUntilNewFlagsGather()
    {
        // Arrange
        var (client, workoutId, bench, squat) = await ArrangeAsync("ana@example.com");
        for (var index = 0; index < 2; index++)
        {
            await FlagAsync(client, await CompleteSessionAsync(client, workoutId, bench, squat), squat);
        }

        _factory.Time.Advance(TimeSpan.FromMinutes(1));

        // Act
        var offered = await GetSquatTargetAsync(client, workoutId, squat);
        var accepted = await client.PostAsJsonAsync("/api/deloads", new GymRatService.Common.DTOs.Deloads.DeloadOfferRequest(workoutId, squat));
        var running = await GetSquatTargetAsync(client, workoutId, squat);
        var export = await GetExportAsync(client);

        // Assert
        Assert.Equal(DeloadTrigger.JointAche, offered.DeloadOffer?.Trigger);
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        Assert.Null(running.DeloadOffer);
        Assert.Equal(ProgressionReason.Deload, running.Reason);
        Assert.Equal(DeloadTrigger.JointAche, Assert.Single(export.Deloads).Trigger);
    }

    [Fact]
    public async Task DeleteAccount_RemovesTheJointAcheFlagsOfTheUserOnly()
    {
        // Arrange
        var (client, workoutId, bench, squat) = await ArrangeAsync("ana@example.com");
        var sessionId = await CompleteSessionAsync(client, workoutId, bench, squat);
        await FlagAsync(client, sessionId, squat);
        var other = await CreateClientAsync("bob@example.com");
        var otherWorkout = await CreateWorkoutAsync(other, bench, squat);
        var otherSession = await CompleteSessionAsync(other, otherWorkout, bench, squat);
        await FlagAsync(other, otherSession, bench);

        // Act
        var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/users/me")
        {
            Content = JsonContent.Create(new DeleteAccountRequest("password123")),
        });
        var remaining = new List<Guid>();
        await _factory.SeedAsync(context => remaining.AddRange(context.SessionJointAches.Select(ache => ache.SessionId)));

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([otherSession], remaining);
    }

    private async Task<(HttpClient Client, Guid WorkoutId, Guid Bench, Guid Squat)> ArrangeAsync(string email)
    {
        var bench = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Equipment = Equipment.Barbell };
        var squat = new ExerciseCard { Name = "Back Squat", MainMuscle = MuscleGroup.Legs, Equipment = Equipment.Barbell };
        await _factory.SeedAsync(context => context.Exercises.AddRange(bench, squat));
        var client = await CreateClientAsync(email);

        return (client, await CreateWorkoutAsync(client, bench.Id, squat.Id), bench.Id, squat.Id);
    }

    private static async Task<Guid> CreateWorkoutAsync(HttpClient client, Guid bench, Guid squat)
    {
        var response = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Day"));
        var created = await response.Content.ReadFromJsonAsync<CreateWorkoutResponse>();
        var workoutId = created?.Id ?? throw new InvalidOperationException("Create workout did not return an id.");
        var replace = await client.PutAsJsonAsync(
            $"/api/workouts/{workoutId}/exercises",
            new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(bench, 3), new WorkoutExerciseRequest(squat, 3)]));
        replace.EnsureSuccessStatusCode();

        return workoutId;
    }

    private async Task<HttpClient> CreateClientAsync(string email)
    {
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", null, WeightUnit.Kilograms));

        return _factory.CreateBearerClient(accessToken);
    }

    private async Task<Guid> CompleteSessionAsync(HttpClient client, Guid workoutId, Guid bench, Guid squat)
    {
        var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())?.Id
            ?? throw new InvalidOperationException("Start session did not return an id.");
        SessionSetRequest[] sets = [new(12, 100, 2), new(12, 100, 2), new(12, 100, 2)];

        foreach (var exerciseId in new[] { bench, squat })
        {
            (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{exerciseId}/sets", new SaveExerciseSetsRequest(sets)))
                .EnsureSuccessStatusCode();
        }

        _factory.Time.Advance(TimeSpan.FromMinutes(45));
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();
        _factory.Time.Advance(TimeSpan.FromHours(24));

        return sessionId;
    }

    private static async Task<Guid> StartSessionAsync(HttpClient client, Guid workoutId)
    {
        var response = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));

        return (await response.Content.ReadFromJsonAsync<StartSessionResponse>())?.Id
            ?? throw new InvalidOperationException("Start session did not return an id.");
    }

    private static async Task FlagAsync(HttpClient client, Guid sessionId, Guid exerciseId)
    {
        var response = await client.PutAsJsonAsync($"/api/sessions/{sessionId}/joint-aches", new SaveJointAchesRequest([exerciseId]));

        response.EnsureSuccessStatusCode();
    }

    private static async Task<PendingRatingDto> GetPendingAsync(HttpClient client) =>
        await client.GetFromJsonAsync<PendingRatingDto>("/api/sessions/pending-rating")
            ?? throw new InvalidOperationException("Pending rating returned nothing.");

    private static async Task<UserExportDto> GetExportAsync(HttpClient client) =>
        await client.GetFromJsonAsync<UserExportDto>("/api/users/me/export")
            ?? throw new InvalidOperationException("Export returned nothing.");

    private static Task<ExerciseTargetDto> GetSquatTargetAsync(HttpClient client, Guid workoutId, Guid squat) =>
        GetTargetAsync(client, workoutId, squat);

    private static async Task<ExerciseTargetDto> GetTargetAsync(HttpClient client, Guid workoutId, Guid exerciseId)
    {
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        return targets!.Single(target => target.ExerciseId == exerciseId);
    }

    private static async Task AssertBadRequestAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(code, error?.Code);
    }
}
