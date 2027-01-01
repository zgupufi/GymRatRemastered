using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Chat;
using GymRatService.Common.DTOs.Coach;
using GymRatService.Common.DTOs.Deloads;
using GymRatService.Common.DTOs.Export;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;
using Microsoft.Extensions.AI;

namespace GymRatService.IntegrationTests.Chat;

public sealed class CoachPatternEndpointsTests : IDisposable
{
    private const string Message = "My bench is stuck";

    private const string FrequentFailure = "8:0,2,2 9:0,2,2 10:0,2,2";

    private const string DecliningAtLimit = "10:2,2,0 10:2,2,0 10:2,2,0 8:2,2,0";

    private const string StalledOnOneSet = "10:2 10:2 10:2 10:2 10:2 10:2";

    private const string StalledAtLimitOnOneSet = "10:0 10:0 10:0 10:0 10:0 10:0";

    private const string RepeatedDeclines = "10:2,2,2 10:2,2,2 10:2,2,2 9:0,0,0 8:0,0,0";

    private readonly GymRatApiFactory _factory = new();
    private readonly ScriptedChatClient _chat = new();

    public CoachPatternEndpointsTests()
    {
        _factory.ChatClient = _chat;
        _factory.Settings["AiCoach:MaximumToolIterations"] = "8";
        _factory.Settings["AiCoach:RateLimitRequests"] = "50";
        _factory.Settings["AiCoach:DailyTokenBudget"] = "500000";
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Targets_ListWhatMayBeProposed_ForEachDetectedPattern()
    {
        // Arrange
        var (client, workoutId, _) = await ArrangeAsync(1, StalledOnOneSet);
        var dumbbell = await SeedAsync("Dumbbell Press", Equipment.Dumbbells);
        var machine = await SeedAsync("Machine Press", Equipment.Barbell);
        await SeedAsync("Cable Fly", Equipment.Cable, MovementPattern.Isolation);
        await SeedAsync("Barbell Row", Equipment.Barbell, MovementPattern.Push, MuscleGroup.Back);

        // Act
        var proposals = await ReadProposalsAsync(client, workoutId);

        // Assert
        Assert.Equal(nameof(CoachPattern.Stalled), proposals!.Value.GetProperty("pattern").GetString());
        Assert.Equal(
            [nameof(CoachChangeType.ShiftReps), nameof(CoachChangeType.SmallerStep), nameof(CoachChangeType.SwapVariant), nameof(CoachChangeType.Deload)],
            proposals.Value.GetProperty("changes").EnumerateArray().Select(entry => entry.GetString()));
        Assert.Equal(
            [machine, dumbbell],
            proposals.Value.GetProperty("variants").EnumerateArray().Select(entry => entry.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task Targets_ListNoProposals_WithoutHistory()
    {
        // Arrange
        var (client, workoutId, _) = await ArrangeAsync(3, string.Empty);

        // Act
        var proposals = await ReadProposalsAsync(client, workoutId);

        // Assert
        Assert.Null(proposals);
    }

    [Fact]
    public async Task Targets_ListNoProposals_WhileTheEngineIsAlreadyResponding()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, "10:2,2,0 10:2,2,0 10:2,2,0 10:2,2,0 10:2,2,0");

        // Act
        var proposals = await ReadProposalsAsync(client, workoutId);
        var result = await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, targetSets = 2 });

        // Assert
        Assert.Null(proposals);
        Assert.Equal(ErrorCodes.CoachNoDetectedPattern, result.Error);
        Assert.Empty(result.Reply.Suggestions);
    }

