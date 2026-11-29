using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.Errors;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Mapping;

namespace GymRatService.Service.Services;

public class ExercisesService(
    IExerciseCardsRepository exerciseCardsRepository) : IExercisesService
{
    public async Task<PagedResult<ExerciseDto>> GetExercisesAsync(Guid userId, ExerciseFilter filter, CancellationToken cancellationToken)
    {
        var exercises = await exerciseCardsRepository.GetAllAsync(userId, filter, cancellationToken);

        return exercises.Map(exercise => exercise.ToDto());
    }

    public async Task<ExerciseDto> GetExerciseAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var exercise = await exerciseCardsRepository.GetByIdAsync(userId, id, cancellationToken)
            ?? throw new BusinessLogicException(ErrorCodes.ExerciseNotFound, id);

        return exercise.ToDto();
    }

    public async Task<ExerciseDto> CreateCustomAsync(Guid userId, SaveCustomExerciseRequest request, CancellationToken cancellationToken)
    {
        var exercise = new ExerciseCard { OwnerId = userId, Difficulty = null, MovementPattern = null };
        ApplyCustomFields(exercise, request);
        await SaveCustomAsync(exercise, cancellationToken);
        return exercise.ToDto();
    }

    public async Task<ExerciseDto> UpdateCustomAsync(Guid userId, Guid id, SaveCustomExerciseRequest request, CancellationToken cancellationToken)
    {
        var exercise = await GetOwnedActiveAsync(userId, id, cancellationToken);
        ApplyCustomFields(exercise, request);
        await SaveCustomAsync(exercise, cancellationToken);
        return exercise.ToDto();
    }

    public async Task ArchiveCustomAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var exercise = await GetOwnedActiveAsync(userId, id, cancellationToken);
        exercise.ArchivedAt = TimeProvider.System.GetUtcNow();
        await SaveCustomAsync(exercise, cancellationToken);
    }

    private async Task<ExerciseCard> GetOwnedActiveAsync(Guid userId, Guid id, CancellationToken cancellationToken) =>
        await exerciseCardsRepository.GetOwnedActiveAsync(userId, id, cancellationToken)
            ?? throw new BusinessLogicException(ErrorCodes.ExerciseNotFound, id);

    private async Task SaveCustomAsync(ExerciseCard exercise, CancellationToken cancellationToken)
    {
        var result = await exerciseCardsRepository.SaveCustomAsync(exercise, cancellationToken);
        switch (result)
        {
            case CustomExerciseSaveResult.DuplicateName:
                throw new BusinessLogicException(ErrorCodes.DuplicateCustomExerciseName);
            case CustomExerciseSaveResult.Archived:
                throw new BusinessLogicException(ErrorCodes.ExerciseNotFound, exercise.Id);
        }
    }

    private static void ApplyCustomFields(ExerciseCard exercise, SaveCustomExerciseRequest request)
    {
        exercise.Name = request.Name!.Trim();
        exercise.NormalizedName = exercise.Name.ToUpperInvariant();
        exercise.MainMuscle = request.MainMuscle!.Value;
        exercise.Equipment = request.Equipment!.Value;
        exercise.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        exercise.YoutubeLink = string.IsNullOrWhiteSpace(request.YoutubeLink) ? null : request.YoutubeLink.Trim();
    }
}
