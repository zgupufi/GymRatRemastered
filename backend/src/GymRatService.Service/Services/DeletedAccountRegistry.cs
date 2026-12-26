using GymRatService.Common.Settings;
using GymRatService.Service.Interfaces;
using Microsoft.Extensions.Options;

namespace GymRatService.Service.Services;

public class DeletedAccountRegistry(IOptions<JwtSettings> options, TimeProvider timeProvider) : IDeletedAccountRegistry
{
    private const int ToleranceMinutes = 2;

    private readonly Dictionary<Guid, DateTimeOffset> _deleted = [];

    private readonly Lock _lock = new();

    public void Add(Guid userId)
    {
        var now = timeProvider.GetUtcNow();

        lock (_lock)
        {
            foreach (var (id, _) in _deleted.Where(entry => entry.Value <= now).ToList())
            {
                _deleted.Remove(id);
            }

            _deleted[userId] = now.AddMinutes(options.Value.ExpiryMinutes + ToleranceMinutes);
        }
    }

    public bool Contains(Guid userId)
    {
        var now = timeProvider.GetUtcNow();

        lock (_lock)
        {
            return _deleted.TryGetValue(userId, out var expiresAt) && expiresAt > now;
        }
    }
}