    [Fact]
    public async Task Propose_ReturnsACardWithTheEvidence_AndApplyRaisesTheTargetEffort_ForFrequentFailure()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, FrequentFailure);

        // Act
        var result = await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, rirMin = 2 });
        var card = Assert.Single(result.Reply.Suggestions);
        var listed = Assert.Single((await client.GetFromJsonAsync<PagedResult<CoachSuggestionDto>>("/api/coach/suggestions"))!.Items);
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        Assert.Equal(
            (CoachProposalBasis.Pattern, CoachPattern.FrequentFailure, (int?)2, (int?)null, (int?)1, (int?)3),
            (card.Basis, card.Pattern, card.RirMin, card.RirMax, card.CurrentRirMin, card.CurrentRirMax));
        Assert.Null(card.UserMessage);
        Assert.Equal((3, 9, 28, false), (card.Evidence!.FailureSets, card.Evidence.SetsWithEffort, card.Evidence.FailureWindowDays, card.Evidence.RisingLoad));
        Assert.NotNull(card.Evidence.Confidence);
        Assert.Equal(card.Evidence, listed.Evidence);
        Assert.Equal(HttpStatusCode.NoContent, apply.StatusCode);
        var entry = await ReadEntryAsync(client, workoutId);
        Assert.Equal((2, 3, 3), (entry.RirMin, entry.RirMax, entry.TargetSets));
    }

    [Theory]
    [InlineData("""{"targetSets":2}""")]
    [InlineData("""{"rirMin":3}""")]
    [InlineData("""{"rirMin":2,"targetSets":2}""")]
    [InlineData("""{"rirMin":0}""")]
    public async Task Propose_RejectsAChangeThePatternDoesNotSupport_UnlessTheUserAskedForIt(string change)
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, FrequentFailure);

        // Act
        var rejected = await ProposeAsync(client, "propose_exercise_change", Arguments(change, workoutId, bench, false));
        var requested = await ProposeAsync(client, "propose_exercise_change", Arguments(change, workoutId, bench, true));

        // Assert
        Assert.Equal(ErrorCodes.CoachChangeNotSupported, rejected.Error);
        Assert.Empty(rejected.Reply.Suggestions);
        var card = Assert.Single(requested.Reply.Suggestions);
        Assert.Equal((CoachProposalBasis.UserRequest, (CoachPattern?)null, Message), (card.Basis, card.Pattern, card.UserMessage));
        Assert.NotNull(card.Evidence);
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);
        Assert.Equal(HttpStatusCode.NoContent, apply.StatusCode);
    }

    [Theory]
    [InlineData("""{"rirMin":3,"rirMax":2}""")]
    [InlineData("""{"rirMin":1,"rirMax":3}""")]
    public async Task Propose_RejectsAnInvalidEffortZone_EvenWhenTheUserAsked(string change)
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, FrequentFailure);

        // Act
        var result = await ProposeAsync(client, "propose_exercise_change", Arguments(change, workoutId, bench, true));

        // Assert
        Assert.Equal(ErrorCodes.CoachSuggestionInvalidChange, result.Error);
        Assert.Empty(result.Reply.Suggestions);
    }

    [Theory]
    [InlineData("propose_exercise_change", """{"rirMin":4}""")]
    [InlineData("propose_exercise_change", """{"rirMax":-1}""")]
    [InlineData("propose_exercise_swap", """{"variantExerciseId":"00000000-0000-0000-0000-000000000000"}""")]
    public async Task Propose_ReturnsValidationErrors_ForOutOfRangeArguments(string tool, string change)
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, string.Empty);

        // Act
        var result = await ProposeAsync(client, tool, Arguments(change, workoutId, bench, true));

        // Assert
        Assert.NotNull(result.Error);
        Assert.Empty(result.Reply.Suggestions);
    }

    [Fact]
    public async Task ProposeDeload_ReturnsValidationErrors_ForAnEmptyExercise()
    {
        // Arrange
        var (client, workoutId, _) = await ArrangeAsync(3, string.Empty);

        // Act
        var result = await ProposeAsync(client, "propose_deload", new { workoutId, exerciseId = Guid.Empty });

        // Assert
        Assert.NotNull(result.Error);
        Assert.Empty(result.Reply.Suggestions);
    }

    [Fact]
    public async Task Apply_ExpiresAPatternProposal_WhenThePatternIsGone()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, FrequentFailure);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, rirMin = 2 })).Reply.Suggestions);
        await LogAsync(client, workoutId, bench, "11:2,2,2 12:2,2,2");

        // Act
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);
        var again = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        await AssertErrorAsync(apply, ErrorCodes.CoachSuggestionOutdated);
        await AssertErrorAsync(again, ErrorCodes.CoachSuggestionNotPending);
        Assert.Equal(1, (await ReadEntryAsync(client, workoutId)).RirMin);
    }

    [Fact]
    public async Task Apply_ReturnsStale_WhenTheEffortZoneChangedAfterTheProposal()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, FrequentFailure);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, rirMin = 2 })).Reply.Suggestions);
        await ReplaceAsync(client, workoutId, new WorkoutExerciseRequest(bench, 3, RirMin: 0, RirMax: 3));

        // Act
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        await AssertErrorAsync(apply, ErrorCodes.CoachSuggestionStale);
    }

    [Fact]
    public async Task Apply_RemovesOneSet_ForADeclineAtTheLimit()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, DecliningAtLimit);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, targetSets = 2 })).Reply.Suggestions);

        // Act
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        Assert.Equal((CoachProposalBasis.Pattern, CoachPattern.DecliningAtLimit), (card.Basis, card.Pattern));
        Assert.Equal(HttpStatusCode.NoContent, apply.StatusCode);
        Assert.Equal(2, (await ReadEntryAsync(client, workoutId)).TargetSets);
    }

    [Theory]
    [InlineData(StalledOnOneSet, """{"weightStep":2}""", CoachPattern.Stalled)]
    [InlineData(StalledOnOneSet, """{"repsMin":6,"repsMax":10}""", CoachPattern.Stalled)]
    [InlineData(StalledAtLimitOnOneSet, """{"repsMin":6}""", CoachPattern.StalledAtLimit)]
    [InlineData(StalledAtLimitOnOneSet, """{"rirMin":2}""", CoachPattern.StalledAtLimit)]
    public async Task Apply_MakesTheBoundedChange_ForAStall(string history, string change, CoachPattern pattern)
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(1, history);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_change", Arguments(change, workoutId, bench, false))).Reply.Suggestions);

        // Act
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        Assert.Equal((CoachProposalBasis.Pattern, pattern), (card.Basis, card.Pattern));
        Assert.Equal(HttpStatusCode.NoContent, apply.StatusCode);
    }

    [Fact]
    public async Task Apply_SwapsTheExerciseForTheVariant_KeepingItsSettingsAndUsingTheStepOfItsEquipment()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(1, StalledOnOneSet);
        var dumbbell = await SeedAsync("Dumbbell Press", Equipment.Dumbbells);

        // Act
        var result = await ProposeAsync(client, "propose_exercise_swap", new { workoutId, exerciseId = bench, variantExerciseId = dumbbell });
        var card = Assert.Single(result.Reply.Suggestions);
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        Assert.Equal(
            (SuggestionKind.SwapExercise, CoachProposalBasis.Pattern, CoachPattern.Stalled, (Guid?)bench, "Bench Press", (Guid?)dumbbell, "Dumbbell Press", (decimal?)null, (decimal?)2.5m),
            (card.Kind, card.Basis, card.Pattern, card.ExerciseId, card.ExerciseName, card.NewExerciseId, card.NewExerciseName, card.WeightStepKg, card.CurrentWeightStepKg));
        Assert.Equal(HttpStatusCode.NoContent, apply.StatusCode);
        var entry = await ReadEntryAsync(client, workoutId);
        Assert.Equal((dumbbell, 1, 8, 12, 2m, 1, 3), (entry.Exercise.Id, entry.TargetSets, entry.RepsMin, entry.RepsMax, entry.WeightStepKg, entry.RirMin, entry.RirMax));
        var export = await client.GetFromJsonAsync<UserExportDto>("/api/users/me/export");
        var exported = Assert.Single(export!.CoachSuggestions);
        Assert.Equal((dumbbell, "Dumbbell Press", CoachProposalBasis.Pattern, CoachPattern.Stalled), (exported.NewExerciseId, exported.NewExerciseName, exported.Basis, exported.Pattern));
        Assert.Equal(card.Evidence, exported.Evidence);
    }

    [Fact]
    public async Task ProposeSwap_RejectsAnExerciseThatIsNotACatalogVariant()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(1, StalledOnOneSet);
        var fly = await SeedAsync("Cable Fly", Equipment.Cable, MovementPattern.Isolation);
        var row = await SeedAsync("Barbell Row", Equipment.Barbell, MovementPattern.Push, MuscleGroup.Back);
        var custom = await client.PostAsJsonAsync("/api/exercises", new { name = "My Press", mainMuscle = "Chest", equipment = "Barbell" });
        custom.EnsureSuccessStatusCode();
        var customId = (await custom.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // Act
        var errors = new List<string?>();
        foreach (var variantExerciseId in new[] { fly, row, bench, customId, Guid.CreateVersion7() })
        {
            errors.Add((await ProposeAsync(client, "propose_exercise_swap", new { workoutId, exerciseId = bench, variantExerciseId, requestQuote = Message })).Error);
        }

        // Assert
        Assert.All(errors, error => Assert.Equal(ErrorCodes.CoachInvalidVariant, error));
    }

    [Fact]
    public async Task ProposeSwap_NeedsAStallOrARequestFromTheUser()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, string.Empty);
        var press = await SeedAsync("Machine Press", Equipment.Barbell);

        // Act
        var rejected = await ProposeAsync(client, "propose_exercise_swap", new { workoutId, exerciseId = bench, variantExerciseId = press });
        var requested = await ProposeAsync(client, "propose_exercise_swap", new { workoutId, exerciseId = bench, variantExerciseId = press, requestQuote = Message });
        var card = Assert.Single(requested.Reply.Suggestions);
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        Assert.Equal(ErrorCodes.CoachNoDetectedPattern, rejected.Error);
        Assert.Equal((CoachProposalBasis.UserRequest, Message, (decimal?)null), (card.Basis, card.UserMessage, card.WeightStepKg));
        Assert.Equal(HttpStatusCode.NoContent, apply.StatusCode);
        Assert.Equal(press, (await ReadEntryAsync(client, workoutId)).Exercise.Id);
    }

    [Fact]
    public async Task ApplySwap_ReturnsStale_WhenTheVariantJoinedTheWorkout()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, string.Empty);
        var press = await SeedAsync("Machine Press", Equipment.Barbell);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_swap", new { workoutId, exerciseId = bench, variantExerciseId = press, requestQuote = Message })).Reply.Suggestions);
        await ReplaceAsync(client, workoutId, new WorkoutExerciseRequest(bench, 3), new WorkoutExerciseRequest(press, 3));

        // Act
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        await AssertErrorAsync(apply, ErrorCodes.CoachSuggestionStale);
    }

    [Fact]
    public async Task ApplySwap_ExpiresAPatternSwap_WhenTheStallIsGone()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(1, StalledOnOneSet);
        var press = await SeedAsync("Machine Press", Equipment.Barbell);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_swap", new { workoutId, exerciseId = bench, variantExerciseId = press })).Reply.Suggestions);
        await LogAsync(client, workoutId, bench, "11:2 12:2");

        // Act
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        await AssertErrorAsync(apply, ErrorCodes.CoachSuggestionOutdated);
        Assert.Equal(bench, (await ReadEntryAsync(client, workoutId)).Exercise.Id);
    }

    [Fact]
    public async Task ProposeDeload_ShowsTheOfferOnTheCard_AndApplyStartsIt()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, RepeatedDeclines);
        _factory.Time.Advance(TimeSpan.FromHours(1));
        var proposals = await ReadProposalsAsync(client, workoutId);

        // Act
        var card = Assert.Single((await ProposeAsync(client, "propose_deload", new { workoutId, exerciseId = bench })).Reply.Suggestions);
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        Assert.Contains(nameof(CoachChangeType.Deload), proposals!.Value.GetProperty("changes").EnumerateArray().Select(entry => entry.GetString()));
        Assert.Equal((SuggestionKind.Deload, CoachProposalBasis.Pattern, CoachPattern.DeloadOffered, (int?)3), (card.Kind, card.Basis, card.Pattern, card.CurrentTargetSets));
        Assert.Equal(DeloadTrigger.RepeatedDeclines, card.Evidence!.Deload!.Trigger);
        Assert.Equal(HttpStatusCode.NoContent, apply.StatusCode);
        var deloads = await client.GetFromJsonAsync<PagedResult<DeloadDto>>("/api/deloads");
        Assert.Equal(bench, Assert.Single(deloads!.Items).ExerciseId);
        Assert.Equal(3, (await ReadEntryAsync(client, workoutId)).TargetSets);
    }

    [Fact]
    public async Task ProposeDeload_ReturnsNotOffered_WithoutAnOffer()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, FrequentFailure);

        // Act
        var result = await ProposeAsync(client, "propose_deload", new { workoutId, exerciseId = bench });

        // Assert
        Assert.Equal(ErrorCodes.DeloadNotOffered, result.Error);
        Assert.Empty(result.Reply.Suggestions);
    }

    [Fact]
    public async Task ApplyDeload_ExpiresTheCard_WhenTheOfferWasAlreadyTakenInTheApp()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, RepeatedDeclines);
        _factory.Time.Advance(TimeSpan.FromHours(1));
        var card = Assert.Single((await ProposeAsync(client, "propose_deload", new { workoutId, exerciseId = bench })).Reply.Suggestions);
        (await client.PostAsJsonAsync("/api/deloads", new DeloadOfferRequest(workoutId, bench))).EnsureSuccessStatusCode();

        // Act
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        await AssertErrorAsync(apply, ErrorCodes.CoachSuggestionOutdated);
    }

    [Fact]
    public async Task ApplyDeload_ReturnsExerciseNotInWorkout_WhenTheExerciseWasRemoved()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, RepeatedDeclines);
        _factory.Time.Advance(TimeSpan.FromHours(1));
        var card = Assert.Single((await ProposeAsync(client, "propose_deload", new { workoutId, exerciseId = bench })).Reply.Suggestions);
        await ReplaceAsync(client, workoutId);

        // Act
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        await AssertErrorAsync(apply, ErrorCodes.CoachSuggestionExerciseNotInWorkout);
    }

    [Theory]
    [InlineData(4, "10:2,2,0,2 10:2,2,0,2 10:2,2,0,2 10:2,2,0,2", """{"targetSets":3}""")]
    [InlineData(1, StalledAtLimitOnOneSet, """{"repsMin":4,"repsMax":16}""")]
    [InlineData(3, FrequentFailure, """{"rirMin":2}""")]
    public async Task Propose_FindsNoPatternAfterAnAppliedChange_UntilTheExerciseIsTrainedAgain(int plannedSets, string history, string change)
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(plannedSets, history);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_change", Arguments(change, workoutId, bench, false))).Reply.Suggestions);
        (await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null)).EnsureSuccessStatusCode();
        var entry = await ReadEntryAsync(client, workoutId);
        var next = new { workoutId, exerciseId = bench, rirMin = entry.RirMin + 1, rirMax = 3 };

        // Act
        var proposals = await ReadProposalsAsync(client, workoutId);
        var again = await ProposeAsync(client, "propose_exercise_change", next);

        // Assert
        Assert.Null(proposals);
        Assert.Equal(ErrorCodes.CoachNoDetectedPattern, again.Error);
        Assert.Empty(again.Reply.Suggestions);
    }

    [Fact]
    public async Task Propose_ReadsThePatternAgain_OnceTheExerciseIsTrainedAfterAnAppliedChange()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, FrequentFailure);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, rirMin = 2 })).Reply.Suggestions);
        (await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null)).EnsureSuccessStatusCode();
        for (var session = 0; session < 3; session++)
        {
            await LogAsync(client, workoutId, bench, "10:0,2,2");
        }

        // Act
        var result = await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, rirMin = 3 });

        // Assert
        Assert.Equal(CoachProposalBasis.Pattern, Assert.Single(result.Reply.Suggestions).Basis);
    }

    [Fact]
    public async Task Apply_ExpiresAPendingPatternSwap_AfterAnotherPatternChangeOfTheExercise()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(1, StalledOnOneSet);
        var press = await SeedAsync("Machine Press", Equipment.Barbell);
        var swap = Assert.Single((await ProposeAsync(client, "propose_exercise_swap", new { workoutId, exerciseId = bench, variantExerciseId = press })).Reply.Suggestions);
        var step = Assert.Single((await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, weightStep = 2 })).Reply.Suggestions);
        (await client.PostAsync($"/api/coach/suggestions/{step.Id}/apply", null)).EnsureSuccessStatusCode();

        // Act
        var apply = await client.PostAsync($"/api/coach/suggestions/{swap.Id}/apply", null);

        // Assert
        await AssertErrorAsync(apply, ErrorCodes.CoachSuggestionStale);
    }

    [Fact]
    public async Task ProposeSwap_FindsNoPatternForTheVariant_RightAfterASwap()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(1, StalledOnOneSet);
        var press = await SeedAsync("Machine Press", Equipment.Barbell);
        var other = await SeedAsync("Smith Press", Equipment.Barbell);
        await ReplaceAsync(client, workoutId, new WorkoutExerciseRequest(press, 1));
        await LogAsync(client, workoutId, press, StalledOnOneSet);
        await ReplaceAsync(client, workoutId, new WorkoutExerciseRequest(bench, 1));
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_swap", new { workoutId, exerciseId = bench, variantExerciseId = press })).Reply.Suggestions);
        (await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null)).EnsureSuccessStatusCode();

        // Act
        var result = await ProposeAsync(client, "propose_exercise_swap", new { workoutId, exerciseId = press, variantExerciseId = other });

        // Assert
        Assert.Equal(ErrorCodes.CoachNoDetectedPattern, result.Error);
    }

    [Fact]
    public async Task Propose_KeepsOnlyTheDeloadOffered_AfterAnAppliedEffortChangeOnOneSet()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(1, StalledAtLimitOnOneSet);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_change", Arguments("""{"rirMin":2}""", workoutId, bench, false))).Reply.Suggestions);
        (await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null)).EnsureSuccessStatusCode();

        // Act
        var proposals = await ReadProposalsAsync(client, workoutId);
        var again = await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, rirMin = 3, rirMax = 3 });

        // Assert
        Assert.Equal(nameof(CoachPattern.DeloadOffered), proposals!.Value.GetProperty("pattern").GetString());
        Assert.Equal([nameof(CoachChangeType.Deload)], proposals.Value.GetProperty("changes").EnumerateArray().Select(change => change.GetString()));
        Assert.Equal(ErrorCodes.CoachNoDetectedPattern, again.Error);
    }

    [Fact]
    public async Task Propose_ReleasesARevertedExerciseByItsOwnTraining_AfterAnAppliedSwap()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(1, StalledOnOneSet);
        var press = await SeedAsync("Machine Press", Equipment.Barbell);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_swap", new { workoutId, exerciseId = bench, variantExerciseId = press })).Reply.Suggestions);
        (await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null)).EnsureSuccessStatusCode();
        await ReplaceAsync(client, workoutId, new WorkoutExerciseRequest(bench, 1));

        // Act
        var reverted = await ReadProposalsAsync(client, workoutId);
        for (var session = 0; session < 3; session++)
        {
            await LogAsync(client, workoutId, bench, "10:2");
        }
        var trained = await ReadProposalsAsync(client, workoutId);

        // Assert
        Assert.Equal(nameof(CoachPattern.DeloadOffered), reverted!.Value.GetProperty("pattern").GetString());
        Assert.Equal([nameof(CoachChangeType.Deload)], reverted.Value.GetProperty("changes").EnumerateArray().Select(change => change.GetString()));
        Assert.Equal(nameof(CoachPattern.Stalled), trained!.Value.GetProperty("pattern").GetString());
    }

    [Fact]
    public async Task Propose_CutsALongMessageAndRationaleBetweenCharacters()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, string.Empty);
        var message = new string('a', 298) + "\U0001F4AA more";
        var rationale = new string('b', 499) + "\U0001F4AA more";
        _chat.Script = (messages, _) => ToolResults(messages).Any()
            ? ScriptedChatClient.Reply("Done.")
            : ScriptedChatClient.CallTool("propose_exercise_change", new { workoutId, exerciseId = bench, targetSets = 4, requestQuote = message, rationale });

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest(message, null));

        // Assert
        var card = Assert.Single((await response.Content.ReadFromJsonAsync<ChatMessageResponse>())!.Suggestions);
        Assert.Equal(new string('a', 298) + "…", card.UserMessage);
        Assert.Equal(new string('b', 499), card.Rationale);
    }

    [Fact]
    public async Task ProposeReplacement_NeedsARequestFromTheUser_AndShowsTheirMessage()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, string.Empty);
        var exercises = new[] { new { exerciseId = bench, targetSets = 5 } };
        var longMessage = new string('a', 400);

        // Act
        var rejected = await ProposeAsync(client, "propose_workout_replacement", new { workoutId, exercises });
        var requested = await ProposeAsync(client, "propose_workout_replacement", new { workoutId, exercises, requestQuote = longMessage }, longMessage);

        // Assert
        Assert.Equal(ErrorCodes.CoachUserRequestRequired, rejected.Error);
        Assert.Empty(rejected.Reply.Suggestions);
        var card = Assert.Single(requested.Reply.Suggestions);
        Assert.Equal((CoachProposalBasis.UserRequest, new string('a', 299) + "…"), (card.Basis, card.UserMessage));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Propose_WaitsForThreeSessions_AfterAnAppliedChange(int sessions)
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, FrequentFailure);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, rirMin = 2 })).Reply.Suggestions);
        (await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null)).EnsureSuccessStatusCode();
        for (var session = 0; session < sessions; session++)
        {
            await LogAsync(client, workoutId, bench, "10:0,2,2");
        }

        // Act
        var result = await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, rirMin = 3 });

        // Assert
        Assert.Equal(ErrorCodes.CoachNoDetectedPattern, result.Error);
    }

    [Fact]
    public async Task ApplySwap_StillWorks_AfterTheDeloadCardWasApplied()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, RepeatedDeclines);
        await LogWithAcheAsync(client, workoutId, bench, 2);
        var press = await SeedAsync("Machine Press", Equipment.Barbell);
        _factory.Time.Advance(TimeSpan.FromHours(1));
        var deload = Assert.Single((await ProposeAsync(client, "propose_deload", new { workoutId, exerciseId = bench })).Reply.Suggestions);
        var swap = Assert.Single((await ProposeAsync(client, "propose_exercise_swap", new { workoutId, exerciseId = bench, variantExerciseId = press })).Reply.Suggestions);

        // Act
        var deloaded = await client.PostAsync($"/api/coach/suggestions/{deload.Id}/apply", null);
        var swapped = await client.PostAsync($"/api/coach/suggestions/{swap.Id}/apply", null);

        // Assert
        Assert.Equal(CoachProposalBasis.Pattern, swap.Basis);
        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (deloaded.StatusCode, swapped.StatusCode));
    }

    [Fact]
    public async Task Dismiss_LeavesTheChangeOutUntilTheExerciseIsTrained_AndGetTargetsShowsTheCard()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, FrequentFailure);
        var change = new { workoutId, exerciseId = bench, rirMin = 2 };
        var replaced = Assert.Single((await ProposeAsync(client, "propose_exercise_change", change)).Reply.Suggestions);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_change", change)).Reply.Suggestions);
        _factory.Time.Advance(TimeSpan.FromMinutes(1));

        // Act
        var dismiss = await client.PostAsync($"/api/coach/suggestions/{card.Id}/dismiss", null);
        var again = await client.PostAsync($"/api/coach/suggestions/{card.Id}/dismiss", null);
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);
        var proposals = await ReadProposalsAsync(client, workoutId);
        var exercise = await ReadExerciseStateAsync(client, workoutId);
        var unasked = await ProposeAsync(client, "propose_exercise_change", change);
        _factory.Time.Advance(TimeSpan.FromMinutes(1));
        await LogAsync(client, workoutId, bench, "10:0,2,2");
        var trained = await ReadProposalsAsync(client, workoutId);

        // Assert
        Assert.NotEqual(replaced.Id, card.Id);
        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (dismiss.StatusCode, again.StatusCode));
        await AssertErrorAsync(apply, ErrorCodes.CoachSuggestionNotPending);
        Assert.Null(proposals);
        Assert.Equal(ErrorCodes.CoachChangeNotSupported, unasked.Error);
        Assert.Equal(
            [("Dismissed", "reps in reserve 1-3 to 2-3"), ("Expired", "reps in reserve 1-3 to 2-3")],
            exercise.GetProperty("recentCards").EnumerateArray()
                .Select(entry => (entry.GetProperty("status").GetString()!, entry.GetProperty("change").GetString()!)));
        Assert.NotNull(trained);
    }

    [Fact]
    public async Task Dismiss_ReturnsNotPending_ForAnAppliedCard()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, FrequentFailure);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, rirMin = 2 })).Reply.Suggestions);
        (await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null)).EnsureSuccessStatusCode();

        // Act
        var dismiss = await client.PostAsync($"/api/coach/suggestions/{card.Id}/dismiss", null);

        // Assert
        await AssertErrorAsync(dismiss, ErrorCodes.CoachSuggestionNotPending);
    }

    [Fact]
    public async Task Apply_ReturnsNotPending_AfterTheCardExpired()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, FrequentFailure);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, rirMin = 2 })).Reply.Suggestions);
        _factory.Time.Advance(TimeSpan.FromDays(8));
        var login = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest("ana@example.com", "password123"));
        client = _factory.CreateBearerClient((await login.Content.ReadFromJsonAsync<LoginResponse>())!.AccessToken);

        // Act
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        await AssertErrorAsync(apply, ErrorCodes.CoachSuggestionNotPending);
    }

    [Fact]
    public async Task Apply_DoesNotMarkTheStepAsChosen_WhenTheCardRepeatsTheCurrentStep()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, string.Empty);
        var step = (await ReadEntryAsync(client, workoutId)).WeightStepKg;
        var change = new { workoutId, exerciseId = bench, targetSets = 4, weightStep = step, requestQuote = Message };
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_change", change)).Reply.Suggestions);

        // Act
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, apply.StatusCode);
        Assert.Null(card.WeightStepKg);
        DateTimeOffset? chosenAt = DateTimeOffset.MaxValue;
        await _factory.SeedAsync(context => chosenAt = context.WorkoutExercises.Single().WeightStepChosenAt);
        Assert.Null(chosenAt);
    }

    [Theory]
    [InlineData("give me ONE more   set", true)]
    [InlineData("please remove a set", false)]
    [InlineData("Shall I add a set for you?", false)]
    [InlineData("Push.", false)]
    public async Task Propose_AcceptsOnlyWordsTheUserWroteInThisChat(string quote, bool accepted)
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, string.Empty);
        var history = new[]
        {
            new ChatHistoryItem(GymRatService.Common.Enums.ChatRole.User, "Give me one more set of bench."),
            new ChatHistoryItem(GymRatService.Common.Enums.ChatRole.Assistant, "Shall I add a set for you? In which workout?"),
        };
        _chat.Script = (messages, _) => ToolResults(messages).Any()
            ? ScriptedChatClient.Reply("Done.")
            : ScriptedChatClient.CallTool("propose_exercise_change", new { workoutId, exerciseId = bench, targetSets = 4, requestQuote = quote, rationale = "Asked." });

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Push.", history));

        // Assert
        var reply = (await response.Content.ReadFromJsonAsync<ChatMessageResponse>())!;
        Assert.Equal(accepted ? [quote] : [], reply.Suggestions.Select(card => card.UserMessage!));
    }

    [Fact]
    public async Task ProposeDeletion_NeedsARequestFromTheUser_AndShowsTheirWords()
    {
        // Arrange
        var (client, workoutId, _) = await ArrangeAsync(3, string.Empty);

        // Act
        var rejected = await ProposeAsync(client, "propose_workout_deletion", new { workoutId });
        var requested = await ProposeAsync(client, "propose_workout_deletion", new { workoutId, requestQuote = Message });

        // Assert
        Assert.Equal(ErrorCodes.CoachUserRequestRequired, rejected.Error);
        Assert.Empty(rejected.Reply.Suggestions);
        var card = Assert.Single(requested.Reply.Suggestions);
        Assert.Equal((CoachProposalBasis.UserRequest, Message), (card.Basis, card.UserMessage));
    }

    [Fact]
    public async Task Coach_SpeaksPounds_AndItsStepCardHoldsAfterApply()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(1, StalledOnOneSet, WeightUnit.Pounds);

        // Act
        var before = await ReadExerciseStateAsync(client, workoutId);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, weightStep = 2.5 })).Reply.Suggestions);
        var apply = await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null);
        var after = await ReadExerciseStateAsync(client, workoutId);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, apply.StatusCode);
        var target = before.GetProperty("target");
        Assert.Equal((5m, 220.5m), (target.GetProperty("weightStepLb").GetDecimal(), target.GetProperty("lastWeightLb").GetDecimal()));
        Assert.False(target.TryGetProperty("weightStepKg", out _));
        Assert.Equal(2.5m, before.GetProperty("proposals").GetProperty("smallerStepLb").GetDecimal());
        Assert.Contains("220.5lb", before.GetProperty("trend").GetProperty("comparedOldestFirst")[0].GetString());
        Assert.Equal((1.134m, 2.268m), (card.WeightStepKg, card.CurrentWeightStepKg));
        Assert.Equal(2.5m, after.GetProperty("target").GetProperty("weightStepLb").GetDecimal());
        Assert.Equal("weight step 5 to 2.5 lb", after.GetProperty("recentCards")[0].GetProperty("change").GetString());
        Assert.Contains(_chat.Calls[0], message => message.Role == Microsoft.Extensions.AI.ChatRole.System && message.Text.Contains("in lb"));
    }

    [Fact]
    public async Task Coach_GivesAPoundsUserPoundsEverywhere()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, "10:2", WeightUnit.Pounds);
        _chat.Script = (messages, _) => ToolResults(messages).Count() switch
        {
            0 => ScriptedChatClient.CallTool("get_workout", new { workoutId }),
            1 => ScriptedChatClient.CallTool("get_exercise_history", new { exerciseId = bench }),
            _ => ScriptedChatClient.Reply("Done."),
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("What did I lift?", null));

        // Assert
        response.EnsureSuccessStatusCode();
        var results = ToolResults(_chat.Calls[^1]).Select(result => ScriptedChatClient.ToElement(result).GetRawText()).ToList();
        Assert.DoesNotContain("weightStep", results[0]);
        Assert.Contains("\"weightLb\":220.5", results[1]);
    }

    [Fact]
    public async Task ProposeChange_RefusesTheStepThePoundsUserAlreadyHas()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(3, string.Empty, WeightUnit.Pounds);

        // Act
        var result = await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, weightStep = 5, requestQuote = Message });

        // Assert
        Assert.Equal(ErrorCodes.CoachSuggestionInvalidChange, result.Error);
    }

    [Theory]
    [InlineData(WeightUnit.Kilograms, "weight step in kg (0.5, 1, 1.25, 2, 2.5 or 5)")]
    [InlineData(WeightUnit.Pounds, "weight step in lb (1, 2.5, 5 or 10)")]
    public async Task ProposeChange_ListsTheStepsOfTheUsersUnit(WeightUnit unit, string expected)
    {
        // Arrange
        var (client, _, _) = await ArrangeAsync(3, string.Empty, unit);
        IList<AITool>? tools = null;
        _chat.Script = (_, options) =>
        {
            tools = options?.Tools;
            return ScriptedChatClient.Reply("Hi.");
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("Hello", null));

        // Assert
        response.EnsureSuccessStatusCode();
        Assert.Contains(expected, tools!.Single(tool => tool.Name == "propose_exercise_change").Description);
    }

    [Fact]
    public async Task GetTargets_OffersHalfAKilogramAsTheStepBelowOne()
    {
        // Arrange
        var (client, workoutId, bench) = await ArrangeAsync(1, StalledOnOneSet);
        var card = Assert.Single((await ProposeAsync(client, "propose_exercise_change", new { workoutId, exerciseId = bench, weightStep = 1, requestQuote = Message })).Reply.Suggestions);
        (await client.PostAsync($"/api/coach/suggestions/{card.Id}/apply", null)).EnsureSuccessStatusCode();
        _factory.Time.Advance(TimeSpan.FromMinutes(1));
        for (var session = 0; session < 3; session++)
        {
            await LogAsync(client, workoutId, bench, "10:2");
        }

        // Act
        var proposals = await ReadProposalsAsync(client, workoutId);

        // Assert
        Assert.Equal(0.5m, proposals!.Value.GetProperty("smallerStepKg").GetDecimal());
    }

    private static Dictionary<string, object> Arguments(string change, Guid workoutId, Guid exerciseId, bool userRequested)
    {
        var arguments = JsonDocument.Parse(change).RootElement.EnumerateObject()
            .ToDictionary(property => property.Name, property => (object)property.Value.Clone());
        arguments["workoutId"] = workoutId;
        arguments["exerciseId"] = exerciseId;
        arguments["requestQuote"] = userRequested ? Message : string.Empty;

        return arguments;
    }

    private async Task<(ChatMessageResponse Reply, string? Error)> ProposeAsync(
        HttpClient client, string tool, object change, string message = Message)
    {
        var arguments = JsonSerializer.SerializeToElement(change).EnumerateObject()
            .ToDictionary(property => property.Name, property => (object)property.Value.Clone());
        arguments["rationale"] = "Because.";
        _chat.Script = (messages, _) => ToolResults(messages).Any()
            ? ScriptedChatClient.Reply("Done.")
            : ScriptedChatClient.CallTool(tool, arguments);

        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest(message, null));
        response.EnsureSuccessStatusCode();
        var reply = (await response.Content.ReadFromJsonAsync<ChatMessageResponse>())!;
        var result = ScriptedChatClient.ToElement(ToolResults(_chat.Calls[^1]).Last());
        var error = result.ValueKind == JsonValueKind.Object && result.TryGetProperty("error", out var value)
            ? value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText()
            : reply.Suggestions.Count == 0 ? result.GetRawText() : null;

        return (reply, error);
    }

    private static IEnumerable<object?> ToolResults(IEnumerable<ChatMessage> messages) => ScriptedChatClient.ToolResults(messages);

    private async Task<JsonElement?> ReadProposalsAsync(HttpClient client, Guid workoutId) =>
        (await ReadExerciseStateAsync(client, workoutId)).TryGetProperty("proposals", out var proposals) ? proposals : null;

    private async Task<JsonElement> ReadExerciseStateAsync(HttpClient client, Guid workoutId)
    {
        _chat.Script = (messages, _) => ToolResults(messages).Any()
            ? ScriptedChatClient.Reply("Done.")
            : ScriptedChatClient.CallTool("get_targets", new { workoutId });

        var response = await client.PostAsJsonAsync("/api/chat/messages", new ChatMessageRequest("How am I doing?", null));
        response.EnsureSuccessStatusCode();

        using var state = JsonDocument.Parse(ScriptedChatClient.LastToolResult(_chat.Calls[^1]).GetString()!);

        return state.RootElement.GetProperty("exercises")[0].Clone();
    }

    private async Task<(HttpClient Client, Guid WorkoutId, Guid ExerciseId)> ArrangeAsync(
        int plannedSets, string history, WeightUnit unit = WeightUnit.Kilograms)
    {
        await _factory.SeedAsync(_ => { });
        var bench = await SeedAsync("Bench Press", Equipment.Barbell);
        var token = await _factory.RegisterAndLoginAsync(new RegisterRequest("ana@example.com", "password123", "Ana", null, unit));
        var client = _factory.CreateBearerClient(token);
        var created = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Push"));
        var workoutId = (await created.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
        await ReplaceAsync(client, workoutId, new WorkoutExerciseRequest(bench, plannedSets));
        await LogAsync(client, workoutId, bench, history);

        return (client, workoutId, bench);
    }

    private async Task<Guid> SeedAsync(
        string name, Equipment equipment, MovementPattern pattern = MovementPattern.Push, MuscleGroup muscle = MuscleGroup.Chest)
    {
        var exercise = new ExerciseCard { Name = name, MainMuscle = muscle, Equipment = equipment, MovementPattern = pattern };
        await _factory.SeedAsync(context => context.Exercises.Add(exercise));

        return exercise.Id;
    }

    private static async Task LogAsync(HttpClient client, Guid workoutId, Guid exerciseId, string history)
    {
        foreach (var session in history.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = session.Split(':');
            var sets = parts[1].Split(',')
                .Select(reserve => new SessionSetRequest(int.Parse(parts[0]), 100, int.Parse(reserve)))
                .ToArray();
            var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
            var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
            (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{exerciseId}/sets", new SaveExerciseSetsRequest(sets))).EnsureSuccessStatusCode();
            (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();
        }
    }

    private async Task LogWithAcheAsync(HttpClient client, Guid workoutId, Guid exerciseId, int count)
    {
        for (var session = 0; session < count; session++)
        {
            var started = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
            var sessionId = (await started.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
            var sets = Enumerable.Range(0, 3).Select(_ => new SessionSetRequest(8, 100, 0)).ToArray();
            (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{exerciseId}/sets", new SaveExerciseSetsRequest(sets))).EnsureSuccessStatusCode();
            (await client.PostAsync($"/api/sessions/{sessionId}/finish", null)).EnsureSuccessStatusCode();
            (await client.PutAsJsonAsync($"/api/sessions/{sessionId}/joint-aches", new SaveJointAchesRequest([exerciseId]))).EnsureSuccessStatusCode();
            _factory.Time.Advance(TimeSpan.FromDays(1));
        }
    }

    private static async Task ReplaceAsync(HttpClient client, Guid workoutId, params WorkoutExerciseRequest[] exercises)
    {
        var response = await client.PutAsJsonAsync($"/api/workouts/{workoutId}/exercises", new ReplaceWorkoutExercisesRequest(exercises));
        response.EnsureSuccessStatusCode();
    }

    private static async Task<WorkoutExerciseDto> ReadEntryAsync(HttpClient client, Guid workoutId) =>
        (await client.GetFromJsonAsync<WorkoutDto>($"/api/workouts/{workoutId}"))!.Exercises[0];

    private static async Task AssertErrorAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(code, error?.Code);
    }
}
