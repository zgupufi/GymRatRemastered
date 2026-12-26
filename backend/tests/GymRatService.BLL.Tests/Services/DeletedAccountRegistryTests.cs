using GymRatService.Common.Settings;
using GymRatService.Service.Services;
using Microsoft.Extensions.Options;

namespace GymRatService.BLL.Tests.Services;

public class DeletedAccountRegistryTests
{
    private readonly AdjustableTimeProvider _timeProvider = new(new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero));
    private readonly DeletedAccountRegistry _registry;

    public DeletedAccountRegistryTests()
    {
        _registry = new DeletedAccountRegistry(Options.Create(new JwtSettings { ExpiryMinutes = 15 }), _timeProvider);
    }

    [Fact]
    public void Contains_ReturnsTrueOnlyForTheDeletedUser()
    {
        // Arrange
        var deleted = Guid.CreateVersion7();
        _registry.Add(deleted);

        // Act
        var result = _registry.Contains(deleted);
        var other = _registry.Contains(Guid.CreateVersion7());

        // Assert
        Assert.True(result);
        Assert.False(other);
    }

    [Fact]
    public void Contains_ReturnsFalse_WhenNoAccessTokenOfTheUserCanBeAliveAnymore()
    {
        // Arrange
        var deleted = Guid.CreateVersion7();
        _registry.Add(deleted);

        // Act
        _timeProvider.Advance(TimeSpan.FromMinutes(21));

        // Assert
        Assert.False(_registry.Contains(deleted));
    }

    [Fact]
    public void Contains_ReturnsTrue_WhileAnAccessTokenCanStillBeAlive()
    {
        // Arrange
        var deleted = Guid.CreateVersion7();
        _registry.Add(deleted);

        // Act
        _timeProvider.Advance(TimeSpan.FromMinutes(19));

        // Assert
        Assert.True(_registry.Contains(deleted));
    }
}
