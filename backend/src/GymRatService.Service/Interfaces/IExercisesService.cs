using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.Filtering;

namespace GymRatService.Service.Interfaces;

public interface IExercisesService
{
    Task<PagedResult<ExerciseDto>> GetExercisesAsync(Guid userId, ExerciseFilter filter, CancellationToken cancellationToken);

    Task<ExerciseDto> GetExerciseAsync(Guid userId, Guid id, CancellationToken cancellationToken);

    Task<ExerciseDto> CreateCustomAsync(Guid userId, SaveCustomExerciseRequest request, CancellationToken cancellationToken);

    Task<ExerciseDto> UpdateCustomAsync(Guid userId, Guid id, SaveCustomExerciseRequest request, CancellationToken cancellationToken);

    Task ArchiveCustomAsync(Guid userId, Guid id, CancellationToken cancellationToken);

    Task RestoreCustomAsync(Guid userId, Guid id, CancellationToken cancellationToken);
}
