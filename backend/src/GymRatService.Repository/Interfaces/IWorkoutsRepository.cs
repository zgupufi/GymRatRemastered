using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;

namespace GymRatService.Repository.Interfaces;

public interface IWorkoutsRepository
{
    Task<PagedResult<Workout>> GetByUserAsync(Guid userId, WorkoutFilter filter, CancellationToken cancellationToken);

    Task<Workout?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task AddAsync(Workout workout, CancellationToken cancellationToken);

    Task RenameAsync(Guid id, string name, CancellationToken cancellationToken);

    Task<string?> GetNameAsync(Guid userId, Guid id, CancellationToken cancellationToken);

    Task<WorkoutExercise?> GetEntryAsync(Guid userId, Guid workoutId, Guid exerciseId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Workout>> GetByNameAsync(Guid userId, string name, CancellationToken cancellationToken);

    Task<int> CountByUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<ReplaceExercisesResult> ReplaceExercisesAsync(
        Guid id, IReadOnlyList<WorkoutExercise> exercises, IReadOnlyList<Guid>? previousExerciseIds, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken);
}

public enum ReplaceExercisesResult
{
    Replaced,
    WorkoutNotFound,
    Changed,
}
