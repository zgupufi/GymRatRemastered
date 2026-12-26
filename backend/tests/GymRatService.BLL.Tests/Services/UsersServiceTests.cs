using GymRatService.Common.DTOs.Users;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Security;
using GymRatService.Service.Services;
using NSubstitute;

namespace GymRatService.BLL.Tests.Services;

public class UsersServiceTests
{
    private readonly IUsersRepository _repository = Substitute.For<IUsersRepository>();
    private readonly IPasswordHasher _passwordHasher = Substitute.For<IPasswordHasher>();
    private readonly ILoginAttemptLimiter _loginAttemptLimiter = Substitute.For<ILoginAttemptLimiter>();

    private readonly IDeletedAccountRegistry _deletedAccounts = Substitute.For<IDeletedAccountRegistry>();
    private readonly DateTimeOffset _now = new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly AdjustableTimeProvider _time;
    private readonly UsersService _service;

    public UsersServiceTests()
    {
        _time = new AdjustableTimeProvider(_now);
        _service = new UsersService(_repository, _passwordHasher, _loginAttemptLimiter, _deletedAccounts, _time);
    }

    [Fact]
    public async Task GetProfileAsync_MapsTheUserToAProfile()
    {
        // Arrange
        var user = new User
        {
            Id = Guid.CreateVersion7(),
            Email = "ana@example.com",
            FirstName = "Ana",
            LastName = "Pop",
            WeightUnit = WeightUnit.Pounds,
            DefaultRestTimeSeconds = 120,
            TrainingLevel = TrainingLevel.Advanced,
        };
        _repository.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);

        // Act
        var profile = await _service.GetProfileAsync(user.Id, CancellationToken.None);

