using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.Filtering;
using GymRatService.Service.Progression;

namespace GymRatService.Service.Interfaces;

public interface ISessionsService
{
    Task<SessionHistoryDto> GetHistoryAsync(Guid userId, SessionHistoryFilter filter, CancellationToken cancellationToken);

    Task<SessionDetailDto> GetFinishedSessionAsync(Guid userId, Guid id, CancellationToken cancellationToken);

    Task CorrectSessionAsync(Guid userId, Guid id, CorrectSessionRequest request, CancellationToken cancellationToken);

    Task DeleteFinishedSessionAsync(Guid userId, Guid id, CancellationToken cancellationToken);

    Task<StartSessionResponse> StartSessionAsync(Guid userId, StartSessionRequest request, CancellationToken cancellationToken);

    Task<ActiveSessionDto> GetActiveSessionAsync(Guid userId, CancellationToken cancellationToken);

    Task SaveReadinessAsync(Guid userId, Guid id, SaveReadinessRequest request, CancellationToken cancellationToken);

    Task SaveExerciseSetsAsync(Guid userId, Guid id, Guid exerciseId, SaveExerciseSetsRequest request, CancellationToken cancellationToken);

    Task RecoverSessionAsync(Guid userId, RecoveredSessionRequest request, CancellationToken cancellationToken);

    Task SaveCorrectedSetsAsync(Guid userId, Guid id, Guid exerciseId, CorrectedSetsRequest request, CancellationToken cancellationToken);

    Task FinishSessionAsync(Guid userId, Guid id, CancellationToken cancellationToken);

    Task<LastSessionDto> GetLastSessionAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken);

    Task<ExerciseProgressResponseDto> GetExerciseProgressAsync(Guid userId, Guid exerciseId, ProgressFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExerciseTargetDto>> GetTargetsAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken);

    Task<WorkoutInsights> GetTargetInsightsAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, StrengthState>> GetWorkoutStrengthStatesAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExerciseHistoryDto>> GetExerciseHistoryAsync(Guid userId, Guid exerciseId, CancellationToken cancellationToken);
}
