namespace GymRatService.Service.Interfaces;

public interface ILoginAttemptLimiter
{
    void RegisterAttempt(string key);

    void Reset(string key);
}
