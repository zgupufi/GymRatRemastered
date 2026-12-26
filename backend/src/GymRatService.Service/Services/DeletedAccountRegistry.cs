using GymRatService.Common.Settings;
using GymRatService.Service.Interfaces;
using Microsoft.Extensions.Options;

namespace GymRatService.Service.Services;

public class DeletedAccountRegistry(IOptions<JwtSettings> options, TimeProvider timeProvider) : IDeletedAccountRegistry
{
    private const int ToleranceMinutes = 5;

    private readonly Dictionary<Guid, DateTimeOffset> _deleted = [];

    private readonly Lock _lock = new();

    public void Add(Guid userId)
    {
        var now = timeProvider.GetUtcNow();

        lock (_lock)
        {
            RemoveExpired(now);
            _deleted[userId] = now.AddMinutes(options.Value.ExpiryMinutes + ToleranceMinutes);
        }
    }

    public bool Contains(Guid userId)
    {
        var now = timeProvider.GetUtcNow();

        lock (_lock)
        {
            RemoveExpired(now);

            return _deleted.ContainsKey(userId);
        }
    }

    private void RemoveExpired(DateTimeOffset now)
    {
        foreach (var (userId, expiresAt) in _deleted.Where(entry => entry.Value <= now).ToList())
        {
            _deleted.Remove(userId);
        }
    }
}
