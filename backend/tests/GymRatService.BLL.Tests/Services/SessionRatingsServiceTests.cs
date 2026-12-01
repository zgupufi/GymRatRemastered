using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Services;
using NSubstitute;

namespace GymRatService.BLL.Tests.Services;

public class SessionRatingsServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly Guid _userId = Guid.CreateVersion7();
    private readonly Guid _sessionId = Guid.CreateVersion7();
    private readonly ISessionsRepository _sessions = Substitute.For<ISessionsRepository>();
    private readonly IWorkoutsRepository _workouts = Substitute.For<IWorkoutsRepository>();
    private readonly SessionRatingsService _service;

    public SessionRatingsServiceTests()
    {
        _service = new SessionRatingsService(_sessions, _workouts, new AdjustableTimeProvider(Now));
    }

    [Fact]
    public async Task GetPendingRatingAsync_LooksBackFortyEightHoursAndReturnsNothingWhenNoSessionWaits()
    {
        // Act
        var pending = await _service.GetPendingRatingAsync(_userId, new PendingRatingRequest(), CancellationToken.None);

        // Assert
        Assert.Equal(new PendingRatingDto(null, null, null, null, false, false), pending);
        await _sessions.Received(1).GetLatestUnratedAsync(_userId, Now.AddHours(-48), Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 0), CancellationToken.None);
    }

    [Theory]
    [InlineData(29, false)]
    [InlineData(30, true)]
    public async Task GetPendingRatingAsync_IsDueThirtyMinutesAfterTheFinish(int minutesAgo, bool due)
    {
        // Arrange
        var workout = new Workout { Id = Guid.CreateVersion7(), UserId = _userId, Name = "Push" };
        var session = Session(Now.AddMinutes(-minutesAgo));
        session.WorkoutId = workout.Id;
        _sessions.GetLatestUnratedAsync(_userId, Arg.Any<DateTimeOffset>(), Arg.Any<IReadOnlyCollection<Guid>>(), CancellationToken.None).Returns(session);
        _workouts.GetByIdAsync(workout.Id, CancellationToken.None).Returns(workout);

        // Act
        var pending = await _service.GetPendingRatingAsync(_userId, new PendingRatingRequest(), CancellationToken.None);

        // Assert
        Assert.Equal(new PendingRatingDto(_sessionId, "Push", session.FinishedAt, 3600, false, due), pending);
    }

    [Fact]
    public async Task GetPendingRatingAsync_FlagsAnOverlongTimerAndHasNoNameForADeletedWorkout()
    {
        // Arrange
        var session = Session(Now.AddHours(-1));
        session.DurationSeconds = 33120;
        _sessions.GetLatestUnratedAsync(_userId, Arg.Any<DateTimeOffset>(), Arg.Any<IReadOnlyCollection<Guid>>(), CancellationToken.None).Returns(session);

        // Act
        var pending = await _service.GetPendingRatingAsync(_userId, new PendingRatingRequest(), CancellationToken.None);

        // Assert
        Assert.Equal(new PendingRatingDto(_sessionId, null, session.FinishedAt, 33120, true, true), pending);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(65, 3900)]
    public async Task SaveRatingAsync_StoresTheRatingWithTheTimeItWasGiven(int? minutes, int? seconds)
    {
        // Arrange
        _sessions.GetByIdAsync(_sessionId, CancellationToken.None).Returns(Session(Now.AddHours(-48)));

        // Act
        await _service.SaveRatingAsync(_userId, _sessionId, new SaveSessionRatingRequest(0, minutes), CancellationToken.None);

        // Assert
        await _sessions.Received(1).SetRatingAsync(_sessionId, 0, Now, seconds, CancellationToken.None);
    }

    [Fact]
    public async Task SaveRatingAsync_RejectsARatingAfterTheWindow()
    {
        await AssertRejectedAsync(Session(Now.AddHours(-48).AddSeconds(-1)), ErrorCodes.SessionRatingWindowClosed);
    }

    [Fact]
    public async Task SaveRatingAsync_RejectsAnOpenSession()
    {
        var session = Session(Now);
        session.FinishedAt = null;

        await AssertRejectedAsync(session, ErrorCodes.SessionNotFinished);
    }

    [Fact]
    public async Task SaveRatingAsync_RejectsAnotherUsersSession()
    {
        var session = Session(Now);
        session.UserId = Guid.CreateVersion7();

        await AssertRejectedAsync(session, ErrorCodes.SessionNotFound);
    }

    [Fact]
    public async Task SaveRatingAsync_RejectsAMissingSession()
    {
        await AssertRejectedAsync(null, ErrorCodes.SessionNotFound);
    }

    private async Task AssertRejectedAsync(WorkoutSession? session, string code)
    {
        // Arrange
        _sessions.GetByIdAsync(_sessionId, CancellationToken.None).Returns(session);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(() =>
            _service.SaveRatingAsync(_userId, _sessionId, new SaveSessionRatingRequest(5), CancellationToken.None));

        // Assert
        Assert.Equal(code, exception.Code);
        await _sessions.DidNotReceiveWithAnyArgs().SetRatingAsync(default, default, default, default, default);
    }

    private WorkoutSession Session(DateTimeOffset finishedAt) => new()
    {
        Id = _sessionId,
        UserId = _userId,
        StartedAt = finishedAt.AddHours(-1),
        FinishedAt = finishedAt,
        DurationSeconds = 3600,
    };
}
