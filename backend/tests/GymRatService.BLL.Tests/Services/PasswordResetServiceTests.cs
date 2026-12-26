using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Security;
using GymRatService.Service.Services;
using NSubstitute;

namespace GymRatService.BLL.Tests.Services;

public class PasswordResetServiceTests
{
    private readonly IUsersRepository _users = Substitute.For<IUsersRepository>();
    private readonly IPasswordResetTokensRepository _tokens = Substitute.For<IPasswordResetTokensRepository>();
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly IRefreshTokenGenerator _generator = Substitute.For<IRefreshTokenGenerator>();
    private readonly ILoginAttemptLimiter _limiter = Substitute.For<ILoginAttemptLimiter>();
    private readonly AdjustableTimeProvider _time = new(new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero));
    private readonly PasswordResetService _service;

    public PasswordResetServiceTests()
    {
        _service = new PasswordResetService(_users, _tokens, _hasher, _generator, _limiter, _time);
    }

    [Fact]
    public async Task CreateTokenAsync_StoresOnlyTheHashForTwentyFourHours_AndReturnsTheToken()
    {
        // Arrange
        var user = new User { Id = Guid.CreateVersion7(), Email = "ana@example.com" };
        _users.GetByEmailAsync("ana@example.com", Arg.Any<CancellationToken>()).Returns(user);
        _generator.Generate().Returns(new GeneratedRefreshToken("raw-token", "hashed-token"));

        // Act
        var token = await _service.CreateTokenAsync(" Ana@Example.com ", CancellationToken.None);

        // Assert
        Assert.Equal("raw-token", token);
        await _tokens.Received(1).AddAsync(
            Arg.Is<PasswordResetToken>(stored =>
                stored.UserId == user.Id
                && stored.TokenHash == "hashed-token"
                && stored.ExpiresAt == _time.GetUtcNow().AddHours(24)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateTokenAsync_ThrowsUserNotFound_WhenNoAccountHasTheEmail()
    {
        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.CreateTokenAsync("nobody@example.com", CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.UserNotFound, exception.Code);
        await _tokens.DidNotReceive().AddAsync(Arg.Any<PasswordResetToken>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResetPasswordAsync_StoresTheNewHash_WhenTheTokenIsValid()
    {
        // Arrange
        var userId = Guid.CreateVersion7();
        _users.GetByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(new User { Id = userId, Email = "Ana@example.com" });
        _generator.Hash("raw-token").Returns("hashed-token");
        _hasher.Hash("new-password").Returns(new HashedPassword("new-hash", "new-salt"));
        _tokens.TryResetPasswordAsync("hashed-token", "new-hash", "new-salt", _time.GetUtcNow(), Arg.Any<CancellationToken>()).Returns(userId);

        // Act
        await _service.ResetPasswordAsync(new ResetPasswordRequest("raw-token", "new-password"), CancellationToken.None);

        // Assert
        await _tokens.Received(1).TryResetPasswordAsync("hashed-token", "new-hash", "new-salt", _time.GetUtcNow(), Arg.Any<CancellationToken>());
        _limiter.Received(1).Reset("login:ana@example.com");
    }

    [Fact]
    public async Task ResetPasswordAsync_ThrowsInvalidResetToken_WhenTheTokenCannotBeUsed()
    {
        // Arrange
        _hasher.Hash(Arg.Any<string>()).Returns(new HashedPassword("hash", "salt"));

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.ResetPasswordAsync(new ResetPasswordRequest("raw-token", "new-password"), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.InvalidResetToken, exception.Code);
    }
}