        // Assert
        Assert.Equal(new UserProfileDto(user.Id, "Ana", "Pop", "ana@example.com", WeightUnit.Pounds, 120, TrainingLevel.Advanced), profile);
    }

    [Fact]
    public async Task GetProfileAsync_ThrowsUserNotFound_WhenTheUserIsMissing()
    {
        // Arrange
        var id = Guid.CreateVersion7();
        _repository.GetByIdAsync(id, Arg.Any<CancellationToken>()).Returns((User?)null);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.GetProfileAsync(id, CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.UserNotFound, exception.Code);
    }

    [Fact]
    public void NewUser_GetsTheDefaultPreferences()
    {
        // Act
        var user = new User();

        // Assert
        Assert.Equal(WeightUnit.Kilograms, user.WeightUnit);
        Assert.Equal(90, user.DefaultRestTimeSeconds);
        Assert.Null(user.TrainingLevel);
    }

    [Theory]
    [InlineData(WeightUnit.Pounds, 120, WeightUnit.Pounds, 120)]
    [InlineData(WeightUnit.Pounds, null, WeightUnit.Pounds, 90)]
    [InlineData(null, 45, WeightUnit.Kilograms, 45)]
    [InlineData(null, null, WeightUnit.Kilograms, 90)]
    public async Task UpdateSettingsAsync_StoresTheGivenSettingsAndKeepsTheOthers(
        WeightUnit? weightUnit,
        int? defaultRestTimeSeconds,
        WeightUnit expectedWeightUnit,
        int expectedDefaultRestTimeSeconds)
    {
        // Arrange
        var user = new User { Id = Guid.CreateVersion7(), WeightUnit = WeightUnit.Kilograms, DefaultRestTimeSeconds = 90 };
        _repository.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);

        // Act
        await _service.UpdateSettingsAsync(
            user.Id,
            new UpdateUserSettingsRequest(weightUnit, defaultRestTimeSeconds, null),
            CancellationToken.None);

        // Assert
        await _repository.Received(1).UpdateSettingsAsync(
            user.Id,
            expectedWeightUnit,
            expectedDefaultRestTimeSeconds,
            null,
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData(null, TrainingLevel.Advanced, TrainingLevel.Advanced)]
    [InlineData(TrainingLevel.Beginner, null, TrainingLevel.Beginner)]
    [InlineData(TrainingLevel.Beginner, TrainingLevel.Intermediate, TrainingLevel.Intermediate)]
    public async Task UpdateSettingsAsync_StoresTheGivenTrainingLevelOrKeepsTheCurrentOne(
        TrainingLevel? current,
        TrainingLevel? requested,
        TrainingLevel? expected)
    {
        // Arrange
        var user = new User { Id = Guid.CreateVersion7(), TrainingLevel = current };
        _repository.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);

        // Act
        await _service.UpdateSettingsAsync(user.Id, new UpdateUserSettingsRequest(null, null, requested), CancellationToken.None);

        // Assert
        await _repository.Received(1).UpdateSettingsAsync(
            user.Id,
            WeightUnit.Kilograms,
            90,
            expected,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateSettingsAsync_ThrowsUserNotFound_WhenTheUserIsMissing()
    {
        // Arrange
        var id = Guid.CreateVersion7();
        _repository.GetByIdAsync(id, Arg.Any<CancellationToken>()).Returns((User?)null);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(() => _service.UpdateSettingsAsync(
            id,
            new UpdateUserSettingsRequest(WeightUnit.Pounds, 120, null),
            CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.UserNotFound, exception.Code);
        await _repository.DidNotReceive().UpdateSettingsAsync(
            Arg.Any<Guid>(),
            Arg.Any<WeightUnit>(),
            Arg.Any<int>(),
            Arg.Any<TrainingLevel?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePasswordAsync_StoresTheNewHash_WhenTheCurrentPasswordMatches()
    {
        // Arrange
        var user = new User { Id = Guid.CreateVersion7(), Email = "ana@example.com", PasswordHash = "old-hash", PasswordSalt = "old-salt" };
        _repository.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        _passwordHasher.Verify("current-password", "old-hash", "old-salt").Returns(true);
        _passwordHasher.Hash("new-password").Returns(new HashedPassword("new-hash", "new-salt"));

        // Act
        await _service.ChangePasswordAsync(user.Id, new ChangePasswordRequest("current-password", "new-password"), CancellationToken.None);

        // Assert
        await _repository.Received(1).UpdatePasswordAndRevokeSessionsAsync(user.Id, "new-hash", "new-salt", _now, Arg.Any<CancellationToken>());
        _loginAttemptLimiter.Received(1).RegisterAttempt($"confirm:{user.Id}");
        _loginAttemptLimiter.Received(1).Reset($"confirm:{user.Id}");
    }

    [Fact]
    public async Task ChangePasswordAsync_ThrowsInvalidPassword_WhenTheCurrentPasswordIsWrong()
    {
        // Arrange
        var user = new User { Id = Guid.CreateVersion7(), Email = "ana@example.com", PasswordHash = "old-hash", PasswordSalt = "old-salt" };
        _repository.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        _passwordHasher.Verify(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>()).Returns(false);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.ChangePasswordAsync(user.Id, new ChangePasswordRequest("wrong", "new-password"), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.InvalidPassword, exception.Code);
        await _repository.DidNotReceive().UpdatePasswordAndRevokeSessionsAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        _loginAttemptLimiter.DidNotReceive().Reset(Arg.Any<string>());
    }

    [Fact]
    public async Task ChangePasswordAsync_ThrowsUserNotFound_WhenTheUserIsMissing()
    {
        // Arrange
        var id = Guid.CreateVersion7();
        _repository.GetByIdAsync(id, Arg.Any<CancellationToken>()).Returns((User?)null);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.ChangePasswordAsync(id, new ChangePasswordRequest("current-password", "new-password"), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.UserNotFound, exception.Code);
    }

    [Fact]
    public async Task DeleteAccountAsync_DeletesTheUser_WhenThePasswordMatches()
    {
        // Arrange
        var user = new User { Id = Guid.CreateVersion7(), Email = "ana@example.com", PasswordHash = "hash", PasswordSalt = "salt" };
        _repository.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        _passwordHasher.Verify("password123", "hash", "salt").Returns(true);

        // Act
        await _service.DeleteAccountAsync(user.Id, new DeleteAccountRequest("password123"), CancellationToken.None);

        // Assert
        await _repository.Received(1).DeleteAsync(user.Id, Arg.Any<CancellationToken>());
        _deletedAccounts.Received(1).Add(user.Id);
    }

    [Fact]
    public async Task DeleteAccountAsync_ThrowsInvalidPassword_WhenThePasswordIsWrong()
    {
        // Arrange
        var user = new User { Id = Guid.CreateVersion7(), Email = "ana@example.com", PasswordHash = "hash", PasswordSalt = "salt" };
        _repository.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        _passwordHasher.Verify(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>()).Returns(false);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.DeleteAccountAsync(user.Id, new DeleteAccountRequest("wrong"), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.InvalidPassword, exception.Code);
        await _repository.DidNotReceive().DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        _deletedAccounts.DidNotReceive().Add(Arg.Any<Guid>());
    }

    [Fact]
    public async Task DeleteAccountAsync_ThrowsUserNotFound_WhenTheUserIsMissing()
    {
        // Arrange
        var id = Guid.CreateVersion7();
        _repository.GetByIdAsync(id, Arg.Any<CancellationToken>()).Returns((User?)null);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.DeleteAccountAsync(id, new DeleteAccountRequest("password123"), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.UserNotFound, exception.Code);
    }
}
