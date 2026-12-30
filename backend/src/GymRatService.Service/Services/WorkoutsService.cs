using GymRatService.Common.Constants;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Errors;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Mapping;

namespace GymRatService.Service.Services;

public class WorkoutsService(
    IWorkoutsRepository workoutsRepository,
    IExerciseCardsRepository exerciseCardsRepository,
    TimeProvider timeProvider) : IWorkoutsService
{
    private const int MaximumWorkouts = 100;

    private const int RecentWorkoutLimit = 20;

    public async Task<PagedResult<WorkoutSummaryDto>> GetWorkoutSummariesAsync(Guid userId, WorkoutFilter filter, CancellationToken cancellationToken)
    {
        var workouts = await workoutsRepository.GetByUserAsync(userId, filter, cancellationToken);

        return workouts.Map(workout => workout.ToSummaryDto());
    }

    public async Task<WorkoutDto> GetWorkoutAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var workout = await GetOwnedWorkoutAsync(userId, id, cancellationToken);

        return workout.ToDto();
    }

    public async Task<CreateWorkoutResponse> CreateWorkoutAsync(Guid userId, CreateWorkoutRequest request, CancellationToken cancellationToken)
    {
        await EnsureRoomForAnotherWorkoutAsync(userId, cancellationToken);

        var workout = new Workout
        {
            UserId = userId,
            Name = request.Name.Trim(),
            CreatedAt = timeProvider.GetUtcNow(),
        };

        await workoutsRepository.AddAsync(workout, cancellationToken);

        return new CreateWorkoutResponse(workout.Id);
    }

    public async Task RenameWorkoutAsync(Guid userId, Guid id, RenameWorkoutRequest request, CancellationToken cancellationToken)
    {
        await GetOwnedWorkoutAsync(userId, id, cancellationToken);

        await workoutsRepository.RenameAsync(id, request.Name.Trim(), cancellationToken);
    }

    public async Task<CreateWorkoutResponse> CreateWorkoutWithExercisesAsync(Guid userId, CreateWorkoutRequest request, ReplaceWorkoutExercisesRequest exercises, CancellationToken cancellationToken)
    {
        await EnsureRoomForAnotherWorkoutAsync(userId, cancellationToken);

        var workout = new Workout
        {
            UserId = userId,
            Name = request.Name.Trim(),
            CreatedAt = timeProvider.GetUtcNow(),
        };

        workout.Exercises = await BuildEntriesAsync(userId, workout, exercises, cancellationToken);

        await workoutsRepository.AddAsync(workout, cancellationToken);

        return new CreateWorkoutResponse(workout.Id);
    }

    public async Task<IReadOnlyList<RecentWorkoutDto>> GetRecentWorkoutsAsync(Guid userId, TimeSpan age, CancellationToken cancellationToken)
    {
        var since = timeProvider.GetUtcNow() - age;
        var newest = await workoutsRepository.GetNewestAsync(userId, RecentWorkoutLimit, cancellationToken);

        return [.. newest
            .Where(workout => workout.CreatedAt >= since)
            .Select(workout => new RecentWorkoutDto(workout.Id, workout.Name, [.. workout.Exercises.OrderBy(entry => entry.Position).Select(entry => entry.ExerciseId)]))];
    }

    public async Task ReplaceWorkoutExercisesAsync(Guid userId, Guid id, ReplaceWorkoutExercisesRequest request, CancellationToken cancellationToken)
    {
        var workout = await GetOwnedWorkoutAsync(userId, id, cancellationToken);

        var entries = await BuildEntriesAsync(userId, workout, request, cancellationToken);

        var result = await workoutsRepository.ReplaceExercisesAsync(id, entries, request.PreviousExerciseIds, cancellationToken);

        if (result == ReplaceExercisesResult.WorkoutNotFound)
        {
            throw new BusinessLogicException(ErrorCodes.WorkoutNotFound, id);
        }

        if (result == ReplaceExercisesResult.Changed)
        {
            throw new BusinessLogicException(ErrorCodes.WorkoutChanged, id);
        }
    }

    private async Task EnsureRoomForAnotherWorkoutAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await workoutsRepository.CountByUserAsync(userId, cancellationToken) >= MaximumWorkouts)
        {
            throw new BusinessLogicException(ErrorCodes.TooManyWorkouts);
        }
    }

    private async Task<List<WorkoutExercise>> BuildEntriesAsync(Guid userId, Workout workout, ReplaceWorkoutExercisesRequest request, CancellationToken cancellationToken)
    {
        var requestedIds = request.Exercises.Select(entry => entry.ExerciseId).ToList();
        var exerciseIds = requestedIds.Distinct().ToList();

        var cards = await exerciseCardsRepository.GetByIdsAsync(userId, exerciseIds, cancellationToken);

        if (cards.Count != exerciseIds.Count || !workout.CanRetainArchivedExercises(cards, requestedIds))
        {
            throw new BusinessLogicException(ErrorCodes.WorkoutExerciseNotFound);
        }

        var equipment = cards.ToDictionary(card => card.Id, card => card.Equipment);
        var existing = workout.Exercises
            .OrderBy(entry => entry.Position)
            .GroupBy(entry => entry.ExerciseId)
            .ToDictionary(group => group.Key, group => group.ToList());
        var occurrences = new Dictionary<Guid, int>();
        var now = timeProvider.GetUtcNow();

        return request.Exercises
            .Select((entry, index) =>
            {
                var occurrence = occurrences.GetValueOrDefault(entry.ExerciseId);
                occurrences[entry.ExerciseId] = occurrence + 1;
                var previous = existing.GetValueOrDefault(entry.ExerciseId)?.ElementAtOrDefault(occurrence);
                var keptStepKg = previous?.WeightStepKg ?? WeightSteps.ForEquipment(equipment[entry.ExerciseId]);
                var stepKg = entry.WeightStepKg ?? keptStepKg;

                return new WorkoutExercise
                {
                    WorkoutId = workout.Id,
                    ExerciseId = entry.ExerciseId,
                    Position = index + 1,
                    TargetSets = entry.TargetSets,
                    RepsMin = entry.RepsMin ?? previous?.RepsMin ?? RepRanges.DefaultMin,
                    RepsMax = entry.RepsMax ?? previous?.RepsMax ?? RepRanges.DefaultMax,
                    RirMin = entry.RirMin ?? previous?.RirMin ?? EffortZones.DefaultMin,
                    RirMax = entry.RirMax ?? previous?.RirMax ?? EffortZones.DefaultMax,
                    WeightStepKg = stepKg,
                    WeightStepChosenAt = stepKg == keptStepKg ? previous?.WeightStepChosenAt : now,
                };
            })
            .ToList();
    }

    public async Task DeleteWorkoutAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        await GetOwnedWorkoutAsync(userId, id, cancellationToken);

        await workoutsRepository.DeleteAsync(id, cancellationToken);
    }

    private async Task<Workout> GetOwnedWorkoutAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var workout = await workoutsRepository.GetByIdAsync(id, cancellationToken);

        return workout is not null && workout.UserId == userId
            ? workout
            : throw new BusinessLogicException(ErrorCodes.WorkoutNotFound, id);
    }
}
