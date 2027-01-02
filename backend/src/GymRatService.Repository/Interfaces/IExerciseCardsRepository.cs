using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;

namespace GymRatService.Repository.Interfaces;

public interface IExerciseCardsRepository
{
    Task<PagedResult<ExerciseCard>> GetAllAsync(Guid userId, ExerciseFilter filter, CancellationToken cancellationToken);

    Task<ExerciseCard?> GetByIdAsync(Guid userId, Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExerciseCard>> GetByIdsAsync(Guid userId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExerciseCard>> GetCatalogVariantsAsync(ExerciseCard exercise, IReadOnlyCollection<Guid> excludedIds, int count, CancellationToken cancellationToken);

    Task<ExerciseCard?> GetOwnedActiveAsync(Guid userId, Guid id, CancellationToken cancellationToken);

    Task<ExerciseCard?> GetOwnedArchivedAsync(Guid userId, Guid id, CancellationToken cancellationToken);

    Task<ExerciseCard?> FindOwnedByNameAsync(Guid userId, string normalizedName, CancellationToken cancellationToken);

    Task<bool> IsOwnedActiveAsync(Guid userId, Guid id, CancellationToken cancellationToken);

    Task<CustomExerciseSaveResult> CreateCustomAsync(ExerciseCard exercise, int limit, CancellationToken cancellationToken);

    Task<CustomExerciseSaveResult> SaveCustomAsync(ExerciseCard exercise, CancellationToken cancellationToken);
}

public enum CustomExerciseSaveResult
{
    Saved,
    DuplicateName,
    Archived,
    LimitReached,
}
