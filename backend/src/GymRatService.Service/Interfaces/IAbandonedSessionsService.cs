namespace GymRatService.Service.Interfaces;

public interface IAbandonedSessionsService
{
    Task CloseAsync(Guid userId, CancellationToken cancellationToken);
}
