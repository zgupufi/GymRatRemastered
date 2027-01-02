using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Deloads;
using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.DTOs.Export;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository;
using GymRatService.Repository.Entities;
using GymRatService.Service.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GymRatService.IntegrationTests.Sessions;

public sealed class TargetsEndpointsTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task GetTargets_ReturnsUnauthorized_WhenTheCallerIsNotAuthenticated()
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateClient();

        // Act
        var response = await client.GetAsync($"/api/workouts/{Guid.CreateVersion7()}/targets");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetTargets_ReturnsNoHistoryWithTheRangeAndEquipmentStep_ForANewWorkout()
    {
        // Arrange
        var (bench, curl, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 4), new WorkoutExerciseRequest(curl.Id, 3, 10, 15));

        // Act
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");
        var workout = await client.GetFromJsonAsync<WorkoutDto>($"/api/workouts/{workoutId}");

        // Assert
        Assert.NotNull(targets);
        Assert.Equivalent(
            new[]
            {
                new ExerciseTargetDto(1, bench.Id, 4, 8, 12, null, 8, ProgressionReason.NoHistory, null, [], null, null, [], [], null, 4, Modifiers: [], WeightStepKg: 2.5m),
                new ExerciseTargetDto(2, curl.Id, 3, 10, 15, null, 10, ProgressionReason.NoHistory, null, [], null, null, [], [], null, 3, Modifiers: [], WeightStepKg: 2m),
            },
            targets.Select(target => target with { SetAdjustment = null }),
            strict: true);
        Assert.Equal(
            [(2.5m, 10m, 3), (2m, 8m, 2)],
            targets.Select(target => (target.SetAdjustment!.LoadChangeKg, target.SetAdjustment.LighterFromWeightKg, target.SetAdjustment.EarlySetCount)));
        Assert.Equal([2.5m, 2m], workout!.Exercises.Select(entry => entry.WeightStepKg));
    }

    [Fact]
    public async Task GetTargets_AddsARepAtBodyweight_WhenABodyweightExerciseIsLoggedWithoutWeight()
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = await CreateClientAsync("ana@example.com");
        var created = await client.PostAsJsonAsync("/api/exercises", new SaveCustomExerciseRequest("My pull-up", MuscleGroup.Back, Equipment.Bodyweight, null, null));
        var pullUp = await created.Content.ReadFromJsonAsync<ExerciseDto>() ?? throw new InvalidOperationException("No exercise id.");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(pullUp.Id, 3));
        await CompleteSessionAsync(client, workoutId, new() { [pullUp.Id] = [new(8, 0, 2), new(8, 0, 2), new(8, 0, 2)] });

        // Act
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        // Assert
        var target = Assert.Single(targets!);
        Assert.Equal((0m, 9, ProgressionReason.AddRep), (target.WeightKg, target.Reps, target.Reason));
        Assert.Equal(0m, target.LastWeightKg);
    }

    [Theory]
    [InlineData(TrainingLevel.Beginner, 105, 105, 102.5)]
    [InlineData(TrainingLevel.Intermediate, 102.5, 102.5, 102.5)]
    [InlineData(null, 102.5, 102.5, 102.5)]
    public async Task GetTargets_SizesTheJumpByLevelAndExerciseClass(
        TrainingLevel? level, double squatKg, double benchKg, double customKg)
    {
        // Arrange
        var (bench, _, squat) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com", level);
        var created = await client.PostAsJsonAsync("/api/exercises", new SaveCustomExerciseRequest("My press", MuscleGroup.Legs, Equipment.Barbell, null, null));
        var custom = await created.Content.ReadFromJsonAsync<ExerciseDto>() ?? throw new InvalidOperationException("No exercise id.");
        var workoutId = await CreateWorkoutAsync(
            client,
            new WorkoutExerciseRequest(squat.Id, 3),
            new WorkoutExerciseRequest(bench.Id, 3),
            new WorkoutExerciseRequest(custom.Id, 3));
        SessionSetRequest[] top = [new(12, 100, 2), new(12, 100, 2), new(12, 100, 2)];

        for (var session = 0; session < 3; session++)
        {
            await CompleteSessionAsync(client, workoutId, new() { [squat.Id] = top, [bench.Id] = top, [custom.Id] = top });
        }

        // Act
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        // Assert
        Assert.Equal(
            [(decimal)squatKg, (decimal)benchKg, (decimal)customKg],
            targets!.Select(target => target.WeightKg!.Value));
        Assert.All(targets!, target => Assert.Equal(ProgressionReason.IncreaseWeight, target.Reason));
        Assert.All(targets!, target => Assert.Equal(2.5m, target.SetAdjustment!.LoadChangeKg));
    }

    [Theory]
    [InlineData(TrainingLevel.Intermediate, ProgressionReason.Stalled, ProgressionReason.Stalled, ProgressionReason.ReducedVolume)]
    [InlineData(TrainingLevel.Advanced, ProgressionReason.AddRep, ProgressionReason.Stalled, ProgressionReason.Stalled)]
    public async Task GetTargets_CallsAStallLater_ForLowerBodyCompoundsAndAdvancedLifters(
        TrainingLevel level, ProgressionReason benchAfterFour, ProgressionReason squatAfterFive, ProgressionReason benchAfterFive)
    {
        // Arrange
        var (bench, _, squat) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com", level);
        var workoutId = await CreateWorkoutAsync(
            client, new WorkoutExerciseRequest(squat.Id, 3), new WorkoutExerciseRequest(bench.Id, 3));

        for (var session = 0; session < 4; session++)
        {
            await CompleteSessionAsync(client, workoutId, new() { [squat.Id] = FlatSets(), [bench.Id] = FlatSets() });
        }

        // Act
        var afterFour = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");
        await CompleteSessionAsync(client, workoutId, new() { [squat.Id] = FlatSets(), [bench.Id] = FlatSets() });
        var afterFive = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        // Assert
        Assert.Equal([ProgressionReason.AddRep, benchAfterFour], afterFour!.Select(target => target.Reason));
        Assert.Equal([squatAfterFive, benchAfterFive], afterFive!.Select(target => target.Reason));
    }

    [Fact]
    public async Task GetTargets_RunsTheSameNumberOfQueries_WhateverTheNumberOfExercises()
    {
        // Arrange
        var (bench, curl, squat) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var single = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3));
        var triple = await CreateWorkoutAsync(
            client,
            new WorkoutExerciseRequest(bench.Id, 3),
            new WorkoutExerciseRequest(curl.Id, 3),
            new WorkoutExerciseRequest(squat.Id, 3));
        await CompleteSessionAsync(client, triple, new()
        {
            [bench.Id] = [new(10, 60)],
            [curl.Id] = [new(10, 14)],
            [squat.Id] = [new(5, 100)],
        });
        await client.GetAsync($"/api/workouts/{single}/targets");
        var singleHistory = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{single}/targets");

        // Act
        var beforeSingle = _factory.Queries.Count;
        var singleResponse = await client.GetAsync($"/api/workouts/{single}/targets");
        var singleQueries = _factory.Queries.Count - beforeSingle;
        var beforeTriple = _factory.Queries.Count;
        var tripleResponse = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{triple}/targets");
        var tripleQueries = _factory.Queries.Count - beforeTriple;

        // Assert
        Assert.Equal(HttpStatusCode.OK, singleResponse.StatusCode);
        Assert.Equal(60m, Assert.Single(singleHistory!).LastWeightKg);
        Assert.Equal(3, tripleResponse!.Count);
        Assert.All(tripleResponse, target => Assert.NotNull(target.LastWeightKg));
        Assert.Equal(singleQueries, tripleQueries);
    }

    [Fact]
    public async Task GetTargets_TakesTheLastLoadFromTheLatestFinishedSessionOfEachExercise()
    {
        // Arrange
        var (bench, curl, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 1), new WorkoutExerciseRequest(curl.Id, 1));
        await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(12, 20)], [curl.Id] = [new(10, 10)] });
        await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(8, 60)], [curl.Id] = [new(12, 12)] });
        await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(8, 60)] });

        // Act
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        // Assert
        Assert.Equal(60m, targets![0].LastWeightKg);
        Assert.Equal(12m, targets[1].LastWeightKg);
        Assert.Equal(12, targets[1].LastReps.Single());
    }

    [Fact]
    public async Task GetTargets_LowersTheLoadAndExplainsWhy_AfterRepeatedFailureAgainstAReliableEstimate()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3));
        for (var session = 0; session < 4; session++)
        {
            await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(9, 100, 2), new(9, 100, 2), new(9, 100, 2)] });
        }

        var normal = await GetSingleTargetAsync(client, workoutId);
        for (var session = 0; session < 2; session++)
        {
            await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(6, 100, 0), new(5, 100, 0), new(5, 100, 0)] });
        }

        // Act
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        // Assert
        var target = Assert.Single(targets!);
        Assert.Equal((97.5m, 8, ProgressionReason.ReducedLoadAndVolume), (target.WeightKg!.Value, target.Reps, target.Reason));
        Assert.Equal((2, 3, (DateTimeOffset?)null), (target.Sets, target.PlannedSets!.Value, target.ReliefEndsAt));
        Assert.Contains(normal.SetAdjustment!.Triggers, trigger => trigger.HeavierFromReps is not null);
        Assert.All(target.SetAdjustment!.Triggers, trigger => Assert.Null(trigger.HeavierFromReps));
        Assert.Equal(2, target.SetAdjustment!.EarlySetCount);
        Assert.Equal((100m, StrengthEstimateBasis.RirAdjusted), (target.LastWeightKg!.Value, target.EstimateBasis!.Value));
        Assert.NotEqual(StrengthConfidence.Low, target.Confidence);
        Assert.Equal(
            [
                TargetReasonDetail.RepsBelowRange,
                TargetReasonDetail.HarderThanTargetEffort,
                TargetReasonDetail.RepeatedLimitSets,
                TargetReasonDetail.LoadReduced,
            ],
            target.ReasonDetails);
    }

    [Theory]
    [InlineData(3, 2, ProgressionReason.AddRep)]
    [InlineData(4, 2, ProgressionReason.Stalled)]
    [InlineData(5, null, ProgressionReason.AddRep)]
    [InlineData(5, 3, ProgressionReason.IncreaseWeight)]
    public async Task GetTargets_ReportsStalled_AfterFlatSessionsWithInformativeEffort(
        int sessions, int? repsInReserve, ProgressionReason reason)
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 1));
        for (var session = 0; session < sessions; session++)
        {
            await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(10, 100, repsInReserve)] });
        }

        // Act
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        // Assert
        var target = Assert.Single(targets!);
        var expected = reason == ProgressionReason.IncreaseWeight ? (102.5m, 8) : (100m, 11);
        Assert.Equal((expected.Item1, expected.Item2, reason), (target.WeightKg!.Value, target.Reps, target.Reason));
    }

    [Fact]
    public async Task GetTargets_SuggestsFewerSetsForAWeek_AfterALastingStall_WithoutEditingTheWorkout()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3));
        for (var session = 0; session < 4; session++)
        {
            await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = FlatSets() });
        }

        var afterOneReading = await GetSingleTargetAsync(client, workoutId);
        await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = FlatSets() });
        _factory.Time.Advance(TimeSpan.FromDays(8));

        // Act
        var target = await GetSingleTargetAsync(client, workoutId);
        var workout = await client.GetFromJsonAsync<WorkoutDto>($"/api/workouts/{workoutId}");

        // Assert
        Assert.Equal((ProgressionReason.Stalled, 3), (afterOneReading.Reason, afterOneReading.Sets));
        Assert.Equal((100m, 10, ProgressionReason.ReducedVolume), (target.WeightKg!.Value, target.Reps, target.Reason));
        Assert.Equal((2, 3), (target.Sets, target.PlannedSets!.Value));
        Assert.Null(target.ReliefEndsAt);
        Assert.All(target.SetAdjustment!.Triggers, trigger => Assert.Null(trigger.HeavierFromReps));
        Assert.Contains(afterOneReading.SetAdjustment!.Triggers, trigger => trigger.HeavierFromReps is not null);
        Assert.Equal(3, Assert.Single(workout!.Exercises).TargetSets);
    }

    [Fact]
    public async Task GetTargets_KeepsTheLighterWeekThroughItsSessions_AndEndsItAfterSixAndAHalfDays()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3));
        for (var session = 0; session < 5; session++)
        {
            await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = FlatSets() });
        }

        var before = DateTimeOffset.UtcNow;
        var sessionId = await StartSessionAsync(client, workoutId);
        var after = DateTimeOffset.UtcNow;
        var save = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/sets",
            new SaveExerciseSetsRequest(
                [new(10, 100, 2), new(10, 100, 2)],
                new ServedTargetRequest(100, 10, ProgressionReason.ReducedVolume)));
        save.EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();

        // Act
        var during = await GetSingleTargetAsync(client, workoutId);
        _factory.Time.Advance(TimeSpan.FromDays(8));
        var afterwards = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal((ProgressionReason.ReducedVolume, 2), (during.Reason, during.Sets));
        Assert.InRange(during.ReliefEndsAt!.Value, before.AddDays(6.5), after.AddDays(6.5));
        Assert.Equal((ProgressionReason.Stalled, 3, (DateTimeOffset?)null), (afterwards.Reason, afterwards.Sets, afterwards.ReliefEndsAt));
    }

    [Fact]
    public async Task GetTargets_EndsTheLighterDay_AfterASessionServedWithIt()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3));
        for (var session = 0; session < 2; session++)
        {
            await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(6, 100, 0), new(5, 100, 0), new(5, 100, 0)] });
        }

        var lighter = await GetSingleTargetAsync(client, workoutId);
        var sessionId = await StartSessionAsync(client, workoutId);
        var save = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/sets",
            new SaveExerciseSetsRequest(
                [new(8, 97.5m, 2), new(8, 97.5m, 2)],
                new ServedTargetRequest(97.5m, 8, ProgressionReason.ReducedLoadAndVolume)));
        save.EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();

        // Act
        var next = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal((97.5m, ProgressionReason.ReducedLoadAndVolume, 2), (lighter.WeightKg!.Value, lighter.Reason, lighter.Sets));
        Assert.Equal((97.5m, ProgressionReason.AddRep, 3), (next.WeightKg!.Value, next.Reason, next.Sets));
        Assert.Null(next.ReliefEndsAt);
    }

    [Theory]
    [InlineData(1, 3, 102.5, ProgressionReason.IncreaseWeight)]
    [InlineData(0, 2, 102.5, ProgressionReason.IncreaseWeight)]
    public async Task GetTargets_UsesTheEffortZoneOfTheExercise(int rirMin, int rirMax, double weightKg, ProgressionReason reason)
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 1, RirMin: rirMin, RirMax: rirMax));
        for (var session = 0; session < 5; session++)
        {
            await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(10, 100, 3)] });
        }

        // Act
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        // Assert
        var target = Assert.Single(targets!);
        Assert.Equal(((decimal)weightKg, reason), (target.WeightKg!.Value, target.Reason));
        Assert.Contains(StrengthConfidenceReason.LowerBoundOnly, target.ConfidenceReasons!);
    }

    [Fact]
    public async Task GetTargets_SendsTheSetAdjustmentRulesOfTheExerciseRangeAndEffortZone()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3, 6, 10, 5m, 1, 2));

        // Act
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        // Assert
        var adjustment = Assert.Single(targets!).SetAdjustment!;
        Assert.Equal((5m, 20m, 2), (adjustment.LoadChangeKg, adjustment.LighterFromWeightKg, adjustment.EarlySetCount));
        Assert.Equal((8, 12, 0.10m), (adjustment.TargetRepsToFailure, adjustment.MaximumFittedRepsToFailure, adjustment.MaximumLoadDropFraction));
        Assert.Equal((0.05m, 0.15m), (adjustment.MaximumLoadRaiseFraction, adjustment.MaximumSessionChangeFraction));
        Assert.Equal(
            [
                new SetAdjustmentTriggerDto(0, 6, 13, true),
                new SetAdjustmentTriggerDto(1, 5, 12, false),
                new SetAdjustmentTriggerDto(2, 4, 11, false),
                new SetAdjustmentTriggerDto(3, null, 6, false),
            ],
            adjustment.Triggers);
    }

    [Fact]
    public async Task GetTargets_SendsNoHeavierRule_WhenTheTargetHoldsTheWeightUntilTheRepsAreThere()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3));
        await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(7, 100, 2), new(7, 100, 2), new(7, 100, 2)] });

        // Act
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal((100m, 8, ProgressionReason.Hold), (target.WeightKg!.Value, target.Reps, target.Reason));
        Assert.Contains(TargetReasonDetail.RepsBelowRange, target.ReasonDetails!);
        Assert.All(target.SetAdjustment!.Triggers, trigger => Assert.Null(trigger.HeavierFromReps));
    }

    [Fact]
    public async Task GetTargets_SendsNoHeavierRule_WhenLowReadinessHoldsTheWeightInTheEasiestZone()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3, RirMin: 3, RirMax: 3));
        await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(12, 100, 3), new(12, 100, 3), new(12, 100, 3)] });
        var normal = await GetSingleTargetAsync(client, workoutId);
        var sessionId = await StartSessionAsync(client, workoutId);
        (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/readiness", new SaveReadinessRequest(1))).EnsureSuccessStatusCode();

        // Act
        var low = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Contains(normal.SetAdjustment!.Triggers, trigger => trigger.HeavierFromReps is not null);
        Assert.Contains(TargetModifier.ReadinessKeptStep, low.Modifiers!);
        Assert.All(low.SetAdjustment!.Triggers, trigger => Assert.Null(trigger.HeavierFromReps));
    }

    [Fact]
    public async Task GetTargets_AsksForTheRepsOfTheTarget_WhenItDecidesWhereAHeavierWeightStarts()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3));
        await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(9, 100, 2), new(9, 100, 2), new(9, 100, 2)] });

        // Act
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal(10, target.Reps);
        Assert.Equal(target.Reps, target.SetAdjustment!.Triggers.Single(trigger => trigger.RepsInReserve == 3).HeavierFromReps);
    }

    [Fact]
    public async Task GetTargets_ReportsLowConfidenceWithoutLoggedEffort()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 1));
        await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(10, 60)] });

        // Act
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        // Assert
        var target = Assert.Single(targets!);
        Assert.Equal((StrengthConfidence.Low, StrengthEstimateBasis.RepsAndLoad), (target.Confidence!.Value, target.EstimateBasis!.Value));
        Assert.Equal([StrengthConfidenceReason.FewSessions, StrengthConfidenceReason.EffortDataNotUsed], target.ConfidenceReasons);
        Assert.Empty(target.ReasonDetails!);
    }

    [Fact]
    public async Task GetTargets_AppliesDoubleProgressionToTheLatestFinishedSession()
    {
        // Arrange
        var (bench, curl, squat) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(
            client,
            new WorkoutExerciseRequest(bench.Id, 3),
            new WorkoutExerciseRequest(curl.Id, 3),
            new WorkoutExerciseRequest(squat.Id, 3, 5, 8));
        await CompleteSessionAsync(client, workoutId, new()
        {
            [bench.Id] = [new(8, 60), new(8, 60)],
            [squat.Id] = [new(5, 100, 0)],
        });
        await CompleteSessionAsync(client, workoutId, new()
        {
            [bench.Id] = [new(12, 60), new(12, 60), new(12, 60, 1)],
            [curl.Id] = [new(9, 14), new(8, 14)],
            [squat.Id] = [new(5, 100, 0), new(5, 100, 1)],
        });
        var unfinished = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, unfinished, bench.Id, new SessionSetRequest(1, 20));

        // Act
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        // Assert
        Assert.NotNull(targets);
        Assert.Equal(
            [
                (62.5m, 8, ProgressionReason.IncreaseWeight),
                (14m, 9, ProgressionReason.AddRep),
                (100m, 5, ProgressionReason.Hold),
            ],
            targets.Select(target => (target.WeightKg!.Value, target.Reps, target.Reason)));
        Assert.Equal([12, 12, 12], targets[0].LastReps);
        Assert.Equal(60m, targets[0].LastWeightKg);
    }

    [Fact]
    public async Task CorrectSession_UsesTheCorrectedSetForTheNextTarget()
    {
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 1, 8, 12));
        var sessionId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, sessionId, bench.Id, new SessionSetRequest(11, 60, 2));
        (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();
        var url = $"/api/workouts/{workoutId}/targets";
        var before = Assert.Single((await client.GetFromJsonAsync<List<ExerciseTargetDto>>(url))!);
        Assert.Equal(60m, before.WeightKg);

        var correction = new CorrectSessionRequest([new(bench.Id, 1, 12, 60, 2)]);
        (await client.PutAsJsonAsync($"/api/sessions/{sessionId}", correction)).EnsureSuccessStatusCode();

        var after = Assert.Single((await client.GetFromJsonAsync<List<ExerciseTargetDto>>(url))!);
        Assert.Equal(62.5m, after.WeightKg);
        Assert.Equal(ProgressionReason.IncreaseWeight, after.Reason);
    }

    [Fact]
    public async Task GetTargets_JudgesEachRepRangeOnlyAgainstSessionsInThatRange()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var heavyId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3, 3, 5));
        var lightId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3, 8, 12));
        SessionSetRequest[] heavy = [new(5, 100, 2), new(5, 100, 2), new(5, 100, 2)];
        SessionSetRequest[] light = [new(11, 80, 2), new(11, 80, 2), new(11, 80, 2)];

        for (var session = 0; session < 3; session++)
        {
            await CompleteSessionAsync(client, heavyId, new() { [bench.Id] = heavy });
        }

        // Act
        var firstLight = await GetSingleTargetAsync(client, lightId);
        await CompleteSessionAsync(client, lightId, new() { [bench.Id] = light });
        var heavyAfterLight = await GetSingleTargetAsync(client, heavyId);
        var lightAfterLight = await GetSingleTargetAsync(client, lightId);

        // Assert
        Assert.Equal((92.5m, 8, ProgressionReason.Hold), (firstLight.WeightKg, firstLight.Reps, firstLight.Reason));
        Assert.Equal([TargetReasonDetail.NewRepRange], firstLight.ReasonDetails);
        Assert.Equal((102.5m, 3, ProgressionReason.IncreaseWeight), (heavyAfterLight.WeightKg, heavyAfterLight.Reps, heavyAfterLight.Reason));
        Assert.Equal((80m, 12, ProgressionReason.AddRep), (lightAfterLight.WeightKg, lightAfterLight.Reps, lightAfterLight.Reason));
    }

    [Fact]
    public async Task GetTargets_AppliesAnAcceptedDeload_OnTheFirstSessionInAnotherRepRange()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var heavyId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3, 3, 5));
        var lightId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3, 8, 12));

        foreach (var (reps, repsInReserve) in new[] { (10, 2), (10, 2), (10, 2), (9, 0), (8, 0) })
        {
            await CompleteSessionAsync(client, lightId, new() { [bench.Id] = Enumerable.Repeat(new SessionSetRequest(reps, 100, repsInReserve), 3).ToArray() });
        }

        _factory.Time.Advance(TimeSpan.FromHours(1));
        var accepted = await client.PostAsJsonAsync("/api/deloads", new DeloadOfferRequest(lightId, bench.Id));
        accepted.EnsureSuccessStatusCode();

        // Act
        var heavy = await GetSingleTargetAsync(client, heavyId);

        // Assert
        Assert.Equal(ProgressionReason.Deload, heavy.Reason);
        Assert.NotNull(heavy.Deload);
    }

    [Theory]
    [InlineData("01a17eb2-f807-7e3c-a4ac-1c1dacfa3216", true)]
    [InlineData("01a17eb2-f837-750f-a94b-6ecfb2d41104", true)]
    public async Task GetTargets_MarksAssistedExercisesAndLowersTheHelp(string exerciseId, bool expectedAssisted)
    {
        // Arrange
        var exercise = Guid.Parse(exerciseId);
        await _factory.SeedAsync(context => context.Exercises.Add(new ExerciseCard { Id = exercise, Name = "Assisted", MainMuscle = MuscleGroup.Back, Equipment = Equipment.Machine }));
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(exercise, 3));
        await CompleteSessionAsync(client, workoutId, new() { [exercise] = [new(12, 40, 2), new(12, 40, 2), new(12, 40, 2)] });

        // Act
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal((expectedAssisted, 35m, 8, ProgressionReason.IncreaseWeight), (target.IsAssisted, target.WeightKg!.Value, target.Reps, target.Reason));
        Assert.Null(target.Confidence);
        Assert.Null(target.SetAdjustment);
        Assert.Null(target.DeloadOffer);
    }

    [Theory]
    [InlineData("01a17eb2-f807-7e3c-a4ac-1c1dacfa3216")]
    [InlineData("01a17eb2-f837-750f-a94b-6ecfb2d41104")]
    public async Task GetExerciseProgress_GivesNoEstimate_ForAnAssistedExercise(string exerciseId)
    {
        // Arrange
        var exercise = Guid.Parse(exerciseId);
        await _factory.SeedAsync(context => context.Exercises.Add(new ExerciseCard { Id = exercise, Name = "Assisted", MainMuscle = MuscleGroup.Back, Equipment = Equipment.Machine }));
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(exercise, 3));
        await CompleteSessionAsync(client, workoutId, new() { [exercise] = [new(12, 40, 2), new(12, 40, 2), new(12, 40, 2)] });

        // Act
        var progress = await client.GetFromJsonAsync<ExerciseProgressResponseDto>($"/api/exercises/{exercise}/progress");

        // Assert
        Assert.Empty(progress!.Points);
        Assert.Equal((1, true), (progress.OmittedDays, progress.IsAssisted));
    }

    [Fact]
    public async Task GetTargets_DoesNotMarkOtherExercisesAsAssisted()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3));
        await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(10, 60, 2), new(10, 60, 2), new(10, 60, 2)] });

        // Act
        var target = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.NotEqual(true, target.IsAssisted);
    }

    [Fact]
    public async Task GetTargets_StartsLighterWithLowConfidence_AfterALongBreak()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3));
        for (var session = 0; session < 5; session++)
        {
            await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(12, 100, 2), new(12, 100, 2), new(12, 100, 2)] });
        }

        var before = await GetSingleTargetAsync(client, workoutId);
        _factory.Time.Advance(TimeSpan.FromDays(60));

        // Act
        var after = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Equal((102.5m, ProgressionReason.IncreaseWeight), (before.WeightKg!.Value, before.Reason));
        Assert.Equal((90m, 8, ProgressionReason.Hold, StrengthConfidence.Low), (after.WeightKg!.Value, after.Reps, after.Reason, after.Confidence));
        Assert.Equal([StrengthConfidenceReason.LongBreak], after.ConfidenceReasons);
        Assert.Null(after.DeloadOffer);
    }

    [Fact]
    public async Task GetTargets_SendsNoHeavierRule_ForTheFirstSessionBackFromABreak()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3));
        for (var session = 0; session < 5; session++)
        {
            await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(12, 100, 2), new(12, 100, 2), new(12, 100, 2)] });
        }

        var before = await GetSingleTargetAsync(client, workoutId);
        _factory.Time.Advance(TimeSpan.FromDays(35));

        // Act
        var after = await GetSingleTargetAsync(client, workoutId);

        // Assert
        Assert.Contains(before.SetAdjustment!.Triggers, trigger => trigger.HeavierFromReps is not null);
        Assert.All(after.SetAdjustment!.Triggers, trigger => Assert.Null(trigger.HeavierFromReps));
        Assert.Contains(after.SetAdjustment.Triggers, trigger => trigger.LighterUpToReps is not null);
    }

    [Fact]
    public async Task GetTargets_ReturnsWorkoutNotFound_ForAnotherUsersWorkout()
    {
        // Arrange
        await SeedExercisesAsync();
        var owner = await CreateClientAsync("owner@example.com");
        var intruder = await CreateClientAsync("intruder@example.com");
        var workoutId = await CreateWorkoutAsync(owner);

        // Act
        var response = await intruder.GetAsync($"/api/workouts/{workoutId}/targets");

        // Assert
        await AssertBadRequestAsync(response, ErrorCodes.WorkoutNotFound);
    }

    [Fact]
    public async Task ReplaceExercises_KeepsTheSettingsOfEachExercise_WhenTheyAreOmitted()
    {
        // Arrange
        var (bench, curl, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(
            client,
            new WorkoutExerciseRequest(bench.Id, 3, 6, 10, 5),
            new WorkoutExerciseRequest(curl.Id, 3, 12, 15, 1));

        // Act
        var response = await client.PutAsJsonAsync(
            $"/api/workouts/{workoutId}/exercises",
            new ReplaceWorkoutExercisesRequest(
            [
                new WorkoutExerciseRequest(curl.Id, 2),
                new WorkoutExerciseRequest(bench.Id, 4),
            ]));

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var workout = await client.GetFromJsonAsync<WorkoutDto>($"/api/workouts/{workoutId}");
        Assert.Equal(
            [(2, 12, 15, 1m), (4, 6, 10, 5m)],
            workout!.Exercises.Select(entry => (entry.TargetSets, entry.RepsMin, entry.RepsMax, entry.WeightStepKg)));
    }

    [Fact]
    public async Task ReplaceExercises_SavesTheEffortZone_AndDefaultsNewExercisesToHardThroughEasy()
    {
        // Arrange
        var (bench, curl, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");

        // Act
        var workoutId = await CreateWorkoutAsync(
            client,
            new WorkoutExerciseRequest(bench.Id, 3, RirMin: 0, RirMax: 2),
            new WorkoutExerciseRequest(curl.Id, 3));

        // Assert
        var workout = await client.GetFromJsonAsync<WorkoutDto>($"/api/workouts/{workoutId}");
        Assert.Equal([(0, 2), (1, 3)], workout!.Exercises.Select(entry => (entry.RirMin, entry.RirMax)));
    }

    [Fact]
    public async Task ReplaceExercises_KeepsTheEffortZoneOfEachExercise_WhenItIsOmitted()
    {
        // Arrange
        var (bench, curl, squat) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(
            client,
            new WorkoutExerciseRequest(bench.Id, 3, RirMin: 2, RirMax: 2),
            new WorkoutExerciseRequest(curl.Id, 3, RirMin: 0, RirMax: 1),
            new WorkoutExerciseRequest(squat.Id, 3, RirMin: 3, RirMax: 3));

        // Act
        var response = await client.PutAsJsonAsync(
            $"/api/workouts/{workoutId}/exercises",
            new ReplaceWorkoutExercisesRequest(
            [
                new WorkoutExerciseRequest(curl.Id, 2),
                new WorkoutExerciseRequest(bench.Id, 4),
                new WorkoutExerciseRequest(squat.Id, 5),
            ]));

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var workout = await client.GetFromJsonAsync<WorkoutDto>($"/api/workouts/{workoutId}");
        Assert.Equal(
            [(2, 0, 1), (4, 2, 2), (5, 3, 3)],
            workout!.Exercises.Select(entry => (entry.TargetSets, entry.RirMin, entry.RirMax)));
    }

    [Theory]
    [InlineData(-1, 2, "Exercises[0].RirMin")]
    [InlineData(1, 4, "Exercises[0].RirMax")]
    [InlineData(3, 1, "Exercises[0].RirMax")]
    [InlineData(2, null, "Exercises[0].RirMax")]
    [InlineData(null, 2, "Exercises[0].RirMin")]
    public async Task ReplaceExercises_ReturnsInvalidRequestAndKeepsTheZone_ForAnInvalidEffortZone(int? rirMin, int? rirMax, string property)
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3, RirMin: 2, RirMax: 2));

        // Act
        var response = await client.PutAsJsonAsync(
            $"/api/workouts/{workoutId}/exercises",
            new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(bench.Id, 3, RirMin: rirMin, RirMax: rirMax)]));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("BLException_Validation_InvalidRequest", error!.Code);
        Assert.Contains(error.Errors!, entry => entry.Property == property);
        var workout = await client.GetFromJsonAsync<WorkoutDto>($"/api/workouts/{workoutId}");
        Assert.Equal((2, 2), (workout!.Exercises[0].RirMin, workout.Exercises[0].RirMax));
    }

    [Fact]
    public async Task ReplaceExercises_ReturnsValidationErrors_ForAnInvalidRangeOrStep()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client);

        // Act
        var response = await client.PutAsJsonAsync(
            $"/api/workouts/{workoutId}/exercises",
            new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(bench.Id, 3, 12, 8, 3)]));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ErrorCodes.InvalidRequest, error?.Code);
        Assert.Equal(["Exercises[0].RepsMax", "Exercises[0].WeightStepKg"], error!.Errors!.Select(item => item.Property).Order());
    }

    [Fact]
    public async Task SaveSets_StoresEffortAndAnyNumberOfSets_AndReturnsThemInTheLastSession()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 2));
        var sessionId = await StartSessionAsync(client, workoutId);

        // Act
        var response = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/sets",
            new SaveExerciseSetsRequest(
                [new SessionSetRequest(8, 60, 2), new SessionSetRequest(8, 60), new SessionSetRequest(7, 60, 0)],
                new ServedTargetRequest(60, 8, ProgressionReason.AddRep)));
        await client.PostAsync($"/api/sessions/{sessionId}/finish", null);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var last = await client.GetFromJsonAsync<LastSessionDto>($"/api/workouts/{workoutId}/last-session");
        Assert.Equal(
            [new SessionSetDto(1, 8, 60, 2), new SessionSetDto(2, 8, 60), new SessionSetDto(3, 7, 60, 0)],
            Assert.Single(last!.Exercises).Sets);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public async Task SaveSets_ReturnsValidationErrors_WhenTheEffortIsOutOfRange(int repsInReserve)
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 2));
        var sessionId = await StartSessionAsync(client, workoutId);

        // Act
        var response = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(8, 60, repsInReserve)]));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("Sets[0].RepsInReserve", Assert.Single(error!.Errors!).Property);
    }

    [Fact]
    public async Task Targets_RoundTripForAPoundsUser_AreStoredInKilograms()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest("lb@example.com", "password123", "Lb", null, WeightUnit.Pounds));
        var client = _factory.CreateBearerClient(accessToken);
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 1));
        await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(12, 61.23m)] });

        // Act
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        // Assert
        var target = Assert.Single(targets!);
        Assert.Equal((63.5m, 61.23m), (target.WeightKg, target.LastWeightKg));
    }

    [Fact]
    public async Task SaveSets_WithTheServedTargetOfAPoundsUser_StoresTheSets()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest("lb2@example.com", "password123", "Lb", null, WeightUnit.Pounds));
        var client = _factory.CreateBearerClient(accessToken);
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 1));
        await CompleteSessionAsync(client, workoutId, new() { [bench.Id] = [new(12, 61.23m)] });
        var target = Assert.Single((await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets"))!);
        var sessionId = await StartSessionAsync(client, workoutId);

        // Act
        var response = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(8, 63.5m)], new ServedTargetRequest(target.WeightKg, target.Reps, target.Reason)));
        var finish = await client.PostAsync($"/api/sessions/{sessionId}/finish", null);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, finish.StatusCode);
        var stored = await StoredSetsAsync(client, sessionId);
        var set = Assert.Single(stored);
        Assert.Equal((8, 63.5m, 63.5m, target.Reason), (set.Reps, set.WeightKg, set.TargetWeightKg, set.TargetReason));
    }

    [Fact]
    public async Task SaveSets_WithAnUnroundedServedTarget_RoundsItWhenStoringIt()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("unrounded@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 1));
        var sessionId = await StartSessionAsync(client, workoutId);

        // Act
        var response = await client.PutAsJsonAsync(
            $"/api/sessions/{sessionId}/exercises/{bench.Id}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(8, 63.5m)], new ServedTargetRequest(63.498m, 8, ProgressionReason.IncreaseWeight)));

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var set = Assert.Single(await StoredSetsAsync(client, sessionId));
        Assert.Equal(63.5m, set.TargetWeightKg);
    }

    private static async Task<IReadOnlyList<ExportSetDto>> StoredSetsAsync(HttpClient client, Guid sessionId)
    {
        var export = await client.GetFromJsonAsync<UserExportDto>("/api/users/me/export");

        return Assert.Single(export!.Sessions, session => session.Id == sessionId).Sets;
    }

    private static async Task AssertBadRequestAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(code, error?.Code);
    }

    private async Task<HttpClient> CreateClientAsync(string email, TrainingLevel? level = null)
    {
        var accessToken = await _factory.RegisterAndLoginAsync(
            new RegisterRequest(email, "password123", "Ana", null, WeightUnit.Kilograms, level));

        return _factory.CreateBearerClient(accessToken);
    }

    [Fact]
    public async Task EarlyLimit_IsStoredPerSet_FollowsCorrections_AndFeedsTheRecentFailureContext()
    {
        // Arrange
        var (bench, _, _) = await SeedExercisesAsync();
        var client = await CreateClientAsync("ana@example.com");
        var workoutId = await CreateWorkoutAsync(client, new WorkoutExerciseRequest(bench.Id, 3));
        var hardStart = new SessionSetRequest[] { new(5, 100, 0), new(8, 95, 1), new(8, 95, 1) };
        var firstId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, firstId, bench.Id, hardStart);
        (await client.PostAsync($"/api/sessions/{firstId}/finish", null)).EnsureSuccessStatusCode();
        _factory.Time.Advance(TimeSpan.FromDays(2));
        var secondId = await StartSessionAsync(client, workoutId);
        await SaveSetsAsync(client, secondId, bench.Id, new SessionSetRequest(6, 100, 0), new(9, 95, 0), new(5, 95, 0));
        (await client.PostAsync($"/api/sessions/{secondId}/finish", null)).EnsureSuccessStatusCode();

        // Act
        var stored = await FlagsAsync();
        var load = await LoadAsync(client);
        var correction = await client.PutAsJsonAsync(
            $"/api/sessions/{firstId}",
            new CorrectSessionRequest([new(bench.Id, 1, 8, 100, 1)]));
        var corrected = await FlagsAsync();
        var afterCorrection = await LoadAsync(client);

        // Assert
        Assert.Equal([firstId, secondId], FlaggedSets(stored).Select(item => item.Session));
        Assert.All(FlaggedSets(stored), item => Assert.Equal(1, item.Set));
        Assert.Equal(2, load.Baseline.Failures.EarlyLimitSessionCount);
        Assert.Equal(2, Assert.Single(load.ExerciseFailures).Recent.EarlyLimitSessionCount);
        Assert.Equal(HttpStatusCode.NoContent, correction.StatusCode);
        Assert.Equal([secondId], FlaggedSets(corrected).Select(item => item.Session));
        Assert.Equal(1, Assert.Single(afterCorrection.ExerciseFailures).Recent.EarlyLimitSessionCount);
    }

    private static List<(Guid Session, int Set, bool Flagged)> FlaggedSets(List<(Guid Session, int Set, bool Flagged)> sets) =>
        sets.Where(item => item.Flagged).OrderBy(item => item.Session).ToList();

    private async Task<List<(Guid Session, int Set, bool Flagged)>> FlagsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<GymRatDbContext>();
        var sets = await context.SessionSets.AsNoTracking().ToListAsync();

        return sets.Select(set => (set.SessionId, set.SetNumber, set.HitLimitEarly)).ToList();
    }

    private async Task<GymRatService.Service.Progression.TrainingLoadState> LoadAsync(HttpClient client)
    {
        using var scope = _factory.Services.CreateScope();
        var userId = (await scope.ServiceProvider.GetRequiredService<GymRatDbContext>().Users.AsNoTracking().SingleAsync()).Id;

        return await scope.ServiceProvider.GetRequiredService<ITrainingLoadService>().GetTrainingLoadAsync(userId, CancellationToken.None);
    }

    private static SessionSetRequest[] FlatSets() => [new(10, 100, 2), new(10, 100, 2), new(10, 100, 2)];

    private static async Task<ExerciseTargetDto> GetSingleTargetAsync(HttpClient client, Guid workoutId)
    {
        var targets = await client.GetFromJsonAsync<List<ExerciseTargetDto>>($"/api/workouts/{workoutId}/targets");

        return Assert.Single(targets!);
    }

    private async Task<(ExerciseCard Bench, ExerciseCard Curl, ExerciseCard Squat)> SeedExercisesAsync()
    {
        var bench = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Equipment = Equipment.Barbell };
        var curl = new ExerciseCard { Name = "Curl", MainMuscle = MuscleGroup.Biceps, Equipment = Equipment.Dumbbells };
        var squat = new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs, Equipment = Equipment.Barbell };
        await _factory.SeedAsync(context => context.Exercises.AddRange(bench, curl, squat));

        return (bench, curl, squat);
    }

    private static async Task<Guid> CreateWorkoutAsync(HttpClient client, params WorkoutExerciseRequest[] entries)
    {
        var response = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var created = await response.Content.ReadFromJsonAsync<CreateWorkoutResponse>();
        var id = created?.Id ?? throw new InvalidOperationException("Create workout did not return an id.");

        if (entries.Length > 0)
        {
            var replace = await client.PutAsJsonAsync($"/api/workouts/{id}/exercises", new ReplaceWorkoutExercisesRequest(entries));
            replace.EnsureSuccessStatusCode();
        }

        return id;
    }

    private static async Task<Guid> StartSessionAsync(HttpClient client, Guid workoutId)
    {
        var response = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        var created = await response.Content.ReadFromJsonAsync<StartSessionResponse>();

        return created?.Id ?? throw new InvalidOperationException("Start session did not return an id.");
    }

    private static async Task SaveSetsAsync(HttpClient client, Guid sessionId, Guid exerciseId, params SessionSetRequest[] sets)
    {
        var response = await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{exerciseId}/sets", new SaveExerciseSetsRequest(sets));

        response.EnsureSuccessStatusCode();
    }

    private static async Task CompleteSessionAsync(HttpClient client, Guid workoutId, Dictionary<Guid, SessionSetRequest[]> sets)
    {
        var sessionId = await StartSessionAsync(client, workoutId);

        foreach (var (exerciseId, exerciseSets) in sets)
        {
            await SaveSetsAsync(client, sessionId, exerciseId, exerciseSets);
        }

        var finish = await client.PostAsync($"/api/sessions/{sessionId}/finish", null);
        finish.EnsureSuccessStatusCode();
    }
}
