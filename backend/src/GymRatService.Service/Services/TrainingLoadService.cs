using GymRatService.Repository.Interfaces;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Mapping;
using GymRatService.Service.Progression;

namespace GymRatService.Service.Services;

public class TrainingLoadService(
    ISessionsRepository sessionsRepository,
    TimeProvider timeProvider) : ITrainingLoadService
{
    public async Task<TrainingLoadState> GetTrainingLoadAsync(Guid userId, CancellationToken cancellationToken)
    {
        var settings = TrainingLoadSettings.Default;
        var now = timeProvider.GetUtcNow();
        var baselineStart = now - settings.BaselineWindow;

        var sessions = await sessionsRepository.GetFinishedStartedBetweenAsync(userId, baselineStart, now, cancellationToken);
        var hasHistoryBeforeBaseline = await sessionsRepository.HasFinishedStartedByAsync(userId, baselineStart, cancellationToken);

        return TrainingLoadCalculator.Calculate(
            sessions.Select(session => session.ToTrainingLoadSession()).ToList(),
            hasHistoryBeforeBaseline,
            now,
            settings);
    }
}
