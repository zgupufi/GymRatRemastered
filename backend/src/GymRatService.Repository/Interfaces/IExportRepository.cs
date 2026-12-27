using GymRatService.Common.DTOs.Export;
using GymRatService.Repository.Entities;

namespace GymRatService.Repository.Interfaces;

public interface IExportRepository
{
    Task<IReadOnlyList<Workout>> GetWorkoutsAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<WorkoutSession>> GetSessionsAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CoachSuggestion>> GetCoachSuggestionsAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, string>> GetExerciseNamesAsync(IReadOnlyCollection<Guid> exerciseIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<Deload>> GetDeloadsAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<SessionJointAche>> GetJointAchesAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExerciseCard>> GetCustomExercisesAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExportSetRowDto>> GetSetRowsAsync(Guid userId, int skipSessions, int sessionCount, CancellationToken cancellationToken);
}
