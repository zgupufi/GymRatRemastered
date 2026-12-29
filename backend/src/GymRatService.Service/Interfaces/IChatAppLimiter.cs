namespace GymRatService.Service.Interfaces;

public interface IChatAppLimiter
{
    Task ReserveCallAsync(CancellationToken cancellationToken);

    Task PauseAsync(CancellationToken cancellationToken);
}
