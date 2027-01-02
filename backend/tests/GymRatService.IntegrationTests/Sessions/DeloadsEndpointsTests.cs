using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Deloads;
using GymRatService.Common.DTOs.Export;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

namespace GymRatService.IntegrationTests.Sessions;

public sealed class DeloadsEndpointsTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Deloads_ReturnUnauthorized_WhenTheCallerIsNotAuthenticated()
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateClient();
        var request = new DeloadOfferRequest(Guid.CreateVersion7(), Guid.CreateVersion7());

        // Act
        HttpResponseMessage[] responses =
        [
            await client.GetAsync("/api/deloads"),
            await client.PostAsJsonAsync("/api/deloads", request),
            await client.PostAsJsonAsync("/api/deloads/decline", request),
            await client.PostAsync($"/api/deloads/{Guid.CreateVersion7()}/end", null),
        ];

        // Assert
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode));
    }

    [Fact]
    public async Task GetTargets_OffersADeload_AfterTwoDeclinesAtHighEffort_WithoutChangingTheTarget()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");

        // Act
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal((100m, ProgressionReason.Stalled, 3), (target.WeightKg!.Value, target.Reason, target.Sets));
        Assert.Equal(new DeloadOfferDto(DeloadTrigger.RepeatedDeclines, 2, 90m, 6, 2, 3), target.DeloadOffer);
        Assert.Null(target.Deload);
        Assert.Equal(bench, target.ExerciseId);
    }

    [Fact]
    public async Task GetTargets_SendsNoHeavierRule_WhileADeloadIsOffered()
    {
        // Arrange
        var (client, workoutId, _) = await ArrangeDeclinesAsync("ana@example.com");

        // Act
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.NotNull(target.DeloadOffer);
        Assert.All(target.SetAdjustment!.Triggers, trigger => Assert.Null(trigger.HeavierFromReps));
    }

    [Fact]
    public async Task GetTargets_SendsNoHeavierRule_WhenADeloadStartsWithTheNextSession()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench, [new(9, 100, 1)]);
        await AcceptAsync(client, workoutId, bench);

        // Act
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.True(target.Deload!.StartsNextSession);
        Assert.All(target.SetAdjustment!.Triggers, trigger => Assert.Null(trigger.HeavierFromReps));
    }

    [Fact]
    public async Task GetTargets_OffersADeload_WhenTheStallOutlastsALighterWeek()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeWorkoutAsync("ana@example.com");
        for (var session = 0; session < 5; session++)
        {
            await CompleteSessionAsync(client, workoutId, bench, Sets(10, 2, 3));
        }

        _factory.Time.Advance(TimeSpan.FromDays(1));
        await CompleteSessionAsync(client, workoutId, bench, Sets(10, 2, 2), ProgressionReason.ReducedVolume);
        _factory.Time.Advance(TimeSpan.FromDays(8));
        var afterTheLighterSession = await GetSingleTargetAsync(client, workoutId);
        await CompleteSessionAsync(client, workoutId, bench, Sets(10, 2, 3), ProgressionReason.Stalled);

        // Act
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Null(afterTheLighterSession.DeloadOffer);
        Assert.Equal(new DeloadOfferDto(DeloadTrigger.StallAfterRelief, 2, 90m, 8, 2, 3), target.DeloadOffer);
    }

    [Fact]
    public async Task DeloadOfferAndAcceptedDeload_ForAPoundsUser_ServeWeightsWithAtMostTwoDecimals()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("lb@example.com", WeightUnit.Pounds, 61.23m);

        // Act
        var offered = await GetSingleTargetAsync(client, workoutId);
        (await client.PostAsJsonAsync("/api/deloads", new DeloadOfferRequest(workoutId, bench))).EnsureSuccessStatusCode();
        var accepted = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.NotNull(offered.DeloadOffer?.WeightKg);
        Assert.Equal(offered.DeloadOffer.WeightKg, Math.Round(offered.DeloadOffer.WeightKg.Value, 2));
        Assert.NotNull(accepted.WeightKg);
        Assert.Equal(accepted.WeightKg, Math.Round(accepted.WeightKg.Value, 2));
    }

    [Fact]
    public async Task AcceptedDeload_RunsForAWeekFromItsFirstSession_AndLeavesTheEstimateAndTheTrendAlone()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var before = await GetSingleTargetAsync(client, workoutId);

        // Act
        var accept = await client.PostAsJsonAsync("/api/deloads", new DeloadOfferRequest(workoutId, bench));
        var created = await accept.Content.ReadFromJsonAsync<CreateDeloadResponse>();
        var pending = await GetSingleTargetAsync(client, workoutId);
        _factory.Time.Advance(TimeSpan.FromDays(10));
        var started = _factory.Time.GetUtcNow();
        await CompleteSessionAsync(client, workoutId, bench, [new(6, 90, 3), new(6, 90, 3)], ProgressionReason.Deload);
        var running = await GetSingleTargetAsync(client, workoutId);
        _factory.Time.Advance(TimeSpan.FromDays(7));
        var afterwards = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal(HttpStatusCode.Created, accept.StatusCode);
        Assert.Equal($"/api/deloads/{created!.Id}", accept.Headers.Location?.ToString());
        Assert.Equal((90m, 6, ProgressionReason.Deload, 2, 3), (pending.WeightKg!.Value, pending.Reps, pending.Reason, pending.Sets, pending.PlannedSets!.Value));
        Assert.Equal(new DeloadTargetDto(created.Id, null, false, 2, 3), pending.Deload);
        Assert.Null(pending.DeloadOffer);
        Assert.Null(pending.ReliefEndsAt);
        Assert.All(pending.SetAdjustment!.Triggers, trigger => Assert.Null(trigger.HeavierFromReps));
        Assert.Equal(1, pending.SetAdjustment.EarlySetCount);
        Assert.Equal(6, pending.SetAdjustment.RepsMin);
        Assert.Equal((ProgressionReason.Deload, 100m), (running.Reason, running.LastWeightKg!.Value));
        Assert.InRange(running.ReliefEndsAt!.Value, started.AddDays(6.5), started.AddDays(6.5).AddMinutes(1));
        Assert.Equal(running.ReliefEndsAt, running.Deload!.EndsAt);
        Assert.Equal(before.LastReps, afterwards.LastReps);
        Assert.Equal((100m, ProgressionReason.AddRep, 3), (afterwards.WeightKg!.Value, afterwards.Reason, afterwards.Sets));
        Assert.Null(afterwards.Deload);
        Assert.Null(afterwards.DeloadOffer);
    }

    [Fact]
    public async Task AcceptedDeload_IncludesTheOpenSession_WhenTheExerciseHasNoSetsInItYet()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var sessionId = await StartSessionAsync(client, workoutId);

        // Act
        await AcceptAsync(client, workoutId, bench);
        var open = await GetSingleTargetAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();
        var next = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal((ProgressionReason.Deload, false), (open.Reason, open.Deload!.StartsNextSession));
        Assert.Equal((ProgressionReason.Deload, 100m), (next.Reason, next.LastWeightKg!.Value));
        Assert.NotNull(next.Deload!.EndsAt);
    }

    [Fact]
    public async Task AcceptedDeload_StartsWithTheNextSession_WhenTheOpenOneAlreadyHasSets()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench, [new(8, 100, 1)]);

        // Act
        await AcceptAsync(client, workoutId, bench);
        var open = await GetSingleTargetAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench, [new(8, 100, 1), new(7, 100, 1)]);
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();
        var next = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal((ProgressionReason.Stalled, 3, true), (open.Reason, open.Sets, open.Deload!.StartsNextSession));
        Assert.Null(open.Deload.RirMin);
        Assert.Equal((ProgressionReason.Deload, false), (next.Reason, next.Deload!.StartsNextSession));
        Assert.Null(next.Deload.EndsAt);
        Assert.Equal([8, 7], next.LastReps);
    }

    [Fact]
    public async Task AcceptedDeload_StillStartsWithTheNextSession_AfterTheOpenOnesSetsAreRemoved()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench, [new(8, 100, 1)]);
        await AcceptAsync(client, workoutId, bench);

        // Act
        await SaveSetsAsync(client, sessionId, bench, []);
        var emptied = await GetSingleTargetAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench, [new(7, 100, 1)]);
        var logged = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal((ProgressionReason.Stalled, 3, true), (emptied.Reason, emptied.Sets, emptied.Deload!.StartsNextSession));
        Assert.Equal((ProgressionReason.Stalled, true), (logged.Reason, logged.Deload!.StartsNextSession));
        Assert.Null(logged.Deload.EndsAt);
    }

    [Fact]
    public async Task AcceptedDeload_KeepsWaiting_WhenTheOnlySetIsRemovedAgain()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var id = await AcceptAsync(client, workoutId, bench);
        var sessionId = await StartSessionAsync(client, workoutId);

        // Act
        await SaveSetsAsync(client, sessionId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        await SaveSetsAsync(client, sessionId, bench, []);
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();
        _factory.Time.Advance(TimeSpan.FromDays(8));
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal(ProgressionReason.Deload, target.Reason);
        Assert.Equal(id, target.Deload!.Id);
        Assert.Null(target.Deload.EndsAt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EndDeload_OfAWindowWhoseSetsWereRemoved_CancelsItAndKeepsTheStallHistory(bool endsFirst)
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var id = await AcceptAsync(client, workoutId, bench);
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        if (!endsFirst)
        {
            await SaveSetsAsync(client, sessionId, bench, []);
        }

        // Act
        (await client.PostAsync($"/api/deloads/{id}/end", null)).EnsureSuccessStatusCode();
        if (endsFirst)
        {
            await SaveSetsAsync(client, sessionId, bench, []);
        }

        var target = await GetSingleTargetAsync(client, workoutId);
        var export = await client.GetFromJsonAsync<UserExportDto>("/api/users/me/export");

        // Assert
        Assert.Equal((ProgressionReason.Stalled, 3), (target.Reason, target.Sets));
        Assert.Null(target.DeloadOffer);
        var deload = Assert.Single(export!.Deloads);
        Assert.Equal((DeloadStatus.Cancelled, (DateTimeOffset?)null, (DateTimeOffset?)null), (deload.Status, deload.StartsAt, deload.EndsAt));
    }

    [Fact]
    public async Task DeletingTheOnlySessionOfADeload_LeavesItWaitingForTheNextOne()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var id = await AcceptAsync(client, workoutId, bench);
        var sessionId = await CompleteSessionAsync(client, workoutId, bench, [new(6, 90, 3)], ProgressionReason.Deload);

        // Act
        var delete = await client.DeleteAsync($"/api/sessions/{sessionId}");
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(ProgressionReason.Deload, target.Reason);
        Assert.Equal(id, target.Deload!.Id);
        Assert.Null(target.Deload.EndsAt);
    }

    [Fact]
    public async Task CorrectedSets_EmptyingAndRefillingTheExerciseOfADeload_ReleasesAndRestartsItsStart()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var id = await AcceptAsync(client, workoutId, bench);
        var squat = new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs };
        await _factory.SeedAsync(context => context.Exercises.Add(squat));
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        await SaveSetsAsync(client, sessionId, squat.Id, [new(5, 100, 2)]);
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();
        var path = $"/api/sessions/{sessionId}/exercises/{bench}/corrected-sets";

        // Act
        var emptied = await client.PutAsJsonAsync(path, new CorrectedSetsRequest([], [new(6, 90, 3)]));
        var waiting = await GetSingleTargetAsync(client, workoutId);
        var refilled = await client.PutAsJsonAsync(path, new CorrectedSetsRequest([new(6, 90, 3)], []));
        var started = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, emptied.StatusCode);
        Assert.Equal(id, waiting.Deload!.Id);
        Assert.Null(waiting.Deload.EndsAt);
        Assert.Equal(HttpStatusCode.NoContent, refilled.StatusCode);
        Assert.NotNull(started.Deload!.EndsAt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeletingTheFirstSessionOfADeload_MovesItsStartToTheNextOne(bool endsFirst)
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var id = await AcceptAsync(client, workoutId, bench);
        var first = await CompleteSessionAsync(client, workoutId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        _factory.Time.Advance(TimeSpan.FromDays(2));
        await CompleteSessionAsync(client, workoutId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        if (endsFirst)
        {
            (await client.PostAsync($"/api/deloads/{id}/end", null)).EnsureSuccessStatusCode();
        }

        var before = Assert.Single((await GetExportAsync(client)).Deloads);

        // Act
        (await client.DeleteAsync($"/api/sessions/{first}")).EnsureSuccessStatusCode();
        var export = await GetExportAsync(client);

        // Assert
        var deload = Assert.Single(export.Deloads);
        var remaining = export.Sessions.OrderBy(session => session.StartedAt).Last();
        Assert.Equal(remaining.StartedAt, deload.StartsAt);
        Assert.Equal(endsFirst ? before.EndsAt : remaining.StartedAt.AddDays(6.5), deload.EndsAt);
        Assert.Equal(before.Status, deload.Status);
    }

    [Fact]
    public async Task DeletingTheOnlySessionOfAnEndedDeload_CancelsIt()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var id = await AcceptAsync(client, workoutId, bench);
        var sessionId = await CompleteSessionAsync(client, workoutId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        (await client.PostAsync($"/api/deloads/{id}/end", null)).EnsureSuccessStatusCode();

        // Act
        (await client.DeleteAsync($"/api/sessions/{sessionId}")).EnsureSuccessStatusCode();

        // Assert
        var deload = Assert.Single((await GetExportAsync(client)).Deloads);
        Assert.Equal((DeloadStatus.Cancelled, (DateTimeOffset?)null, (DateTimeOffset?)null), (deload.Status, deload.StartsAt, deload.EndsAt));
    }

    [Fact]
    public async Task DeletingAnOldDeloadSession_ExpiresThatDeload_WhenAnotherOneIsAlreadyWaiting()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var first = await AcceptAsync(client, workoutId, bench);
        var sessionId = await CompleteSessionAsync(client, workoutId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        _factory.Time.Advance(TimeSpan.FromDays(8));
        foreach (var (reps, repsInReserve) in new[] { (10, 2), (10, 2), (10, 2), (9, 1), (8, 1) })
        {
            await CompleteSessionAsync(client, workoutId, bench, Sets(reps, repsInReserve, 3));
        }

        _factory.Time.Advance(TimeSpan.FromHours(1));
        var second = await AcceptAsync(client, workoutId, bench);

        // Act
        var delete = await client.DeleteAsync($"/api/sessions/{sessionId}");
        var export = await GetExportAsync(client);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(
            [(first, DeloadStatus.Expired), (second, DeloadStatus.Accepted)],
            export.Deloads.Select(deload => (deload.Id, deload.Status)));
        Assert.All(export.Deloads, deload => Assert.Null(deload.StartsAt));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeletingAnOldDeloadSession_DoesNotReviveItOverANewerDeload(bool endsTheNewerOne)
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var first = await AcceptAsync(client, workoutId, bench);
        var sessionId = await CompleteSessionAsync(client, workoutId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        _factory.Time.Advance(TimeSpan.FromDays(8));
        foreach (var (reps, repsInReserve) in new[] { (10, 2), (10, 2), (10, 2), (9, 1), (8, 1) })
        {
            await CompleteSessionAsync(client, workoutId, bench, Sets(reps, repsInReserve, 3));
        }

        _factory.Time.Advance(TimeSpan.FromHours(1));
        var second = await AcceptAsync(client, workoutId, bench);
        await CompleteSessionAsync(client, workoutId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        if (endsTheNewerOne)
        {
            (await client.PostAsync($"/api/deloads/{second}/end", null)).EnsureSuccessStatusCode();
        }

        // Act
        (await client.DeleteAsync($"/api/sessions/{sessionId}")).EnsureSuccessStatusCode();
        var export = await GetExportAsync(client);

        // Assert
        Assert.Equal(
            (DeloadStatus.Expired, (DateTimeOffset?)null),
            export.Deloads.Where(deload => deload.Id == first).Select(deload => (deload.Status, deload.StartsAt)).Single());
        Assert.NotNull(export.Deloads.Single(deload => deload.Id == second).StartsAt);
    }

    [Fact]
    public async Task DeletingTheSessionOfADeloadThatIsOver_ExpiresIt_WhenTrainingWentOnSince()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        await AcceptAsync(client, workoutId, bench);
        var sessionId = await CompleteSessionAsync(client, workoutId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        _factory.Time.Advance(TimeSpan.FromDays(8));
        await CompleteSessionAsync(client, workoutId, bench, Sets(10, 2, 3));

        // Act
        (await client.DeleteAsync($"/api/sessions/{sessionId}")).EnsureSuccessStatusCode();

        // Assert
        var deload = Assert.Single((await GetExportAsync(client)).Deloads);
        Assert.Equal((DeloadStatus.Expired, (DateTimeOffset?)null), (deload.Status, deload.StartsAt));
    }

    [Fact]
    public async Task DeletingTheFirstSessionOfADeload_KeepsItsEnd_WhenTrainingWentOnAfterIt()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        await AcceptAsync(client, workoutId, bench);
        var first = await CompleteSessionAsync(client, workoutId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        _factory.Time.Advance(TimeSpan.FromDays(6));
        await CompleteSessionAsync(client, workoutId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        _factory.Time.Advance(TimeSpan.FromDays(2));
        await CompleteSessionAsync(client, workoutId, bench, Sets(10, 2, 3));
        var before = Assert.Single((await GetExportAsync(client)).Deloads);

        // Act
        (await client.DeleteAsync($"/api/sessions/{first}")).EnsureSuccessStatusCode();

        // Assert
        var deload = Assert.Single((await GetExportAsync(client)).Deloads);
        Assert.Equal(before.EndsAt, deload.EndsAt);
        Assert.True(deload.StartsAt > before.StartsAt);
    }

    [Fact]
    public async Task EndDeload_BeforeItStarts_CancelsItAndKeepsTheOfferQuiet()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var id = await AcceptAsync(client, workoutId, bench);

        // Act
        var end = await client.PostAsync($"/api/deloads/{id}/end", null);
        var again = await client.PostAsync($"/api/deloads/{id}/end", null);
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, end.StatusCode);
        await AssertBadRequestAsync(again, ErrorCodes.DeloadNotActive);
        Assert.Equal((ProgressionReason.Stalled, 3), (target.Reason, target.Sets));
        Assert.Null(target.Deload);
        Assert.Null(target.DeloadOffer);
    }

    [Fact]
    public async Task EndDeload_WhileRunning_ReturnsNormalTargets_AndKeepsItsSessionsOutOfTheHistory()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var id = await AcceptAsync(client, workoutId, bench);
        _factory.Time.Advance(TimeSpan.FromDays(1));
        await CompleteSessionAsync(client, workoutId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        _factory.Time.Advance(TimeSpan.FromDays(1));

        // Act
        var end = await client.PostAsync($"/api/deloads/{id}/end", null);
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, end.StatusCode);
        Assert.Equal((100m, ProgressionReason.AddRep, 3), (target.WeightKg!.Value, target.Reason, target.Sets));
        Assert.Equal(100m, target.LastWeightKg);
        Assert.Null(target.Deload);
        await AssertBadRequestAsync(await client.PostAsync($"/api/deloads/{id}/end", null), ErrorCodes.DeloadNotActive);
    }

    [Theory]
    [InlineData(false, 90)]
    [InlineData(true, 100)]
    public async Task EndDeload_DuringASession_CountsThatSessionAsADeloadOnlyWhenItHasDeloadSets(bool logsFirst, int lastWeightKg)
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var id = await AcceptAsync(client, workoutId, bench);
        await CompleteSessionAsync(client, workoutId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        _factory.Time.Advance(TimeSpan.FromDays(1));
        var sessionId = await StartSessionAsync(client, workoutId);
        if (logsFirst)
        {
            await SaveSetsAsync(client, sessionId, bench, [new(6, 90, 3)], ProgressionReason.Deload);
        }

        _factory.Time.Advance(TimeSpan.FromMinutes(5));

        // Act
        (await client.PostAsync($"/api/deloads/{id}/end", null)).EnsureSuccessStatusCode();
        if (!logsFirst)
        {
            await SaveSetsAsync(client, sessionId, bench, [new(9, 90, 2)]);
        }

        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal(lastWeightKg, target.LastWeightKg);
    }

    [Fact]
    public async Task DeclineDeload_HidesTheOffer_UntilThreeWeeksAndThreeSessionsHavePassed()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");

        // Act
        var decline = await client.PostAsJsonAsync("/api/deloads/decline", new DeloadOfferRequest(workoutId, bench));
        var declined = await GetSingleTargetAsync(client, workoutId);
        var again = await client.PostAsJsonAsync("/api/deloads", new DeloadOfferRequest(workoutId, bench));
        _factory.Time.Advance(TimeSpan.FromDays(22));
        await CompleteSessionAsync(client, workoutId, bench, Sets(10, 2, 3));
        await CompleteSessionAsync(client, workoutId, bench, Sets(10, 2, 3));
        await CompleteSessionAsync(client, workoutId, bench, Sets(9, 1, 3));
        var early = await GetSingleTargetAsync(client, workoutId);
        await CompleteSessionAsync(client, workoutId, bench, Sets(8, 1, 3));
        var later = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal(HttpStatusCode.Created, decline.StatusCode);
        Assert.Null(declined.DeloadOffer);
        await AssertBadRequestAsync(again, ErrorCodes.DeloadNotOffered);
        Assert.Null(early.DeloadOffer);
        Assert.Equal(DeloadTrigger.RepeatedDeclines, later.DeloadOffer?.Trigger);
    }

    [Fact]
    public async Task AcceptDeload_RejectsMissingOffersForeignWorkoutsAndOtherExercises()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeWorkoutAsync("ana@example.com");
        var stranger = await CreateClientAsync("bob@example.com");

        // Act
        var notOffered = await client.PostAsJsonAsync("/api/deloads", new DeloadOfferRequest(workoutId, bench));
        var declineNotOffered = await client.PostAsJsonAsync("/api/deloads/decline", new DeloadOfferRequest(workoutId, bench));
        var otherExercise = await client.PostAsJsonAsync("/api/deloads", new DeloadOfferRequest(workoutId, Guid.CreateVersion7()));
        var foreign = await stranger.PostAsJsonAsync("/api/deloads", new DeloadOfferRequest(workoutId, bench));
        var foreignDecline = await stranger.PostAsJsonAsync("/api/deloads/decline", new DeloadOfferRequest(workoutId, bench));
        var empty = await client.PostAsJsonAsync("/api/deloads", new DeloadOfferRequest(Guid.Empty, Guid.Empty));

        // Assert
        await AssertBadRequestAsync(notOffered, ErrorCodes.DeloadNotOffered);
        await AssertBadRequestAsync(declineNotOffered, ErrorCodes.DeloadNotOffered);
        await AssertBadRequestAsync(otherExercise, ErrorCodes.WorkoutExerciseNotFound);
        await AssertBadRequestAsync(foreign, ErrorCodes.WorkoutNotFound);
        await AssertBadRequestAsync(foreignDecline, ErrorCodes.WorkoutNotFound);
        await AssertBadRequestAsync(empty, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task Deloads_AreOnlyVisibleToTheirOwner()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var stranger = await CreateClientAsync("bob@example.com");
        var id = await AcceptAsync(client, workoutId, bench);

        // Act
        var foreignEnd = await stranger.PostAsync($"/api/deloads/{id}/end", null);
        var missingEnd = await client.PostAsync($"/api/deloads/{Guid.CreateVersion7()}/end", null);
        var foreignList = await stranger.GetFromJsonAsync<PagedResult<DeloadDto>>("/api/deloads");
        var own = await client.GetFromJsonAsync<PagedResult<DeloadDto>>("/api/deloads");

        // Assert
        await AssertBadRequestAsync(foreignEnd, ErrorCodes.DeloadNotFound);
        await AssertBadRequestAsync(missingEnd, ErrorCodes.DeloadNotFound);
        Assert.Empty(foreignList!.Items);
        Assert.Equal(new DeloadDto(id, bench, "Bench Press", DeloadTrigger.RepeatedDeclines, null), Assert.Single(own!.Items));
    }

    [Fact]
    public async Task GetCurrentDeloads_SearchesByName_AndDropsEndedAndExpiredOnes()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var first = await AcceptAsync(client, workoutId, bench);

        // Act
        var found = await client.GetFromJsonAsync<PagedResult<DeloadDto>>("/api/deloads?search.term=bench&sort.direction=Descending");
        var missing = await client.GetFromJsonAsync<PagedResult<DeloadDto>>("/api/deloads?search.term=squat");
        var invalid = await client.GetAsync("/api/deloads?pagination.page=0");
        _factory.Time.Advance(TimeSpan.FromDays(29));
        var expired = await client.GetFromJsonAsync<PagedResult<DeloadDto>>("/api/deloads");
        var endExpired = await client.PostAsync($"/api/deloads/{first}/end", null);
        await CompleteSessionAsync(client, workoutId, bench, Sets(10, 2, 3));
        await CompleteSessionAsync(client, workoutId, bench, Sets(10, 2, 3));
        await CompleteSessionAsync(client, workoutId, bench, Sets(9, 1, 3));
        await CompleteSessionAsync(client, workoutId, bench, Sets(8, 1, 3));
        var second = await AcceptAsync(client, workoutId, bench);
        var renewed = await client.GetFromJsonAsync<PagedResult<DeloadDto>>("/api/deloads");
        var export = await client.GetFromJsonAsync<UserExportDto>("/api/users/me/export");

        // Assert
        Assert.Equal(first, Assert.Single(found!.Items).Id);
        Assert.Empty(missing!.Items);
        await AssertBadRequestAsync(invalid, ErrorCodes.InvalidRequest);
        Assert.Empty(expired!.Items);
        await AssertBadRequestAsync(endExpired, ErrorCodes.DeloadNotActive);
        Assert.Equal(second, Assert.Single(renewed!.Items).Id);
        Assert.Equal(
            [(first, DeloadStatus.Expired), (second, DeloadStatus.Accepted)],
            export!.Deloads.Select(deload => (deload.Id, deload.Status)));
        Assert.All(export.Deloads, deload => Assert.Equal("Bench Press", deload.ExerciseName));
    }

    [Fact]
    public async Task GetCurrentDeloads_LeavesOutAWaitingDeload_WhenTheExerciseIsInNoWorkout_AndShowsItAgainWhenItComesBack()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var squat = new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs, Equipment = Equipment.Barbell };
        await _factory.SeedAsync(context => context.Exercises.Add(squat));
        var id = await AcceptAsync(client, workoutId, bench);

        // Act
        (await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(squat.Id, 3)]))).EnsureSuccessStatusCode();
        var removed = await client.GetFromJsonAsync<PagedResult<DeloadDto>>("/api/deloads");
        (await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(bench, 3)]))).EnsureSuccessStatusCode();
        var back = await client.GetFromJsonAsync<PagedResult<DeloadDto>>("/api/deloads");

        // Assert
        Assert.Empty(removed!.Items);
        Assert.Equal(id, Assert.Single(back!.Items).Id);
    }

    [Fact]
    public async Task GetCurrentDeloads_StillListsARunningDeload_WhenTheExerciseIsInNoWorkout()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var squat = new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs, Equipment = Equipment.Barbell };
        await _factory.SeedAsync(context => context.Exercises.Add(squat));
        var id = await AcceptAsync(client, workoutId, bench);
        await CompleteSessionAsync(client, workoutId, bench, [new(6, 90, 3)], ProgressionReason.Deload);

        // Act
        (await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(squat.Id, 3)]))).EnsureSuccessStatusCode();
        var running = await client.GetFromJsonAsync<PagedResult<DeloadDto>>("/api/deloads");

        // Assert
        Assert.Equal(id, Assert.Single(running!.Items).Id);
    }

    [Fact]
    public async Task AcceptedDeload_Expires_WhenTheOnlyEarlierSessionsWereDeletedAndTheNextOneHadNoHistory()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        await AcceptAsync(client, workoutId, bench);
        await _factory.SeedAsync(context => context.WorkoutSessions.RemoveRange(context.WorkoutSessions));

        // Act
        var first = await GetSingleTargetAsync(client, workoutId);
        await CompleteSessionAsync(client, workoutId, bench, [new(10, 60, 2)], first.Reason);
        var second = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal(ProgressionReason.NoHistory, first.Reason);
        Assert.NotEqual(ProgressionReason.NoHistory, second.Reason);
        Assert.Null(second.Deload);
    }

    [Fact]
    public async Task AcceptedDeload_StillStarts_WhenTheFirstSessionAfterDeletedSessionsSendsNoServedReason()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        await AcceptAsync(client, workoutId, bench);
        await _factory.SeedAsync(context => context.WorkoutSessions.RemoveRange(context.WorkoutSessions));

        // Act
        await CompleteSessionAsync(client, workoutId, bench, [new(10, 60, 2)]);
        var next = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.NotNull(next.Deload!.EndsAt);
    }

    [Fact]
    public async Task TryAddAsync_ThrowsInsteadOfReturningFalse_WhenTheDatabaseErrorIsNotAUniqueViolation()
    {
        // Arrange
        await _factory.SeedAsync(context => context.Exercises.Add(new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Equipment = Equipment.Barbell }));
        var client = await CreateClientAsync("ana@example.com");
        var accessToken = client.DefaultRequestHeaders.Authorization!.Parameter!;
        var deload = new Deload
        {
            Id = Guid.CreateVersion7(),
            UserId = Guid.Parse(new JsonWebToken(accessToken).Subject),
            ExerciseId = Guid.CreateVersion7(),
            Status = DeloadStatus.Accepted,
            Trigger = DeloadTrigger.RepeatedDeclines,
            CreatedAt = DateTimeOffset.UtcNow,
            AvailableFrom = DateTimeOffset.UtcNow,
        };
        using var scope = _factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IDeloadsRepository>();

        // Act
        var exception = await Record.ExceptionAsync(() => repository.TryAddAsync(deload, CancellationToken.None));

        // Assert
        Assert.IsType<DbUpdateException>(exception);
    }

    [Fact]
    public async Task GetTargets_HoldsTheJump_OnlyWhileTheOpenSessionOfTheWorkoutHasLowReadiness()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeWorkoutAsync("ana@example.com");
        (await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(bench, 3, 5, 5)]))).EnsureSuccessStatusCode();
        await CompleteSessionAsync(client, workoutId, bench, Sets(5, 2, 3));
        var other = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Other"));
        var otherId = (await other.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        await client.PutAsJsonAsync(
            $"/api/workouts/{otherId}/exercises", new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(bench, 3, 5, 5)]));
        var normal = await GetSingleTargetAsync(client, workoutId);

        // Act
        var sessionId = await StartSessionAsync(client, workoutId);
        var unrated = await GetSingleTargetAsync(client, workoutId);
        await SaveReadinessAsync(client, sessionId, 5);
        var high = await GetSingleTargetAsync(client, workoutId);
        await SaveReadinessAsync(client, sessionId, 2);
        var low = await GetSingleTargetAsync(client, workoutId);
        var elsewhere = await GetSingleTargetAsync(client, otherId);

        // Assert
        Assert.All(
            [normal, unrated, high, elsewhere],
            target =>
            {
                Assert.Equal((102.5m, 5, ProgressionReason.IncreaseWeight), (target.WeightKg!.Value, target.Reps, target.Reason));
                Assert.Empty(target.Modifiers!);
                Assert.Null(target.AdjustedRirMin);
                Assert.Null(target.AdjustedRirMax);
            });
        Assert.Equal((100m, 5, ProgressionReason.Hold), (low.WeightKg!.Value, low.Reps, low.Reason));
        Assert.Equal([TargetModifier.ReadinessHeldWeight, TargetModifier.ReadinessRaisedEffort], low.Modifiers);
        Assert.Equal((2, 3), (low.AdjustedRirMin!.Value, low.AdjustedRirMax!.Value));
        Assert.All(low.SetAdjustment!.Triggers, trigger => Assert.Null(trigger.HeavierFromReps));
    }

    [Fact]
    public async Task GetTargets_OffersADeload_AfterTwoDeclinesAndLowReadiness_AndStoresTheTrigger()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeWorkoutAsync("ana@example.com");
        foreach (var reps in new[] { 10, 10, 10, 9, 8 })
        {
            await CompleteSessionAsync(client, workoutId, bench, Enumerable.Repeat(new SessionSetRequest(reps, 100, null), 3).ToArray());
        }

        _factory.Time.Advance(TimeSpan.FromHours(1));
        var before = await GetSingleTargetAsync(client, workoutId);
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveReadinessAsync(client, sessionId, 1);

        // Act
        var offered = await GetSingleTargetAsync(client, workoutId);
        var id = await AcceptAsync(client, workoutId, bench);
        var accepted = await GetSingleTargetAsync(client, workoutId);
        var export = await client.GetFromJsonAsync<UserExportDto>("/api/users/me/export");

        // Assert
        Assert.Null(before.DeloadOffer);
        Assert.Equal(DeloadTrigger.DeclinesWithLowReadiness, offered.DeloadOffer?.Trigger);
        Assert.Equal(ProgressionReason.Deload, accepted.Reason);
        Assert.Empty(accepted.Modifiers!);
        var stored = Assert.Single(export!.Deloads);
        Assert.Equal((id, DeloadTrigger.DeclinesWithLowReadiness), (stored.Id, stored.Trigger));
    }

    [Fact]
    public async Task GetTargets_FlagsRepeatedFailuresOfTheWeekOnAStalledExercise()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeDeclinesAsync("ana@example.com");
        var before = await GetSingleTargetAsync(client, workoutId);
        await CompleteSessionAsync(client, workoutId, bench, Sets(8, 0, 3));

        // Act
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Empty(before.Modifiers!);
        Assert.Contains(TargetModifier.RepeatedFailures, target.Modifiers!);
        Assert.Null(target.AdjustedRirMin);
    }

    [Fact]
    public async Task GetTargets_IgnoresReadinessLoggedWithPastSessions()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeWorkoutAsync("ana@example.com");
        for (var session = 0; session < 4; session++)
        {
            await CompleteSessionAsync(client, workoutId, bench, Sets(10, 1, 3));
        }

        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveReadinessAsync(client, sessionId, 2);
        await SaveSetsAsync(client, sessionId, bench, Sets(10, 1, 3));
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();

        // Act
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal((100m, 10, ProgressionReason.ReducedVolume, 2), (target.WeightKg!.Value, target.Reps, target.Reason, target.Sets));
        Assert.Empty(target.Modifiers!);
    }

    private static async Task SaveReadinessAsync(HttpClient client, Guid sessionId, int readiness)
    {
        var response = await client.PutAsJsonAsync($"/api/sessions/{sessionId}/readiness", new SaveReadinessRequest(readiness));

        response.EnsureSuccessStatusCode();
    }

    private static SessionSetRequest[] Sets(int reps, int repsInReserve, int count, decimal weightKg = 100) =>
        Enumerable.Repeat(new SessionSetRequest(reps, weightKg, repsInReserve), count).ToArray();

    private async Task<(HttpClient Client, Guid WorkoutId, Guid ExerciseId)> ArrangeDeclinesAsync(string email, WeightUnit unit = WeightUnit.Kilograms, decimal weightKg = 100)
    {
        var arranged = await ArrangeWorkoutAsync(email, unit);

        foreach (var (reps, repsInReserve) in new[] { (10, 2), (10, 2), (10, 2), (9, 1), (8, 1) })
        {
            await CompleteSessionAsync(arranged.Client, arranged.WorkoutId, arranged.ExerciseId, Sets(reps, repsInReserve, 3, weightKg));
        }

        _factory.Time.Advance(TimeSpan.FromHours(1));

        return arranged;
    }

    private async Task<(HttpClient Client, Guid WorkoutId, Guid ExerciseId)> ArrangeWorkoutAsync(string email, WeightUnit unit = WeightUnit.Kilograms)
    {
        var bench = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Equipment = Equipment.Barbell };
        await _factory.SeedAsync(context => context.Exercises.Add(bench));
        var client = await CreateClientAsync(email, unit);
        var response = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var created = await response.Content.ReadFromJsonAsync<CreateWorkoutResponse>();
        var workoutId = created?.Id ?? throw new InvalidOperationException("Create workout did not return an id.");
        var replace = await client.PutAsJsonAsync(
            $"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(bench.Id, 3)]));
        replace.EnsureSuccessStatusCode();

        return (client, workoutId, bench.Id);
    }

    private async Task<HttpClient> CreateClientAsync(string email, WeightUnit unit = WeightUnit.Kilograms)
    {
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", null, unit));

        return _factory.CreateBearerClient(accessToken);
    }

    private static async Task<ExerciseTargetDto> GetSingleTargetAsync(HttpClient client, Guid workoutId)
    {
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        return Assert.Single(targets!);
    }

    private static async Task<Guid> AcceptAsync(HttpClient client, Guid workoutId, Guid exerciseId)
    {
        var response = await client.PostAsJsonAsync("/api/deloads", new DeloadOfferRequest(workoutId, exerciseId));
        response.EnsureSuccessStatusCode();
        var created = await response.Content.ReadFromJsonAsync<CreateDeloadResponse>();

        return created?.Id ?? throw new InvalidOperationException("Accept deload did not return an id.");
    }

    private static async Task<Guid> StartSessionAsync(HttpClient client, Guid workoutId)
    {
        var response = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var created = await response.Content.ReadFromJsonAsync<StartSessionResponse>();

        return created?.Id ?? throw new InvalidOperationException("Start session did not return an id.");
    }

    private static async Task SaveSetsAsync(
        HttpClient client, Guid sessionId, Guid exerciseId, SessionSetRequest[] sets, ProgressionReason? served = null)
    {
        var target = served is { } reason ? new ServedTargetRequest(sets[0].WeightKg, sets[0].Reps, reason) : null;
        var response = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{exerciseId}/sets", new SaveExerciseSetsRequest(sets, target));

        response.EnsureSuccessStatusCode();
    }

    private static async Task<UserExportDto> GetExportAsync(HttpClient client) =>
        await client.GetFromJsonAsync<UserExportDto>("/api/users/me/export")
            ?? throw new InvalidOperationException("Export returned nothing.");

    private static async Task<Guid> CompleteSessionAsync(
        HttpClient client, Guid workoutId, Guid exerciseId, SessionSetRequest[] sets, ProgressionReason? served = null)
    {
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, exerciseId, sets, served);

        var finish = await client.PostAsync($"/api/sessions/{sessionId}/finish", null);
        finish.EnsureSuccessStatusCode();

        return sessionId;
    }

    private static async Task AssertBadRequestAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(code, error?.Code);
    }
}
