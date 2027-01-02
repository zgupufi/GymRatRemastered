using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentValidation;
using GymRatService.Common.DTOs.Coach;
using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Common.Filtering;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Progression;
using Microsoft.Extensions.AI;

namespace GymRatService.Service.Services;

public sealed record ToolExercise(Guid Id, string Name, string MainMuscle, string Equipment, string? MovementPattern)
{
    public static ToolExercise From(ExerciseDto exercise) =>
        new(exercise.Id, exercise.Name, exercise.MainMuscle.ToString(), exercise.Equipment.ToString(), exercise.MovementPattern?.ToString());
}

public sealed record ToolWorkoutExercise(int Order, int TargetSets, int RepsMin, int RepsMax, int RirMin, int RirMax, decimal? WeightStepKg, ToolExercise Exercise);

public sealed record ToolWorkout(Guid Id, string Name, IReadOnlyList<ToolWorkoutExercise> Exercises);

public sealed class ChatTools(
    Guid userId,
    IWorkoutsService workoutsService,
    ISplitService splitService,
    IExercisesService exercisesService,
    ISessionsService sessionsService,
    ICoachService coachService,
    IInputValidator inputValidator,
    IReadOnlyList<string> userMessages,
    WeightUnit unit,
    CancellationToken cancellationToken)
{
    private const int SearchResultLimit = 20;

    private const int SearchResultLimitPerMuscle = 6;

    private const int MaximumProposalsPerTurn = 3;

    private const int MaximumWorkoutEditsPerTurn = 7;

    public static readonly TimeSpan RepeatedWorkoutWindow = TimeSpan.FromMinutes(30);

    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> CreateGates = new();

    private static readonly JsonSerializerOptions CompactJson = new(AIJsonUtilities.DefaultOptions) { WriteIndented = false };

    private readonly List<CoachSuggestionDto> _suggestions = [];

    private readonly List<string> _createdWorkouts = [];

    private int _proposalCount;

    private int _workoutEditCount;

    public bool WorkoutsChanged { get; private set; }

    public IReadOnlyList<string> CreatedWorkouts => _createdWorkouts;

    public IReadOnlyList<CoachSuggestionDto> Suggestions => _suggestions;

    public IList<AITool> CreateTools()
    {
        var candidates = WeightStepSettings.Default.CandidatesFor(unit).Order().Select(step => step.ToString("0.##", CultureInfo.InvariantCulture)).ToList();
        var steps = $"{string.Join(", ", candidates.SkipLast(1))} or {candidates[^1]}";
        var symbol = WeightUnitConversion.Symbol(unit);

        return
        [
            Compact(ListWorkoutsAsync, "list_workouts", "Lists the workouts of the user with their main muscles."),
            Compact(GetWorkoutAsync, "get_workout", "Gets one workout of the user with its exercises."),
            Compact(CreateWorkoutAsync, "create_workout", "Creates a workout for the user, optionally with exercises."),
            Compact(RenameWorkoutAsync, "rename_workout", "Renames a workout of the user."),
            Compact(ReadSplitAsync, "read_split", "Reads the weekly training split of the user, days 1 to 7."),
            Compact(SearchExercisesAsync, "search_exercises", "Searches catalog and custom exercises by name and/or main muscle groups. Pass every muscle group you need in muscles in one call. term also finds smaller muscles such as Glutes. Returns at most 20 of total matches, or a few per group when you pass several."),
            Compact(GetExerciseHistoryAsync, "get_exercise_history", "Gets the last sessions of one exercise with reps, weight and reps in reserve (0 = max effort)."),
            Compact(GetTargetsAsync, "get_targets", "Gets the engine findings for a workout: per exercise today's target (weight in kg, reps, sets, rep range, reason, confidence, deload, and deloadOffer, which only the user can accept in the app), the trend and sets at failure; plus the training load. Reasons: Hold, AddRep, IncreaseWeight, NoHistory, Stalled (no progress over comparable sessions), ReducedVolume (fewer sets for one week after a lasting stall; ends at reliefEndsAt, and when that is absent it has not started and begins with the next session), ReducedLoadAndVolume (fewer sets, any lighter weight next time after repeated limit sets), Deload (a recovery week the user accepted). reasonDetails says why and LoadReduced means a lighter weight; FlatWithoutEffort only means the same reps and weight for several sessions without any effort rating, it is not a plateau finding, so ask the user to rate sets and do not call it a stall; sets is the suggested count and plannedSets the saved one. modifiers: Readiness* is what low readiness today changed (adjustedRirMin/Max: raised effort), JointAcheHeldWeight means the weight is held because the exercise was flagged for joint ache in 2 of the last 3 sessions (never diagnose or name a cause), RisingLoad and RepeatedFailures flag recent fatigue. recentCards: what happened to the cards of the exercise in the last 14 days (Dismissed by the user; Expired: replaced or outdated). proposals: the pattern found and what you may propose for the exercise, with swap variants and the next smaller weight step. For an exercise with isAssisted true the weight is the help of the machine: IncreaseWeight means less help (stronger), LoadReduced means more help, and the trend is not available."),
            Compact(ProposeExerciseChangeAsync, "propose_exercise_change", $"Proposes new target sets (at most 1 more or fewer), rep range (1 to 30), weight step in {symbol} ({steps}) and/or target effort in reps in reserve (0 to 3) for one exercise in a workout of the user, with a short rationale. Without requestQuote, only one change from proposals: FewerSets (1 fewer), WiderReps or ShiftReps (each end moves at most 4), RaiseEffortTarget (each end at most 1 up) or SmallerStep (next smaller step). The user confirms it."),
            Compact(ProposeExerciseSwapAsync, "propose_exercise_swap", "Proposes swapping an exercise of a workout for a catalog variant with the same muscle and movement. Needs SwapVariant in proposals without requestQuote. The user confirms it."),
            Compact(ProposeDeloadAsync, "propose_deload", "Proposes starting the deload offered for an exercise (Deload in proposals). The user confirms it."),
            Compact(ProposeWorkoutReplacementAsync, "propose_workout_replacement", "Proposes replacing the whole exercise list of an existing workout of the user with the given exercises, in order, each with target sets, and a short rationale. A kept exercise keeps its target effort. Only when the user asked for it (requestQuote). The workout keeps its name and nothing changes until the user confirms it."),
            Compact(ProposeWorkoutDeletionAsync, "propose_workout_deletion", "Proposes deleting a workout of the user with a short rationale. Only when the user asked for it (requestQuote). The workout is only deleted when the user confirms it."),
        ];
    }

    private AIFunction Compact(Delegate method, string name, string description) =>
        AIFunctionFactory.Create(
            method,
            new AIFunctionFactoryOptions
            {
                Name = name,
                Description = description,
                MarshalResult = (result, _, _) => ValueTask.FromResult<object?>(Serialize(result)),
            });

    private string Serialize(object? result)
    {
        var node = JsonSerializer.SerializeToNode(result, CompactJson);
        var shown = unit == WeightUnit.Pounds ? InPounds(node) : node;

        return shown?.ToJsonString(CompactJson) ?? "null";
    }

    private static JsonNode? InPounds(JsonNode? node) => node switch
    {
        JsonObject properties => new JsonObject(properties.Select(property =>
            property.Key.EndsWith("Kg", StringComparison.Ordinal) && property.Value is JsonValue weight
                ? KeyValuePair.Create<string, JsonNode?>(
                    $"{property.Key[..^2]}Lb", JsonValue.Create(WeightUnitConversion.FromKilograms(weight.GetValue<decimal>(), WeightUnit.Pounds)))
                : KeyValuePair.Create(property.Key, InPounds(property.Value)))),
        JsonArray items => new JsonArray([.. items.Select(InPounds)]),
        _ => node?.DeepClone(),
    };

    private IReadOnlyList<WorkoutExerciseRequest> WithKnownSteps(IReadOnlyList<WorkoutExerciseRequest> exercises) =>
        unit == WeightUnit.Pounds ? [.. exercises.Select(entry => entry with { WeightStepKg = null })] : exercises;

    private IReadOnlyList<ReplacementExerciseRequest> WithKnownSteps(IReadOnlyList<ReplacementExerciseRequest> exercises) =>
        unit == WeightUnit.Pounds ? [.. exercises.Select(entry => entry with { WeightStepKg = null })] : exercises;

    private Task<object> GetExerciseHistoryAsync(Guid exerciseId) => RunAsync(async () =>
        await sessionsService.GetExerciseHistoryAsync(userId, exerciseId, cancellationToken));

    private Task<object> GetTargetsAsync(Guid workoutId) => RunAsync(async () =>
        await coachService.GetWorkoutStateAsync(userId, workoutId, cancellationToken));

    private Task<object> ProposeExerciseChangeAsync(
        Guid workoutId,
        Guid exerciseId,
        string rationale,
        int? targetSets = null,
        int? repsMin = null,
        int? repsMax = null,
        decimal? weightStep = null,
        int? rirMin = null,
        int? rirMax = null,
        string? requestQuote = null) => RunAsync(async () =>
    {
        ReserveProposal();

        var weightStepKg = weightStep is { } step ? WeightUnitConversion.ToKilograms(step, unit) : (decimal?)null;
        var request = new ProposeExerciseChangeRequest(workoutId, exerciseId, targetSets, repsMin, repsMax, weightStepKg, rationale, rirMin, rirMax, requestQuote);
        await inputValidator.ValidateAsync(request, cancellationToken);

        return AddExerciseSuggestion(await coachService.ProposeExerciseChangeAsync(userId, request, userMessages, cancellationToken));
    });

    private Task<object> ProposeExerciseSwapAsync(
        Guid workoutId,
        Guid exerciseId,
        Guid variantExerciseId,
        string rationale,
        string? requestQuote = null) => RunAsync(async () =>
    {
        ReserveProposal();

        var request = new ProposeExerciseSwapRequest(workoutId, exerciseId, variantExerciseId, rationale, requestQuote);
        await inputValidator.ValidateAsync(request, cancellationToken);

        return AddExerciseSuggestion(await coachService.ProposeExerciseSwapAsync(userId, request, userMessages, cancellationToken));
    });

    private Task<object> ProposeDeloadAsync(Guid workoutId, Guid exerciseId, string rationale) => RunAsync(async () =>
    {
        ReserveProposal();

        var request = new ProposeDeloadRequest(workoutId, exerciseId, rationale);
        await inputValidator.ValidateAsync(request, cancellationToken);

        return AddExerciseSuggestion(await coachService.ProposeDeloadAsync(userId, request, cancellationToken));
    });

    private Task<object> ProposeWorkoutReplacementAsync(
        Guid workoutId,
        IReadOnlyList<ReplacementExerciseRequest> exercises,
        string rationale,
        string? requestQuote = null) => RunAsync(async () =>
    {
        ReserveProposal();

        var request = new ProposeWorkoutReplacementRequest(workoutId, WithKnownSteps(exercises), rationale, requestQuote);
        await inputValidator.ValidateAsync(request, cancellationToken);

        var suggestion = await coachService.ProposeWorkoutReplacementAsync(userId, request, userMessages, cancellationToken);
        AddSuggestion(suggestion, existing => existing.Kind == suggestion.Kind && existing.WorkoutId == suggestion.WorkoutId);

        return new { proposed = true, suggestion.Id };
    });

    private Task<object> ProposeWorkoutDeletionAsync(Guid workoutId, string rationale, string? requestQuote = null) => RunAsync(async () =>
    {
        ReserveProposal();

        var request = new ProposeWorkoutDeletionRequest(workoutId, rationale, requestQuote);
        await inputValidator.ValidateAsync(request, cancellationToken);

        var suggestion = await coachService.ProposeWorkoutDeletionAsync(userId, request, userMessages, cancellationToken);
        AddSuggestion(suggestion, existing => existing.Kind == suggestion.Kind && existing.WorkoutId == suggestion.WorkoutId);

        return new { proposed = true, suggestion.Id };
    });

    private void ReserveProposal()
    {
        if (_proposalCount >= MaximumProposalsPerTurn)
        {
            throw new BusinessLogicException(ErrorCodes.CoachTooManyProposals);
        }

        _proposalCount++;
    }

    private object AddExerciseSuggestion(CoachSuggestionDto suggestion)
    {
        AddSuggestion(suggestion, existing => existing.Kind == suggestion.Kind && existing.WorkoutId == suggestion.WorkoutId && existing.ExerciseId == suggestion.ExerciseId);

        return new { proposed = true, suggestion.Id, suggestion.Basis };
    }

    private void AddSuggestion(CoachSuggestionDto suggestion, Predicate<CoachSuggestionDto> replaces)
    {
        _suggestions.RemoveAll(replaces);
        _suggestions.Add(suggestion);
    }

    private Task<object> ListWorkoutsAsync() => RunAsync(async () =>
    {
        var filter = new WorkoutFilter { Pagination = new PaginationFilter { PageSize = PaginationFilter.MaximumPageSize } };

        await inputValidator.ValidateAsync(filter, cancellationToken);

        return (await workoutsService.GetWorkoutSummariesAsync(userId, filter, cancellationToken)).Items;
    });

    private Task<object> GetWorkoutAsync(Guid workoutId) => RunAsync(async () =>
    {
        var workout = await workoutsService.GetWorkoutAsync(userId, workoutId, cancellationToken);

        return new ToolWorkout(
            workout.Id,
            workout.Name,
            workout.Exercises
                .Select(entry => new ToolWorkoutExercise(entry.Order, entry.TargetSets, entry.RepsMin, entry.RepsMax, entry.RirMin, entry.RirMax, unit == WeightUnit.Pounds ? null : entry.WeightStepKg, ToolExercise.From(entry.Exercise)))
                .ToList());
    });

    private void CheckWorkoutEditAllowed()
    {
        if (_workoutEditCount >= MaximumWorkoutEditsPerTurn)
        {
            throw new BusinessLogicException(ErrorCodes.CoachTooManyWorkoutEdits);
        }
    }

    private Task<object> CreateWorkoutAsync(string name, IReadOnlyList<WorkoutExerciseRequest>? exercises = null) => RunAsync(async () =>
    {
        CheckWorkoutEditAllowed();

        var createRequest = new CreateWorkoutRequest(name);
        await inputValidator.ValidateAsync(createRequest, cancellationToken);

        var gate = CreateGates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        CreateWorkoutResponse created;

        try
        {
            var exerciseIds = exercises?.Select(entry => entry.ExerciseId).ToList() ?? [];

            if (await FindRecentCopyAsync(createRequest.Name, exerciseIds) is { } savedId)
            {
                return new { error = ErrorCodes.CoachWorkoutAlreadySaved, workoutId = savedId, hint = HintFor(ErrorCodes.CoachWorkoutAlreadySaved) };
            }

            if (exercises is { Count: > 0 })
            {
                var replaceRequest = new ReplaceWorkoutExercisesRequest(WithKnownSteps(exercises));
                await inputValidator.ValidateAsync(replaceRequest, cancellationToken);
                created = await workoutsService.CreateWorkoutWithExercisesAsync(userId, createRequest, replaceRequest, cancellationToken);
            }
            else
            {
                created = await workoutsService.CreateWorkoutAsync(userId, createRequest, cancellationToken);
            }
        }
        finally
        {
            gate.Release();
        }

        WorkoutsChanged = true;
        _workoutEditCount++;
        _createdWorkouts.Add(createRequest.Name.Trim());

        return created;
    });

    private async Task<Guid?> FindRecentCopyAsync(string name, IReadOnlyList<Guid> exerciseIds) =>
        (await workoutsService.GetRecentWorkoutsAsync(userId, RepeatedWorkoutWindow, cancellationToken))
            .FirstOrDefault(workout => string.Equals(workout.Name, name.Trim(), StringComparison.OrdinalIgnoreCase) && workout.ExerciseIds.SequenceEqual(exerciseIds))
            ?.Id;

    private Task<object> RenameWorkoutAsync(Guid workoutId, string name) => RunAsync(async () =>
    {
        CheckWorkoutEditAllowed();

        var renameRequest = new RenameWorkoutRequest(name);
        await inputValidator.ValidateAsync(renameRequest, cancellationToken);
        await workoutsService.RenameWorkoutAsync(userId, workoutId, renameRequest, cancellationToken);
        WorkoutsChanged = true;
        _workoutEditCount++;

        return new { renamed = true };
    });

    private Task<object> ReadSplitAsync() => RunAsync(async () =>
        (await splitService.GetSplitAsync(userId, cancellationToken))
            .Select(day => new { day = day.Day, dayName = ((DayOfWeek)(day.Day % 7)).ToString(), workout = day.Workout })
            .ToList());

    private Task<object> SearchExercisesAsync(string? term = null, IReadOnlyList<MuscleGroup>? muscles = null) => RunAsync(async () =>
    {
        IReadOnlyList<string?> wanted = muscles is { Count: > 0 } ? [.. muscles.Distinct().Select(muscle => muscle.ToString())] : [null];
        var pageSize = Math.Max(SearchResultLimit / wanted.Count, SearchResultLimitPerMuscle);
        var exercises = new List<ToolExercise>();
        var total = 0;
        var groupsWithMore = new List<string>();

        foreach (var muscle in wanted)
        {
            var filter = new ExerciseFilter
            {
                Muscle = muscle,
                Search = new SearchFilter { Term = term },
                Pagination = new PaginationFilter { PageSize = pageSize },
            };

            await inputValidator.ValidateAsync(filter, cancellationToken);

            var found = await exercisesService.GetExercisesAsync(userId, filter, cancellationToken);
            exercises.AddRange(found.Items.Select(ToolExercise.From));
            total += found.TotalCount;

            if (muscle is not null && found.TotalCount > found.Items.Count)
            {
                groupsWithMore.Add(muscle);
            }
        }

        return new { shown = exercises.Count, total, groupsWithMore, exercises };
    });

    private static string? HintFor(string code) => code switch
    {
        ErrorCodes.ExerciseNotFound or ErrorCodes.WorkoutExerciseNotFound => "Use search_exercises to find a valid exerciseId.",
        ErrorCodes.CoachInvalidVariant => "Choose a variant from the swap variants listed in proposals of get_targets.",
        ErrorCodes.CoachChangeNotSupported => "Choose a change that proposals of get_targets lists, or, when the user asked for it, copy their words into requestQuote.",
        ErrorCodes.CoachNoDetectedPattern => "Propose a change by yourself only when proposals lists one, otherwise only with the words of the user in requestQuote.",
        ErrorCodes.CoachUserRequestRequired => "requestQuote must copy the words of a message of the user that asks for this, at least 8 characters. Never quote yourself or a plain agreement.",
        ErrorCodes.CoachWorkoutAlreadySaved => "This workout was saved a few minutes ago with the same name and exercises. Do not save it again; tell the user it already exists. Only if they ask for a second copy, create it under another name.",
        ErrorCodes.CoachTooManyProposals or ErrorCodes.CoachTooManyWorkoutEdits => "Stop here and answer the user.",
        _ => null,
    };

    private static async Task<object> RunAsync(Func<Task<object>> action)
    {
        try
        {
            return await action();
        }
        catch (BusinessLogicException exception)
        {
            return new { error = exception.Code, hint = HintFor(exception.Code) };
        }
        catch (ValidationException exception)
        {
            return new { error = exception.Errors.Select(error => $"{error.PropertyName}: {error.ErrorMessage}") };
        }
    }
}
