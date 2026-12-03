using System.Globalization;
using GymRatService.Common.Enums;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Extensions;
using GymRatService.Repository.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace GymRatService.Repository.Repositories;

public class ExerciseCardsRepository(GymRatDbContext context) : IExerciseCardsRepository
{
    public async Task<PagedResult<ExerciseCard>> GetAllAsync(Guid userId, ExerciseFilter filter, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var query = VisibleTo(userId)
            .AsNoTracking()
            .Include(exercise => exercise.SecondaryMuscles)
            .Include(exercise => exercise.Translations)
            .AsSplitQuery();

        query = query.Where(exercise => exercise.ArchivedAt == null ||
            (filter.IncludeArchived && context.SessionSets.Any(set =>
                set.ExerciseId == exercise.Id && set.Session!.UserId == userId && set.Session.FinishedAt != null)));

        if (!string.IsNullOrWhiteSpace(filter.Search.Term))
        {
            var term = filter.Search.Term.Trim().ToLower();
            var muscleTerm = term.Replace(" ", string.Empty);

            var matchingGroups = Enum.GetValues<MuscleGroup>()
                .Where(group => group.ToString().Contains(muscleTerm, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var matchingMuscles = Enum.GetValues<Muscle>()
                .Where(muscle => muscle.ToString().Contains(muscleTerm, StringComparison.OrdinalIgnoreCase))
                .ToList();

            query = query.Where(exercise =>
                exercise.Name.ToLower().Contains(term)
                || exercise.Translations.Any(translation => translation.Culture == culture && translation.Name.ToLower().Contains(term))
                || matchingGroups.Contains(exercise.MainMuscle)
                || exercise.SecondaryMuscles.Any(secondary => matchingMuscles.Contains(secondary.Muscle)));
        }

        if (!string.IsNullOrWhiteSpace(filter.Muscle))
        {
            var muscleName = filter.Muscle.Trim();

            MuscleGroup? mainMuscle = Enum.GetValues<MuscleGroup>()
                .Where(group => string.Equals(group.ToString(), muscleName, StringComparison.OrdinalIgnoreCase))
                .Select(group => (MuscleGroup?)group)
                .FirstOrDefault();

            query = mainMuscle is { } selected
                ? query.Where(exercise => exercise.MainMuscle == selected)
                : query.Where(_ => false);
        }

        if (filter.Equipment is { } equipment)
        {
            query = query.Where(exercise => exercise.Equipment == equipment);
        }

        if (filter.Pattern is { } pattern)
        {
            query = query.Where(exercise => exercise.MovementPattern == pattern);
        }

        var direction = filter.Sort.Direction;

        var sorted = (filter.Sort.By ?? ExerciseSortField.Name) switch
        {
            ExerciseSortField.MainMuscle => query.OrderByDirection(exercise => exercise.MainMuscle, direction),
            ExerciseSortField.Difficulty => query.OrderByDirection(exercise => exercise.Difficulty, direction),
            _ => query.OrderByDirection(
                exercise => exercise.Translations.Where(translation => translation.Culture == culture).Select(translation => translation.Name).FirstOrDefault()
                    ?? exercise.Translations.Where(translation => translation.Culture == "en").Select(translation => translation.Name).FirstOrDefault()
                    ?? exercise.Name,
                direction),
        };

        return await sorted
            .ThenBy(exercise => exercise.Name)
            .ThenBy(exercise => exercise.Id)
            .ToPagedResultAsync(filter.Pagination, cancellationToken);
    }

    public async Task<ExerciseCard?> GetByIdAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        return await VisibleTo(userId)
            .AsNoTracking()
            .Include(exercise => exercise.SecondaryMuscles)
            .Include(exercise => exercise.Translations)
            .AsSplitQuery()
            .FirstOrDefaultAsync(exercise => exercise.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<ExerciseCard>> GetByIdsAsync(Guid userId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        return await VisibleTo(userId)
            .AsNoTracking()
            .Where(exercise => ids.Contains(exercise.Id))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ExerciseCard>> GetCatalogVariantsAsync(
        ExerciseCard exercise, IReadOnlyCollection<Guid> excludedIds, int count, CancellationToken cancellationToken)
    {
        return await context.Exercises
            .AsNoTracking()
            .Where(candidate => candidate.OwnerId == null && candidate.ArchivedAt == null
                && candidate.Id != exercise.Id && !excludedIds.Contains(candidate.Id)
                && candidate.MainMuscle == exercise.MainMuscle
                && candidate.MovementPattern != null && candidate.MovementPattern == exercise.MovementPattern)
            .OrderBy(candidate => candidate.Equipment == exercise.Equipment ? 0 : 1)
            .ThenBy(candidate => candidate.Name)
            .ThenBy(candidate => candidate.Id)
            .Take(count)
            .ToListAsync(cancellationToken);
    }

    public Task<ExerciseCard?> GetOwnedActiveAsync(Guid userId, Guid id, CancellationToken cancellationToken) =>
        context.Exercises.SingleOrDefaultAsync(exercise =>
            exercise.Id == id && exercise.OwnerId == userId && exercise.ArchivedAt == null, cancellationToken);

    public async Task<CustomExerciseSaveResult> SaveCustomAsync(ExerciseCard exercise, CancellationToken cancellationToken)
    {
        if (exercise.Id == Guid.Empty)
        {
            context.Exercises.Add(exercise);
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return CustomExerciseSaveResult.Saved;
        }
        catch (DbUpdateConcurrencyException)
        {
            return CustomExerciseSaveResult.Archived;
        }
        catch (DbUpdateException exception) when (exception.IsUniqueViolation())
        {
            return CustomExerciseSaveResult.DuplicateName;
        }
    }

    private IQueryable<ExerciseCard> VisibleTo(Guid userId) =>
        context.Exercises.Where(exercise => exercise.OwnerId == null || exercise.OwnerId == userId);
}
