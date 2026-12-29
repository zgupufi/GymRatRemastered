using GymRatService.Repository.Interfaces;
using GymRatService.Service.Interfaces;

namespace GymRatService.Service.Services;

public class AbandonedSessionsService(ISessionsRepository sessionsRepository, TimeProvider timeProvider) : IAbandonedSessionsService
{
    public async Task CloseAsync(Guid userId, CancellationToken cancellationToken)
    {
        var open = await sessionsRepository.GetOpenHeaderAsync(userId, cancellationToken);
        var now = timeProvider.GetUtcNow();

        if (open is null || !ActiveSessions.IsAbandoned(open, now))
        {
            return;
        }

        await sessionsRepository.CloseOpenAsync(
            userId, open.Id, (session, setIds) => ActiveSessions.EndAtLastSet(session, setIds, now), cancellationToken);
    }
}
