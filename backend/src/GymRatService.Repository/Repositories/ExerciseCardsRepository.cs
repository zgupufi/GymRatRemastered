using System.Globalization;
using GymRatService.Common.Enums;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Extensions;
using GymRatService.Repository.Interfaces;
using GymRatService.Repository.Search;
using Microsoft.EntityFrameworkCore;

namespace GymRatService.Repository.Repositories;

public class ExerciseCardsRepository(GymRatDbContext context) : IExerciseCardsRepository
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, SemaphoreSlim> CreateGates = new();

    private static readonly Dictionary<string, string> MuscleShortForms = new()
    {
        ["abs"] = nameof(MuscleGroup.Core),
        ["pecs"] = nameof(MuscleGroup.Chest),
        ["tris"] = nameof(MuscleGroup.Triceps),
        ["bis"] = nameof(MuscleGroup.Biceps),
    };

    public async Task<PagedResult<ExerciseCard>> GetAllAsync(Guid userId, ExerciseFilter filter, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var visible = VisibleTo(userId)
            .AsNoTracking()
            .Where(exercise => exercise.ArchivedAt == null ||
                (filter.IncludeArchived && context.SessionSets.Any(set =>
                    set.ExerciseId == exercise.Id && set.Session!.UserId == userId && set.Session.FinishedAt != null)));

        if (!string.IsNullOrWhiteSpace(filter.Muscle))
        {
            visible = ApplyMuscle(visible, filter.Muscle.Trim());
        }

        if (filter.Equipment is { } equipment)
        {
            visible = visible.Where(exercise => exercise.Equipment == equipment);
        }

        if (filter.Pattern is { } pattern)
        {
            visible = visible.Where(exercise => exercise.MovementPattern == pattern);
        }

        var searchQuery = ExerciseSearchMatcher.Parse(filter.Search.Term);
        var withDetails = (IQueryable<ExerciseCard> source) => source
            .Include(exercise => exercise.SecondaryMuscles)
            .Include(exercise => exercise.Translations)
            .AsSplitQuery();

        if (searchQuery.IsEmpty && searchQuery.HasText)
        {
            return new PagedResult<ExerciseCard>([], filter.Pagination.Page, filter.Pagination.PageSize, 0);
        }

        if (searchQuery.IsEmpty)
        {
            return await SortAndPageAsync(withDetails(visible), filter, culture, cancellationToken);
        }

        var ranked = await RankAsync(visible, searchQuery, culture, filter.Sort.Direction, cancellationToken);

        if (filter.Sort.By is not null)
        {
            var matchedIds = ranked.Select(entry => entry.Id).ToList();

            return await SortAndPageAsync(withDetails(visible.Where(exercise => matchedIds.Contains(exercise.Id))), filter, culture, cancellationToken);
        }

        var pageIds = ranked.Skip(filter.Pagination.Skip).Take(filter.Pagination.PageSize).Select(entry => entry.Id).ToList();
        var cards = await withDetails(visible.Where(exercise => pageIds.Contains(exercise.Id))).ToListAsync(cancellationToken);
        var byId = cards.ToDictionary(card => card.Id);
        var items = pageIds.Where(byId.ContainsKey).Select(id => byId[id]).ToList();

        return new PagedResult<ExerciseCard>(items, filter.Pagination.Page, filter.Pagination.PageSize, ranked.Count);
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

    public Task<ExerciseCard?> GetOwnedArchivedAsync(Guid userId, Guid id, CancellationToken cancellationToken) =>
        context.Exercises.SingleOrDefaultAsync(exercise =>
            exercise.Id == id && exercise.OwnerId == userId && exercise.ArchivedAt != null, cancellationToken);

    public Task<ExerciseCard?> FindOwnedByNameAsync(Guid userId, string normalizedName, CancellationToken cancellationToken) =>
        context.Exercises.AsNoTracking().SingleOrDefaultAsync(exercise =>
            exercise.OwnerId == userId && exercise.NormalizedName == normalizedName, cancellationToken);

    public Task<bool> IsOwnedActiveAsync(Guid userId, Guid id, CancellationToken cancellationToken) =>
        context.Exercises.AsNoTracking().AnyAsync(exercise =>
            exercise.Id == id && exercise.OwnerId == userId && exercise.ArchivedAt == null, cancellationToken);

    public async Task<CustomExerciseSaveResult> CreateCustomAsync(ExerciseCard exercise, int limit, CancellationToken cancellationToken)
    {
        var gate = CreateGates.GetOrAdd(exercise.OwnerId!.Value, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);

        try
        {
            return await CreateCustomLockedAsync(exercise, limit, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<CustomExerciseSaveResult> CreateCustomLockedAsync(ExerciseCard exercise, int limit, CancellationToken cancellationToken)
    {
        var ownerId = exercise.OwnerId;
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        await context.Users
            .Where(user => user.Id == ownerId)
            .ExecuteUpdateAsync(update => update.SetProperty(user => user.Email, user => user.Email), cancellationToken);

        if (await context.Exercises.CountAsync(owned => owned.OwnerId == ownerId, cancellationToken) >= limit)
        {
            return CustomExerciseSaveResult.LimitReached;
        }

        context.Exercises.Add(exercise);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsUniqueViolation())
        {
            return CustomExerciseSaveResult.DuplicateName;
        }

        await transaction.CommitAsync(cancellationToken);
        return CustomExerciseSaveResult.Saved;
    }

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

    private static IQueryable<ExerciseCard> ApplyMuscle(IQueryable<ExerciseCard> query, string muscleName)
    {
        var name = MuscleShortForms.GetValueOrDefault(muscleName.ToLowerInvariant(), muscleName);

        MuscleGroup? mainMuscle = Enum.GetValues<MuscleGroup>()
            .Where(group => string.Equals(group.ToString(), name, StringComparison.OrdinalIgnoreCase))
            .Select(group => (MuscleGroup?)group)
            .FirstOrDefault();

        if (mainMuscle is { } selected)
        {
            return query.Where(exercise => exercise.MainMuscle == selected);
        }

        Muscle? secondaryMuscle = Enum.GetValues<Muscle>()
            .Where(muscle => string.Equals(muscle.ToString(), name, StringComparison.OrdinalIgnoreCase))
            .Select(muscle => (Muscle?)muscle)
            .FirstOrDefault();

        return secondaryMuscle is { } secondary
            ? query.Where(exercise => exercise.SecondaryMuscles.Any(entry => entry.Muscle == secondary))
            : query.Where(_ => false);
    }

    private static async Task<PagedResult<ExerciseCard>> SortAndPageAsync(
        IQueryable<ExerciseCard> query, ExerciseFilter filter, string culture, CancellationToken cancellationToken)
    {
        var direction = filter.Sort.Direction;

        var sorted = (filter.Sort.By ?? ExerciseSortField.Name) switch
        {
            ExerciseSortField.MainMuscle => query.OrderByDirection(exercise => exercise.MainMuscle, direction),
            ExerciseSortField.Difficulty => query
                .OrderBy(exercise => exercise.Difficulty == null)
                .ThenByDirection(
                    exercise => exercise.Difficulty == Difficulty.Beginner ? 0 : exercise.Difficulty == Difficulty.Intermediate ? 1 : 2,
                    direction),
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

    private async Task<List<RankedExercise>> RankAsync(
        IQueryable<ExerciseCard> visible,
        ExerciseSearchQuery searchQuery,
        string culture,
        SortDirection direction,
        CancellationToken cancellationToken)
    {
        var rows = await visible
            .Select(exercise => new
            {
                exercise.Id,
                exercise.Name,
                exercise.Equipment,
                exercise.MainMuscle,
                Translations = exercise.Translations
                    .Where(translation => translation.Culture == culture || translation.Culture == "en")
                    .Select(translation => new { translation.Culture, translation.Name, translation.SearchTerms })
                    .ToList(),
                Secondary = exercise.SecondaryMuscles.Select(entry => entry.Muscle).ToList(),
            })
            .ToListAsync(cancellationToken);

        var ranked = new List<RankedExercise>();

        foreach (var row in rows)
        {
            var displayName = row.Translations.FirstOrDefault(translation => translation.Culture == culture)?.Name
                ?? row.Translations.FirstOrDefault(translation => translation.Culture == "en")?.Name
                ?? row.Name;
            var names = row.Translations.Select(translation => translation.Name).Prepend(row.Name).Distinct().ToList();
            var terms = row.Translations
                .Select(translation => translation.SearchTerms)
                .Where(terms => !string.IsNullOrWhiteSpace(terms))
                .Select(terms => terms!)
                .ToList();
            var candidate = new ExerciseSearchCandidate(row.Id, names, displayName, terms, row.Equipment, row.MainMuscle, row.Secondary);

            if (ExerciseSearchMatcher.Match(searchQuery, candidate) is { } rank)
            {
                ranked.Add(new RankedExercise(row.Id, rank, displayName, row.Name));
            }
        }

        var ordered = ranked.OrderBy(entry => entry.Rank);

        return (direction == SortDirection.Descending
                ? ordered.ThenByDescending(entry => entry.DisplayName, StringComparer.OrdinalIgnoreCase)
                : ordered.ThenBy(entry => entry.DisplayName, StringComparer.OrdinalIgnoreCase))
            .ThenBy(entry => entry.Name, StringComparer.Ordinal)
            .ThenBy(entry => entry.Id)
            .ToList();
    }

    private sealed record RankedExercise(Guid Id, ExerciseSearchRank Rank, string DisplayName, string Name);

    private IQueryable<ExerciseCard> VisibleTo(Guid userId) =>
        context.Exercises.Where(exercise => exercise.OwnerId == null || exercise.OwnerId == userId);
}
