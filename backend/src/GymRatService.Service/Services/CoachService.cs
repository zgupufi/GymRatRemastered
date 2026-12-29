using GymRatService.Common.Constants;
using GymRatService.Common.DTOs.Coach;
using GymRatService.Common.DTOs.Deloads;
using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Mapping;
using GymRatService.Service.Progression;
using Microsoft.Extensions.Logging;

namespace GymRatService.Service.Services;

public class CoachService(
    ICoachSuggestionsRepository suggestionsRepository,
    IWorkoutsRepository workoutsRepository,
    IWorkoutsService workoutsService,
    IExerciseCardsRepository exerciseCardsRepository,
    ISplitRepository splitRepository,
    ISessionsRepository sessionsRepository,
    IUsersRepository usersRepository,
    ISessionsService sessionsService,
    IDeloadsService deloadsService,
    TimeProvider timeProvider,
    ILogger<CoachService> logger) : ICoachService
{
    private const int MaximumSetChange = 1;

    private const int RationaleMaximumLength = 500;

    private static readonly TimeSpan SuggestionLifetime = TimeSpan.FromDays(7);

    public async Task<PagedResult<CoachSuggestionDto>> GetPendingSuggestionsAsync(Guid userId, CoachSuggestionFilter filter, CancellationToken cancellationToken)
    {
        await ExpireOldSuggestionsAsync(userId, cancellationToken);

        var suggestions = await suggestionsRepository.GetPendingAsync(userId, filter, cancellationToken);

        var dtos = await ToDtosAsync(userId, suggestions.Items, suggestion => suggestion.Workout?.Name ?? string.Empty, cancellationToken);

        return new PagedResult<CoachSuggestionDto>(dtos, suggestions.Page, suggestions.PageSize, suggestions.TotalCount);
    }

    public async Task<CoachWorkoutStateDto> GetWorkoutStateAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken)
    {
        await ExpireOldSuggestionsAsync(userId, cancellationToken);

        var workout = await GetOwnedWorkoutAsync(userId, workoutId, cancellationToken);
        var insights = await sessionsService.GetTargetInsightsAsync(userId, workoutId, cancellationToken);
        var awaitingTraining = await suggestionsRepository.GetExerciseIdsAwaitingTrainingAsync(userId, workoutId, CoachProposalSettings.Default.MinimumSessionsAfterChange, cancellationToken);
        var refused = await GetRefusedChangesAsync(userId, workoutId, cancellationToken);
        var proposals = new Dictionary<Guid, CoachProposalOptionsDto>();
        var unit = await GetWeightUnitAsync(userId, cancellationToken);

        foreach (var group in insights.Exercises.GroupBy(insight => insight.Target.ExerciseId))
        {
            var finding = Find(group.First(), insights.TrainingLoad, awaitingTraining);

            if (await GetProposalOptionsAsync(userId, workout, group.First(), finding, RefusedFor(refused, group.Key), unit, cancellationToken) is { } options)
            {
                proposals[group.Key] = options;
            }
        }

        var names = workout.Exercises
            .Where(entry => entry.Exercise is not null)
            .GroupBy(entry => entry.ExerciseId)
            .ToDictionary(group => group.Key, group => group.First().Exercise!.LocalizedName());

        var recentCards = await GetRecentCardsAsync(userId, workoutId, unit, cancellationToken);

        return insights.ToCoachState(TrainingLoadSettings.Default, CoachStateSettings.Default, proposals, names, recentCards, unit);
    }

    public async Task<CoachSuggestionDto> ProposeExerciseChangeAsync(
        Guid userId, ProposeExerciseChangeRequest request, IReadOnlyList<string> userMessages, CancellationToken cancellationToken)
    {
        var workout = await GetOwnedWorkoutAsync(userId, request.WorkoutId, cancellationToken);
        var current = GetSingleSettings(workout, request.ExerciseId);
        var (insight, finding) = await GetFindingAsync(userId, workout.Id, request.ExerciseId, cancellationToken);

        var before = ToCoachSettings(current, insight);
        var unit = await GetWeightUnitAsync(userId, cancellationToken);
        var isSameStep = request.WeightStepKg is { } step
            && WeightUnitConversion.FromKilograms(step, unit) == WeightUnitConversion.FromKilograms(before.WeightStepKg, unit);
        var requestedStepKg = isSameStep ? null : request.WeightStepKg;
        var proposed = new CoachExerciseSettings(
            request.TargetSets ?? before.Sets,
            request.RepsMin ?? before.RepsMin,
            request.RepsMax ?? before.RepsMax,
            requestedStepKg ?? before.WeightStepKg,
            request.RirMin ?? before.RirMin,
            request.RirMax ?? before.RirMax);

        if (!IsValidChange(before, proposed))
        {
            throw new BusinessLogicException(ErrorCodes.CoachSuggestionInvalidChange);
        }

        var refused = RefusedFor(await GetRefusedChangesAsync(userId, workout.Id, cancellationToken), request.ExerciseId);
        var isBacked = CoachProposalPolicy.Allows(finding.Pattern, before, proposed, CoachProposalSettings.Default, refused, unit);
        var quote = FindRequest(request.RequestQuote, userMessages);
        var basis = GetBasis(isBacked, quote is not null, finding.Pattern, request.ExerciseId);

        var suggestion = NewExerciseSuggestion(userId, workout.Id, SuggestionKind.ExerciseChange, current, request.Rationale);
        suggestion.TargetSets = request.TargetSets == before.Sets ? null : request.TargetSets;
        suggestion.RepsMin = request.RepsMin == before.RepsMin ? null : request.RepsMin;
        suggestion.RepsMax = request.RepsMax == before.RepsMax ? null : request.RepsMax;
        suggestion.WeightStepKg = requestedStepKg;
        suggestion.BeforeEffectiveWeightStepKg = before.WeightStepKg;
        suggestion.RirMin = request.RirMin == before.RirMin ? null : request.RirMin;
        suggestion.RirMax = request.RirMax == before.RirMax ? null : request.RirMax;
        SetBasis(suggestion, basis, finding, quote);

        return await StoreExerciseSuggestionAsync(userId, suggestion, workout.Name, cancellationToken);
    }

    public async Task<CoachSuggestionDto> ProposeExerciseSwapAsync(
        Guid userId, ProposeExerciseSwapRequest request, IReadOnlyList<string> userMessages, CancellationToken cancellationToken)
    {
        var workout = await GetOwnedWorkoutAsync(userId, request.WorkoutId, cancellationToken);
        var current = GetSingleSettings(workout, request.ExerciseId);

        var source = await exerciseCardsRepository.GetByIdAsync(userId, request.ExerciseId, cancellationToken);
        var variant = await exerciseCardsRepository.GetByIdAsync(userId, request.VariantExerciseId, cancellationToken);

        if (source is null || variant is null || !IsVariant(source, variant, workout))
        {
            throw new BusinessLogicException(ErrorCodes.CoachInvalidVariant, request.VariantExerciseId);
        }

        var (_, finding) = await GetFindingAsync(userId, workout.Id, request.ExerciseId, cancellationToken);
        var refused = RefusedFor(await GetRefusedChangesAsync(userId, workout.Id, cancellationToken), request.ExerciseId);
        var isBacked = !refused.Contains(CoachChangeType.SwapVariant) && AllowsSwap(finding, ToCoachSettings(current));
        var quote = FindRequest(request.RequestQuote, userMessages);
        var basis = GetBasis(isBacked, quote is not null, finding.Pattern, request.ExerciseId);
        var variantStepKg = WeightSteps.ForEquipment(variant.Equipment);

        var suggestion = NewExerciseSuggestion(userId, workout.Id, SuggestionKind.SwapExercise, current, request.Rationale);
        suggestion.NewExerciseId = variant.Id;
        suggestion.WeightStepKg = variant.Equipment != source.Equipment && variantStepKg != current.WeightStepKg ? variantStepKg : null;
        SetBasis(suggestion, basis, finding, quote);

        return await StoreExerciseSuggestionAsync(userId, suggestion, workout.Name, cancellationToken);
    }

    public async Task<CoachSuggestionDto> ProposeDeloadAsync(Guid userId, ProposeDeloadRequest request, CancellationToken cancellationToken)
    {
        var workout = await GetOwnedWorkoutAsync(userId, request.WorkoutId, cancellationToken);
        var current = GetOccurrences(workout, request.ExerciseId)[0];
        var (insight, finding) = await GetFindingAsync(userId, workout.Id, request.ExerciseId, cancellationToken);
        var offer = insight.Target.DeloadOffer ?? throw new BusinessLogicException(ErrorCodes.DeloadNotOffered);

        var suggestion = NewExerciseSuggestion(userId, workout.Id, SuggestionKind.Deload, current, request.Rationale);
        suggestion.Basis = CoachProposalBasis.Pattern;
        suggestion.Pattern = CoachPattern.DeloadOffered;
        suggestion.Evidence = CoachEvidenceSerializer.Serialize(finding.Evidence with { Deload = offer });

        return await StoreExerciseSuggestionAsync(userId, suggestion, workout.Name, cancellationToken);
    }

    public async Task<CoachSuggestionDto> ProposeWorkoutReplacementAsync(
        Guid userId, ProposeWorkoutReplacementRequest request, IReadOnlyList<string> userMessages, CancellationToken cancellationToken)
    {
        var workout = await GetOwnedWorkoutAsync(userId, request.WorkoutId, cancellationToken);

        var quote = FindRequest(request.RequestQuote, userMessages)
            ?? throw new BusinessLogicException(ErrorCodes.CoachUserRequestRequired);

        var requestedIds = request.Exercises.Select(entry => entry.ExerciseId).ToList();
        var exerciseIds = requestedIds.Distinct().ToList();

        if (exerciseIds.Count > 0)
        {
            var cards = await exerciseCardsRepository.GetByIdsAsync(userId, exerciseIds, cancellationToken);

            if (cards.Count != exerciseIds.Count || !workout.CanRetainArchivedExercises(cards, requestedIds))
            {
                throw new BusinessLogicException(ErrorCodes.WorkoutExerciseNotFound);
            }
        }

        var before = ToSnapshots(workout);

        var after = request.Exercises
            .Select(entry => new SuggestionExerciseSnapshot(entry.ExerciseId, entry.TargetSets, entry.RepsMin, entry.RepsMax, entry.WeightStepKg))
            .ToList();

        if (IsSameAsCurrent(before, after))
        {
            throw new BusinessLogicException(ErrorCodes.CoachSuggestionInvalidChange);
        }

        var now = timeProvider.GetUtcNow();

        await suggestionsRepository.ExpirePendingAsync(userId, workout.Id, SuggestionKind.ReplaceExercises, null, now, cancellationToken);

        var suggestion = new CoachSuggestion
        {
            UserId = userId,
            WorkoutId = workout.Id,
            Kind = SuggestionKind.ReplaceExercises,
            BeforeExercises = SuggestionSnapshots.Serialize(before),
            AfterExercises = SuggestionSnapshots.Serialize(after),
            Basis = CoachProposalBasis.UserRequest,
            UserMessage = TrimUserMessage(quote),
            Rationale = TrimRationale(request.Rationale),
            Status = SuggestionStatus.Pending,
            CreatedAt = now,
        };

        await suggestionsRepository.AddAsync(suggestion, cancellationToken);

        logger.LogInformation("Coach proposed replacing the exercises {SuggestionId} of workout {WorkoutId}", suggestion.Id, suggestion.WorkoutId);

        return await ToDtoAsync(userId, suggestion, workout.Name, cancellationToken);
    }

    public async Task<CoachSuggestionDto> ProposeWorkoutDeletionAsync(Guid userId, ProposeWorkoutDeletionRequest request, IReadOnlyList<string> userMessages, CancellationToken cancellationToken)
    {
        var workout = await GetOwnedWorkoutAsync(userId, request.WorkoutId, cancellationToken);

        var quote = FindRequest(request.RequestQuote, userMessages)
            ?? throw new BusinessLogicException(ErrorCodes.CoachUserRequestRequired);

        var now = timeProvider.GetUtcNow();

        await suggestionsRepository.ExpirePendingAsync(userId, workout.Id, SuggestionKind.DeleteWorkout, null, now, cancellationToken);

        var suggestion = new CoachSuggestion
        {
            UserId = userId,
            WorkoutId = workout.Id,
            Kind = SuggestionKind.DeleteWorkout,
            BeforeExercises = SuggestionSnapshots.Serialize(ToSnapshots(workout)),
            Basis = CoachProposalBasis.UserRequest,
            UserMessage = TrimUserMessage(quote),
            Rationale = TrimRationale(request.Rationale),
            Status = SuggestionStatus.Pending,
            CreatedAt = now,
        };

        await suggestionsRepository.AddAsync(suggestion, cancellationToken);

        logger.LogInformation("Coach proposed deleting workout {WorkoutId} as {SuggestionId}", suggestion.WorkoutId, suggestion.Id);

        return await ToDtoAsync(userId, suggestion, workout.Name, cancellationToken);
    }

    public async Task ApplySuggestionAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        if (await IsInStatusAsync(userId, id, SuggestionStatus.Applied, cancellationToken))
        {
            return;
        }

        var suggestion = await GetPendingSuggestionAsync(userId, id, cancellationToken);

        try
        {
            switch (suggestion.Kind)
            {
                case SuggestionKind.ReplaceExercises:
                    await ApplyReplacementAsync(userId, suggestion, cancellationToken);
                    break;
                case SuggestionKind.DeleteWorkout:
                    await ApplyDeletionAsync(userId, suggestion, cancellationToken);
                    break;
                case SuggestionKind.Deload:
                    await ApplyDeloadAsync(userId, suggestion, cancellationToken);
                    break;
                default:
                    await ApplyExerciseChangeAsync(userId, suggestion, cancellationToken);
                    break;
            }
        }
        catch (BusinessLogicException exception) when (exception.Code == ErrorCodes.CoachSuggestionNotPending)
        {
            if (!await IsInStatusAsync(userId, id, SuggestionStatus.Applied, cancellationToken))
            {
                throw;
            }
        }
    }

    public async Task DismissSuggestionAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        if (await IsInStatusAsync(userId, id, SuggestionStatus.Dismissed, cancellationToken))
        {
            return;
        }

        var suggestion = await GetPendingSuggestionAsync(userId, id, cancellationToken);

        var changed = await suggestionsRepository.SetStatusAsync([suggestion.Id], SuggestionStatus.Dismissed, timeProvider.GetUtcNow(), cancellationToken);

        if (changed == 0 && !await IsInStatusAsync(userId, id, SuggestionStatus.Dismissed, cancellationToken))
        {
            throw new BusinessLogicException(ErrorCodes.CoachSuggestionNotPending, id);
        }
    }

    private async Task<bool> IsInStatusAsync(Guid userId, Guid id, SuggestionStatus status, CancellationToken cancellationToken)
    {
        var stored = await suggestionsRepository.GetByIdAsync(id, cancellationToken);

        return stored is not null && stored.UserId == userId && stored.Status == status;
    }

    private async Task ApplyExerciseChangeAsync(Guid userId, CoachSuggestion suggestion, CancellationToken cancellationToken)
    {
        var occurrences = GetSuggestedOccurrences(suggestion);

        if (occurrences.Any(entry => entry.TargetSets != suggestion.BeforeTargetSets
            || entry.RepsMin != suggestion.BeforeRepsMin
            || entry.RepsMax != suggestion.BeforeRepsMax
            || entry.WeightStepKg != suggestion.BeforeWeightStepKg
            || (suggestion.BeforeRirMin is not null && entry.RirMin != suggestion.BeforeRirMin)
            || (suggestion.BeforeRirMax is not null && entry.RirMax != suggestion.BeforeRirMax)))
        {
            throw await ExpireAsStaleAsync(suggestion.Id, cancellationToken);
        }

        var current = occurrences[0];

        var settings = new WorkoutExercise
        {
            ExerciseId = suggestion.NewExerciseId ?? current.ExerciseId,
            TargetSets = suggestion.TargetSets ?? current.TargetSets,
            RepsMin = suggestion.RepsMin ?? current.RepsMin,
            RepsMax = suggestion.RepsMax ?? current.RepsMax,
            WeightStepKg = suggestion.WeightStepKg ?? current.WeightStepKg,
            WeightStepChosenAt = suggestion.NewExerciseId is not null ? null
                : suggestion.WeightStepKg is null ? current.WeightStepChosenAt
                : timeProvider.GetUtcNow(),
            RirMin = suggestion.RirMin ?? current.RirMin,
            RirMax = suggestion.RirMax ?? current.RirMax,
        };

        if (suggestion.NewExerciseId is { } variantId)
        {
            await EnsureStillVariantAsync(userId, suggestion, variantId, cancellationToken);
        }

        if (suggestion.Basis == CoachProposalBasis.Pattern)
        {
            var (insight, finding) = await GetFindingAsync(userId, suggestion.WorkoutId, current.ExerciseId, cancellationToken);
            var before = ToCoachSettings(current, insight);
            var after = ToCoachSettings(settings) with { WeightStepKg = suggestion.WeightStepKg ?? before.WeightStepKg };
            var isBacked = suggestion.Kind == SuggestionKind.SwapExercise
                ? AllowsSwap(finding, before)
                : CoachProposalPolicy.Allows(
                    finding.Pattern, before, after, CoachProposalSettings.Default, unit: await GetWeightUnitAsync(userId, cancellationToken));

            if (!isBacked)
            {
                throw await ExpireAsOutdatedAsync(suggestion.Id, cancellationToken);
            }
        }

        var outcome = await suggestionsRepository.ApplyAsync(suggestion, settings, timeProvider.GetUtcNow(), cancellationToken);

        switch (outcome)
        {
            case SuggestionApplyOutcome.NotPending:
                throw new BusinessLogicException(ErrorCodes.CoachSuggestionNotPending, suggestion.Id);
            case SuggestionApplyOutcome.Stale:
                throw await ExpireAsStaleAsync(suggestion.Id, cancellationToken);
        }
    }

    private async Task ApplyDeloadAsync(Guid userId, CoachSuggestion suggestion, CancellationToken cancellationToken)
    {
        var exerciseId = GetSuggestedOccurrences(suggestion)[0].ExerciseId;
        var (insight, _) = await GetFindingAsync(userId, suggestion.WorkoutId, exerciseId, cancellationToken);

        if (insight.Target.DeloadOffer is not { } offer || offer != CoachEvidenceSerializer.Deserialize(suggestion.Evidence)?.Deload)
        {
            throw await ExpireAsOutdatedAsync(suggestion.Id, cancellationToken);
        }

        await ClaimAndRunAsync(
            suggestion,
            () => deloadsService.AcceptDeloadAsync(userId, new DeloadOfferRequest(suggestion.WorkoutId, exerciseId), cancellationToken),
            cancellationToken);
    }

    private async Task EnsureStillVariantAsync(Guid userId, CoachSuggestion suggestion, Guid variantId, CancellationToken cancellationToken)
    {
        var variant = await exerciseCardsRepository.GetByIdAsync(userId, variantId, cancellationToken);

        if (variant is null
            || suggestion.Workout is not { } workout
            || suggestion.Exercise is not { } source
            || !IsVariant(source, variant, workout))
        {
            throw await ExpireAsStaleAsync(suggestion.Id, cancellationToken);
        }
    }

    private async Task<(TargetInsight Insight, CoachFinding Finding)> GetFindingAsync(
        Guid userId, Guid workoutId, Guid exerciseId, CancellationToken cancellationToken)
    {
        var insights = await sessionsService.GetTargetInsightsAsync(userId, workoutId, cancellationToken);
        var insight = insights.Exercises.First(entry => entry.Target.ExerciseId == exerciseId);

        var awaitingTraining = await suggestionsRepository.GetExerciseIdsAwaitingTrainingAsync(userId, workoutId, CoachProposalSettings.Default.MinimumSessionsAfterChange, cancellationToken);

        return (insight, Find(insight, insights.TrainingLoad, awaitingTraining));
    }

    private async Task<CoachProposalOptionsDto?> GetProposalOptionsAsync(
        Guid userId, Workout workout, TargetInsight insight, CoachFinding finding, IReadOnlySet<CoachChangeType> refused, WeightUnit unit, CancellationToken cancellationToken)
    {
        var settings = CoachProposalSettings.Default;
        var occurrences = GetOccurrences(workout, insight.Target.ExerciseId);
        var current = occurrences[0];
        List<CoachChangeType> changes = occurrences.All(entry => HasSameSettings(entry, current))
            ? [.. CoachProposalPolicy.AllowedChanges(finding.Pattern, ToCoachSettings(current, insight), settings, unit).Except(refused)]
            : [];
        IReadOnlyList<CoachVariantDto>? variants = null;

        if (changes.Contains(CoachChangeType.SwapVariant))
        {
            var source = await exerciseCardsRepository.GetByIdAsync(userId, current.ExerciseId, cancellationToken);
            var candidates = source is null
                ? []
                : await exerciseCardsRepository.GetCatalogVariantsAsync(
                    source, workout.Exercises.Select(entry => entry.ExerciseId).ToList(), settings.VariantCount, cancellationToken);

            if (candidates.Count == 0)
            {
                changes.Remove(CoachChangeType.SwapVariant);
            }
            else
            {
                variants = candidates.Select(card => new CoachVariantDto(card.Id, card.Name)).ToList();
            }
        }

        var pattern = changes.Count > 0 ? finding.Pattern : null;

        if (insight.Target.DeloadOffer is not null && !refused.Contains(CoachChangeType.Deload))
        {
            changes.Add(CoachChangeType.Deload);
            pattern ??= CoachPattern.DeloadOffered;
        }

        var smallerStepKg = changes.Contains(CoachChangeType.SmallerStep)
            ? CoachProposalPolicy.NextSmallerStep(ToCoachSettings(current, insight).WeightStepKg, unit)
            : null;

        return pattern is { } detected ? new CoachProposalOptionsDto(detected, changes, variants, smallerStepKg) : null;
    }

    private static CoachFinding Find(TargetInsight insight, TrainingLoadState load, IReadOnlyList<Guid> awaitingTraining)
    {
        var exerciseId = insight.Target.ExerciseId;
        var failures = load.ExerciseFailures.FirstOrDefault(entry => entry.ExerciseId == exerciseId)?.Baseline
            ?? new FailureCount(0, 0, 0);

        var finding = CoachPatternDetector.Detect(
            insight.Target,
            insight.Trend,
            failures,
            FatigueContext.From(load, exerciseId).HasRisingLoad,
            insight.HasRepeatedJointAche,
            TrainingLoadSettings.Default.BaselineWindow.Days,
            CoachProposalSettings.Default);

        return awaitingTraining.Contains(exerciseId) ? finding with { Pattern = null } : finding;
    }

    private static string? FindRequest(string? quote, IReadOnlyList<string> userMessages)
    {
        var words = (quote ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        if (string.Join(' ', words).Length < CoachProposalSettings.Default.MinimumRequestQuoteLength)
        {
            return null;
        }

        var sought = string.Concat(words);

        return userMessages.Any(message => WithoutSpaces(message).Contains(sought, StringComparison.OrdinalIgnoreCase))
            ? quote
            : null;
    }

    private static string WithoutSpaces(string text) =>
        string.Concat(text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private async Task<ILookup<Guid, CoachChangeType>> GetRefusedChangesAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken)
    {
        var dismissed = await suggestionsRepository.GetDismissedAwaitingTrainingAsync(userId, workoutId, cancellationToken);

        return dismissed
            .SelectMany(card => ChangeTypesOf(card).Select(change => (ExerciseId: card.ExerciseId.GetValueOrDefault(), Change: change)))
            .ToLookup(entry => entry.ExerciseId, entry => entry.Change);
    }

    private static HashSet<CoachChangeType> RefusedFor(ILookup<Guid, CoachChangeType> refused, Guid exerciseId) =>
        [.. refused[exerciseId]];

    private static IEnumerable<CoachChangeType> ChangeTypesOf(CoachSuggestion card)
    {
        if (card.Kind == SuggestionKind.SwapExercise)
        {
            yield return CoachChangeType.SwapVariant;
        }

        if (card.Kind == SuggestionKind.Deload)
        {
            yield return CoachChangeType.Deload;
        }

        if (card.TargetSets < card.BeforeTargetSets)
        {
            yield return CoachChangeType.FewerSets;
        }

        if (card.RepsMin is not null || card.RepsMax is not null)
        {
            yield return CoachChangeType.WiderReps;
            yield return CoachChangeType.ShiftReps;
        }

        if (card.RirMin > card.BeforeRirMin || card.RirMax > card.BeforeRirMax)
        {
            yield return CoachChangeType.RaiseEffortTarget;
        }

        if (card.Kind == SuggestionKind.ExerciseChange && card.WeightStepKg < card.BeforeEffectiveWeightStepKg)
        {
            yield return CoachChangeType.SmallerStep;
        }
    }

    private async Task<IReadOnlyDictionary<Guid, IReadOnlyList<CoachRecentCardDto>>> GetRecentCardsAsync(
        Guid userId, Guid workoutId, WeightUnit unit, CancellationToken cancellationToken)
    {
        var settings = CoachProposalSettings.Default;
        var cards = await suggestionsRepository.GetCreatedSinceAsync(userId, workoutId, timeProvider.GetUtcNow() - settings.RecentCardAge, cancellationToken);

        return cards
            .SelectMany(card => new[] { card.ExerciseId, card.NewExerciseId }.OfType<Guid>().Select(exerciseId => (ExerciseId: exerciseId, Card: card)))
            .GroupBy(entry => entry.ExerciseId, entry => entry.Card)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<CoachRecentCardDto>)group
                    .OrderByDescending(card => card.CreatedAt)
                    .Take(settings.RecentCardCount)
                    .Select(card => card.ToRecentCard(unit))
                    .ToList());
    }

    private async Task<WeightUnit> GetWeightUnitAsync(Guid userId, CancellationToken cancellationToken) =>
        (await usersRepository.GetByIdAsync(userId, cancellationToken))?.WeightUnit ?? WeightUnit.Kilograms;

    private static bool AllowsSwap(CoachFinding finding, CoachExerciseSettings current) =>
        CoachProposalPolicy.AllowedChanges(finding.Pattern, current, CoachProposalSettings.Default).Contains(CoachChangeType.SwapVariant);

    private static CoachProposalBasis GetBasis(bool isBacked, bool userRequested, CoachPattern? pattern, Guid exerciseId)
    {
        if (isBacked)
        {
            return CoachProposalBasis.Pattern;
        }

        if (userRequested)
        {
            return CoachProposalBasis.UserRequest;
        }

        throw new BusinessLogicException(pattern is null ? ErrorCodes.CoachNoDetectedPattern : ErrorCodes.CoachChangeNotSupported, exerciseId);
    }

    private static void SetBasis(CoachSuggestion suggestion, CoachProposalBasis basis, CoachFinding finding, string? quote)
    {
        suggestion.Basis = basis;
        suggestion.Pattern = basis == CoachProposalBasis.Pattern ? finding.Pattern : null;
        suggestion.Evidence = CoachEvidenceSerializer.Serialize(finding.Evidence);
        suggestion.UserMessage = basis == CoachProposalBasis.UserRequest && quote is not null ? TrimUserMessage(quote) : null;
    }

    private CoachSuggestion NewExerciseSuggestion(
        Guid userId, Guid workoutId, SuggestionKind kind, WorkoutExercise current, string rationale) => new()
    {
        UserId = userId,
        WorkoutId = workoutId,
        Kind = kind,
        ExerciseId = current.ExerciseId,
        BeforeTargetSets = current.TargetSets,
        BeforeRepsMin = current.RepsMin,
        BeforeRepsMax = current.RepsMax,
        BeforeWeightStepKg = current.WeightStepKg,
        BeforeRirMin = current.RirMin,
        BeforeRirMax = current.RirMax,
        Rationale = TrimRationale(rationale),
        Status = SuggestionStatus.Pending,
        CreatedAt = timeProvider.GetUtcNow(),
    };

    private async Task<CoachSuggestionDto> StoreExerciseSuggestionAsync(
        Guid userId, CoachSuggestion suggestion, string workoutName, CancellationToken cancellationToken)
    {
        await suggestionsRepository.ExpirePendingAsync(
            userId, suggestion.WorkoutId, suggestion.Kind, suggestion.ExerciseId, suggestion.CreatedAt, cancellationToken);

        await suggestionsRepository.AddAsync(suggestion, cancellationToken);

        logger.LogInformation(
            "Coach proposed {Kind} {SuggestionId} for workout {WorkoutId} exercise {ExerciseId} based on {Basis}",
            suggestion.Kind,
            suggestion.Id,
            suggestion.WorkoutId,
            suggestion.ExerciseId,
            suggestion.Basis);

        return await ToDtoAsync(userId, suggestion, workoutName, cancellationToken);
    }

    private static List<WorkoutExercise> GetOccurrences(Workout workout, Guid exerciseId)
    {
        var occurrences = workout.Exercises.Where(entry => entry.ExerciseId == exerciseId).ToList();

        return occurrences.Count > 0
            ? occurrences
            : throw new BusinessLogicException(ErrorCodes.CoachSuggestionExerciseNotInWorkout, exerciseId);
    }

    private static List<WorkoutExercise> GetSuggestedOccurrences(CoachSuggestion suggestion)
    {
        var occurrences = suggestion.Workout?.Exercises.Where(entry => entry.ExerciseId == suggestion.ExerciseId).ToList() ?? [];

        return occurrences.Count > 0
            ? occurrences
            : throw new BusinessLogicException(ErrorCodes.CoachSuggestionExerciseNotInWorkout, suggestion.ExerciseId ?? Guid.Empty);
    }

    private static WorkoutExercise GetSingleSettings(Workout workout, Guid exerciseId)
    {
        var occurrences = GetOccurrences(workout, exerciseId);

        return occurrences.All(entry => HasSameSettings(entry, occurrences[0]))
            ? occurrences[0]
            : throw new BusinessLogicException(ErrorCodes.CoachSuggestionInvalidChange);
    }

    private static bool IsVariant(ExerciseCard source, ExerciseCard variant, Workout workout) =>
        variant.OwnerId is null
        && variant.ArchivedAt is null
        && variant.Id != source.Id
        && variant.MainMuscle == source.MainMuscle
        && variant.MovementPattern is not null
        && variant.MovementPattern == source.MovementPattern
        && workout.Exercises.All(entry => entry.ExerciseId != variant.Id);

    private static CoachExerciseSettings ToCoachSettings(WorkoutExercise entry) =>
        new(entry.TargetSets, entry.RepsMin, entry.RepsMax, entry.WeightStepKg, entry.RirMin, entry.RirMax);

    private static CoachExerciseSettings ToCoachSettings(WorkoutExercise entry, TargetInsight insight) =>
        ToCoachSettings(entry) with { WeightStepKg = insight.Target.WeightStepKg ?? entry.WeightStepKg };

    private async Task ApplyReplacementAsync(Guid userId, CoachSuggestion suggestion, CancellationToken cancellationToken)
    {
        await EnsureWorkoutUnchangedAsync(suggestion, cancellationToken);

        var exercises = SuggestionSnapshots.Deserialize(suggestion.AfterExercises)
            .Select(entry => new WorkoutExerciseRequest(entry.ExerciseId, entry.TargetSets, entry.RepsMin, entry.RepsMax, entry.WeightStepKg))
            .ToList();

        await ClaimAndRunAsync(
            suggestion,
            () => workoutsService.ReplaceWorkoutExercisesAsync(userId, suggestion.WorkoutId, new ReplaceWorkoutExercisesRequest(exercises), cancellationToken),
            cancellationToken);
    }

    private async Task ApplyDeletionAsync(Guid userId, CoachSuggestion suggestion, CancellationToken cancellationToken)
    {
        await EnsureWorkoutUnchangedAsync(suggestion, cancellationToken);

        await ClaimAndRunAsync(
            suggestion,
            () => workoutsService.DeleteWorkoutAsync(userId, suggestion.WorkoutId, cancellationToken),
            cancellationToken);
    }

    private async Task ClaimAndRunAsync(CoachSuggestion suggestion, Func<Task> action, CancellationToken cancellationToken)
    {
        var outcome = await suggestionsRepository.ClaimAndRunAsync(suggestion, action, timeProvider.GetUtcNow(), cancellationToken);

        if (outcome == SuggestionApplyOutcome.NotPending)
        {
            throw new BusinessLogicException(ErrorCodes.CoachSuggestionNotPending, suggestion.Id);
        }
    }

    private async Task EnsureWorkoutUnchangedAsync(CoachSuggestion suggestion, CancellationToken cancellationToken)
    {
        var workout = suggestion.Workout ?? throw new BusinessLogicException(ErrorCodes.WorkoutNotFound, suggestion.WorkoutId);

        if (!IsUnchanged(ToSnapshots(workout), SuggestionSnapshots.Deserialize(suggestion.BeforeExercises)))
        {
            throw await ExpireAsStaleAsync(suggestion.Id, cancellationToken);
        }
    }

    private async Task<BusinessLogicException> ExpireAsStaleAsync(Guid id, CancellationToken cancellationToken)
    {
        await suggestionsRepository.SetStatusAsync([id], SuggestionStatus.Expired, timeProvider.GetUtcNow(), cancellationToken);

        return new BusinessLogicException(ErrorCodes.CoachSuggestionStale, id);
    }

    private async Task<BusinessLogicException> ExpireAsOutdatedAsync(Guid id, CancellationToken cancellationToken)
    {
        await suggestionsRepository.SetStatusAsync([id], SuggestionStatus.Expired, timeProvider.GetUtcNow(), cancellationToken);

        return new BusinessLogicException(ErrorCodes.CoachSuggestionOutdated, id);
    }

    private async Task<Workout> GetOwnedWorkoutAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken)
    {
        var workout = await workoutsRepository.GetByIdAsync(workoutId, cancellationToken);

        return workout is not null && workout.UserId == userId
            ? workout
            : throw new BusinessLogicException(ErrorCodes.WorkoutNotFound, workoutId);
    }

    private async Task<CoachSuggestion> GetPendingSuggestionAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var suggestion = await suggestionsRepository.GetByIdAsync(id, cancellationToken);

        if (suggestion is null || suggestion.UserId != userId)
        {
            throw new BusinessLogicException(ErrorCodes.CoachSuggestionNotFound, id);
        }

        if (suggestion.Status != SuggestionStatus.Pending || IsExpired(suggestion, timeProvider.GetUtcNow()))
        {
            throw new BusinessLogicException(ErrorCodes.CoachSuggestionNotPending, id);
        }

        return suggestion;
    }

    private async Task ExpireOldSuggestionsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        var pending = await suggestionsRepository.GetPendingByUserAsync(userId, cancellationToken);

        var expired = pending.Where(suggestion => IsExpired(suggestion, now)).Select(suggestion => suggestion.Id).ToList();

        if (expired.Count > 0)
        {
            await suggestionsRepository.SetStatusAsync(expired, SuggestionStatus.Expired, now, cancellationToken);
        }
    }

    private async Task<CoachSuggestionDto> ToDtoAsync(Guid userId, CoachSuggestion suggestion, string workoutName, CancellationToken cancellationToken)
    {
        var dtos = await ToDtosAsync(userId, [suggestion], _ => workoutName, cancellationToken);

        return dtos[0];
    }

    private async Task<IReadOnlyList<CoachSuggestionDto>> ToDtosAsync(
        Guid userId,
        IReadOnlyList<CoachSuggestion> suggestions,
        Func<CoachSuggestion, string> workoutNameOf,
        CancellationToken cancellationToken)
    {
        if (suggestions.Count == 0)
        {
            return [];
        }

        var exerciseIds = suggestions.SelectMany(suggestion => suggestion.ReferencedExerciseIds()).Distinct().ToList();

        var exerciseCards = exerciseIds.Count == 0
            ? []
            : (await exerciseCardsRepository.GetByIdsAsync(userId, exerciseIds, cancellationToken)).ToDictionary(card => card.Id);

        var splitDays = suggestions.Any(suggestion => suggestion.Kind == SuggestionKind.DeleteWorkout)
            ? await splitRepository.GetByUserAsync(userId, cancellationToken)
            : [];

        var dtos = new List<CoachSuggestionDto>(suggestions.Count);

        foreach (var suggestion in suggestions)
        {
            var isDeletion = suggestion.Kind == SuggestionKind.DeleteWorkout;

            IReadOnlyList<int> scheduledDays = isDeletion
                ? [.. splitDays.Where(day => day.WorkoutId == suggestion.WorkoutId).Select(day => day.Day)]
                : [];

            var sessionCount = isDeletion
                ? await sessionsRepository.CountFinishedByWorkoutAsync(userId, suggestion.WorkoutId, cancellationToken)
                : 0;

            dtos.Add(suggestion.ToDto(workoutNameOf(suggestion), exerciseCards, scheduledDays, sessionCount));
        }

        return dtos;
    }

    private static string TrimRationale(string rationale)
    {
        var trimmed = rationale.Trim();

        return trimmed.Length > RationaleMaximumLength ? CutAt(trimmed, RationaleMaximumLength) : trimmed;
    }

    private static string TrimUserMessage(string message)
    {
        var trimmed = message.Trim();
        var maximum = CoachProposalSettings.Default.UserMessageMaximumLength;

        return trimmed.Length > maximum ? $"{CutAt(trimmed, maximum - 1)}…" : trimmed;
    }

    private static string CutAt(string text, int length) =>
        char.IsHighSurrogate(text[length - 1]) ? text[..(length - 1)] : text[..length];

    private static List<SuggestionExerciseSnapshot> ToSnapshots(Workout workout) =>
        [.. workout.Exercises
            .OrderBy(entry => entry.Position)
            .Select(entry => new SuggestionExerciseSnapshot(
                entry.ExerciseId,
                entry.TargetSets,
                entry.RepsMin,
                entry.RepsMax,
                entry.WeightStepKg,
                entry.RirMin,
                entry.RirMax))];

    private static bool IsUnchanged(IReadOnlyList<SuggestionExerciseSnapshot> current, IReadOnlyList<SuggestionExerciseSnapshot> stored) =>
        current.Count == stored.Count
        && current.Zip(stored).All(pair =>
            pair.Second == (pair.Second.RirMin is null ? pair.First with { RirMin = null, RirMax = null } : pair.First));

    private static bool IsSameAsCurrent(IReadOnlyList<SuggestionExerciseSnapshot> current, IReadOnlyList<SuggestionExerciseSnapshot> proposed) =>
        current.Count == proposed.Count
        && current.Zip(proposed).All(pair =>
            pair.First.ExerciseId == pair.Second.ExerciseId
            && pair.First.TargetSets == pair.Second.TargetSets
            && (pair.Second.RepsMin is null || pair.Second.RepsMin == pair.First.RepsMin)
            && (pair.Second.RepsMax is null || pair.Second.RepsMax == pair.First.RepsMax)
            && (pair.Second.WeightStepKg is null || pair.Second.WeightStepKg == pair.First.WeightStepKg));

    private static bool IsExpired(CoachSuggestion suggestion, DateTimeOffset now) =>
        now - suggestion.CreatedAt > SuggestionLifetime;

    private static bool HasSameSettings(WorkoutExercise entry, WorkoutExercise other) =>
        ToCoachSettings(entry) == ToCoachSettings(other);

    private static bool IsValidChange(CoachExerciseSettings current, CoachExerciseSettings proposed) =>
        proposed != current
        && Math.Abs(proposed.Sets - current.Sets) <= MaximumSetChange
        && proposed.RepsMin <= proposed.RepsMax
        && proposed.RirMin <= proposed.RirMax;
}
