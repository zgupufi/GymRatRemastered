using GymRatService.Common.Errors;
using GymRatService.Common.Settings;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;
using Microsoft.Extensions.Options;

namespace GymRatService.Service.Services;

public class ChatAppLimiter(ICoachAppUsageRepository repository, IOptions<AiCoachSettings> options, TimeProvider timeProvider) : IChatAppLimiter
{
    private const int MaximumAttempts = 10;

    public Task ReserveCallAsync(CancellationToken cancellationToken) =>
        SaveAsync(Reserve, cancellationToken);

    public Task PauseAsync(CancellationToken cancellationToken) =>
        SaveAsync((stored, today, now) =>
        {
            var usage = Copy(stored, today, now);
            usage.PausedUntil = now.AddSeconds(options.Value.AppPauseSeconds);

            return usage;
        }, cancellationToken);

    private CoachAppUsage Reserve(CoachAppUsage? stored, DateOnly today, DateTimeOffset now)
    {
        var settings = options.Value;
        var usage = Copy(stored, today, now);

        if (usage.PausedUntil > now)
        {
            throw new BusinessLogicException(ErrorCodes.ChatProviderBusy);
        }

        if (usage.CallCount >= settings.AppDailyCallLimit)
        {
            throw new BusinessLogicException(ErrorCodes.ChatAppLimitReached);
        }

        if (now - usage.MinuteStartedAt >= TimeSpan.FromMinutes(1))
        {
            usage.MinuteStartedAt = now;
            usage.MinuteCalls = 0;
        }

        if (usage.MinuteCalls >= settings.AppCallsPerMinute)
        {
            throw new BusinessLogicException(ErrorCodes.ChatProviderBusy);
        }

        usage.CallCount++;
        usage.MinuteCalls++;

        return usage;
    }

    private async Task SaveAsync(Func<CoachAppUsage?, DateOnly, DateTimeOffset, CoachAppUsage> apply, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MaximumAttempts; attempt++)
        {
            var now = timeProvider.GetUtcNow();
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            var stored = await repository.GetByDayAsync(today, cancellationToken);
            var usage = apply(stored, today, now);

            var saved = stored is null
                ? await repository.TryAddAsync(usage, cancellationToken)
                : await repository.TryUpdateAsync(usage, stored.Version, cancellationToken);

            if (saved)
            {
                return;
            }
        }

        throw new BusinessLogicException(ErrorCodes.ChatProviderBusy);
    }

    private static CoachAppUsage Copy(CoachAppUsage? stored, DateOnly today, DateTimeOffset now) => new()
    {
        Day = today,
        CallCount = stored?.CallCount ?? 0,
        MinuteStartedAt = stored?.MinuteStartedAt ?? now,
        MinuteCalls = stored?.MinuteCalls ?? 0,
        PausedUntil = stored?.PausedUntil,
        Version = stored?.Version ?? 0,
    };
}
