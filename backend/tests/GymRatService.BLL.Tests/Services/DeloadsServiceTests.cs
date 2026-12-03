using GymRatService.Common.DTOs.Deloads;
using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Services;
using NSubstitute;

namespace GymRatService.BLL.Tests.Services;

public class DeloadsServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 10, 18, 0, 0, TimeSpan.Zero);

    private readonly Guid _userId = Guid.CreateVersion7();
    private readonly Guid _workoutId = Guid.CreateVersion7();
    private readonly Guid _exerciseId = Guid.CreateVersion7();
    private readonly IDeloadsRepository _deloads = Substitute.For<IDeloadsRepository>();
    private readonly ISessionsRepository _sessions = Substitute.For<ISessionsRepository>();
    private readonly ISessionsService _sessionsService = Substitute.For<ISessionsService>();
    private readonly DeloadsService _service;

    public DeloadsServiceTests()
    {
        var time = Substitute.For<TimeProvider>();
        time.GetUtcNow().Returns(Now);
        _service = new DeloadsService(_deloads, _sessions, _sessionsService, time);
        var offer = new DeloadOfferDto(DeloadTrigger.RepeatedDeclines, 2, 90, 6, 2, 3);
        IReadOnlyList<ExerciseTargetDto> targets =
            [new ExerciseTargetDto(1, _exerciseId, 3, 8, 12, 100, 9, ProgressionReason.Stalled, 100, [8], DeloadOffer: offer)];
        _sessionsService.GetTargetsAsync(_userId, _workoutId, Arg.Any<CancellationToken>()).Returns(targets);
    }

    [Theory]
    [InlineData(1, false, 1)]
    [InlineData(1, true, 0)]
    [InlineData(13, false, 0)]
    public async Task AcceptDeloadAsync_JoinsAFreshOpenSessionWithoutSetsOfTheExercise(int openHours, bool hasSets, int hoursBack)
    {
        // Arrange
        GivenOpenSession(Now.AddHours(-openHours), hasSets);
        _deloads.TryAddAsync(Arg.Any<Deload>(), Arg.Any<CancellationToken>()).Returns(true);

        // Act
        await _service.AcceptDeloadAsync(_userId, new DeloadOfferRequest(_workoutId, _exerciseId), CancellationToken.None);

        // Assert
        await _deloads.Received(1).TryAddAsync(
            Arg.Is<Deload>(deload => deload.Status == DeloadStatus.Accepted
                && deload.AvailableFrom == Now.AddHours(-hoursBack) && deload.StartsAt == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AcceptDeloadAsync_ReportsNoOffer_WhenAnotherAnswerWasStoredFirst()
    {
        // Act
        var error = await Assert.ThrowsAsync<BusinessLogicException>(() =>
            _service.AcceptDeloadAsync(_userId, new DeloadOfferRequest(_workoutId, _exerciseId), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.DeloadNotOffered, error.Code);
    }

    [Fact]
    public async Task DeclineDeloadAsync_ReportsNoOffer_WhenItCannotBeStored()
    {
        // Act
        var error = await Assert.ThrowsAsync<BusinessLogicException>(() =>
            _service.DeclineDeloadAsync(_userId, new DeloadOfferRequest(_workoutId, _exerciseId), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.DeloadNotOffered, error.Code);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EndDeloadAsync_ReportsNotActive_WhenItChangedInTheMeantime(bool isRunning)
    {
        // Arrange
        var deload = GivenDeload(isRunning ? Now.AddDays(-1) : null);

        // Act
        var error = await Assert.ThrowsAsync<BusinessLogicException>(() =>
            _service.EndDeloadAsync(_userId, deload.Id, CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.DeloadNotActive, error.Code);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task EndDeloadAsync_CutsTheWindowBeforeAnOpenSessionWithoutSetsOfTheExercise(bool hasSets, int hoursBack)
    {
        // Arrange
        var deload = GivenDeload(Now.AddDays(-2));
        GivenOpenSession(Now.AddHours(-1), hasSets);
        _deloads.EndRunningAsync(deload.Id, Arg.Any<DateTimeOffset>(), Now, Arg.Any<CancellationToken>()).Returns(true);

        // Act
        await _service.EndDeloadAsync(_userId, deload.Id, CancellationToken.None);

        // Assert
        await _deloads.Received(1).EndRunningAsync(deload.Id, Now.AddHours(-hoursBack), Now, Arg.Any<CancellationToken>());
    }

    private void GivenOpenSession(DateTimeOffset startedAt, bool hasSets)
    {
        var session = new WorkoutSession
        {
            UserId = _userId,
            StartedAt = startedAt,
            Sets = hasSets ? [new SessionSet { ExerciseId = _exerciseId }] : [],
        };
        _sessions.GetOpenAsync(_userId, Arg.Any<CancellationToken>()).Returns(session);
    }

    private Deload GivenDeload(DateTimeOffset? startsAt)
    {
        var deload = new Deload
        {
            Id = Guid.CreateVersion7(),
            UserId = _userId,
            ExerciseId = _exerciseId,
            Status = DeloadStatus.Accepted,
            AvailableFrom = Now.AddDays(-3),
            StartsAt = startsAt,
            EndsAt = startsAt?.AddDays(7),
        };
        _deloads.GetByIdAsync(deload.Id, Arg.Any<CancellationToken>()).Returns(deload);

        return deload;
    }
}
