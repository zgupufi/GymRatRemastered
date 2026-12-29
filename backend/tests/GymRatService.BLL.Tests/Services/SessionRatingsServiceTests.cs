using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;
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
        _service = new SessionRatingsService(_sessions, _workouts, Substitute.For<IAbandonedSessionsService>(), new AdjustableTimeProvider(Now));
    }

    [Fact]
    public async Task GetPendingRatingAsync_LooksBackFortyEightHoursAndReturnsNothingWhenNoSessionWaits()
    {
        // Act
        var pending = await _service.GetPendingRatingAsync(_userId, new PendingRatingRequest(), CancellationToken.None);

        // Assert
        Assert.Equal(new PendingRatingDto(null, null, null, null, false, false, []) with { Exercises = pending.Exercises }, pending);
        Assert.Empty(pending.Exercises);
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
        _workouts.GetNameAsync(_userId, workout.Id, CancellationToken.None).Returns("Push");

        // Act
        var pending = await _service.GetPendingRatingAsync(_userId, new PendingRatingRequest(), CancellationToken.None);

        // Assert
        Assert.Equal(new PendingRatingDto(_sessionId, "Push", session.FinishedAt, 3600, false, due, []) with { Exercises = pending.Exercises }, pending);
        Assert.Empty(pending.Exercises);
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
        Assert.Equal(new PendingRatingDto(_sessionId, null, session.FinishedAt, 33120, true, true, []) with { Exercises = pending.Exercises }, pending);
        Assert.Empty(pending.Exercises);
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

    [Fact]
    public async Task GetPendingRatingAsync_ListsTheExercisesOfTheSessionWithTheirAcheFlag()
    {
        // Arrange
        var squat = new ExerciseCard { Id = Guid.CreateVersion7(), Name = "Squat" };
        var press = new ExerciseCard { Id = Guid.CreateVersion7(), Name = "Press" };
        var session = Session(Now.AddHours(-1));
        session.Sets =
        [
            new SessionSet { Id = Guid.CreateVersion7(), SessionId = _sessionId, ExerciseId = squat.Id, Exercise = squat },
            new SessionSet { Id = Guid.CreateVersion7(), SessionId = _sessionId, ExerciseId = squat.Id, Exercise = squat },
            new SessionSet { Id = Guid.CreateVersion7(), SessionId = _sessionId, ExerciseId = press.Id, Exercise = press },
        ];
        _sessions.GetLatestUnratedAsync(_userId, Arg.Any<DateTimeOffset>(), Arg.Any<IReadOnlyCollection<Guid>>(), CancellationToken.None).Returns(session);
        _sessions.GetSessionJointAchesAsync(_sessionId, CancellationToken.None).Returns([new SessionJointAche { SessionId = _sessionId, ExerciseId = squat.Id }]);

        // Act
        var pending = await _service.GetPendingRatingAsync(_userId, new PendingRatingRequest(), CancellationToken.None);

        // Assert
        Assert.Equal(2, pending.Exercises.Count);
        Assert.True(pending.Exercises.Single(exercise => exercise.ExerciseId == squat.Id).HasJointAche);
        Assert.False(pending.Exercises.Single(exercise => exercise.ExerciseId == press.Id).HasJointAche);
    }

    [Fact]
    public async Task SaveJointAchesAsync_StoresTheFlaggedExercisesOnce()
    {
        // Arrange
        var squat = Guid.CreateVersion7();
        var press = Guid.CreateVersion7();
        var session = Session(Now.AddHours(-47));
        session.Sets = [new SessionSet { ExerciseId = squat }, new SessionSet { ExerciseId = press }];
        _sessions.GetByIdAsync(_sessionId, CancellationToken.None).Returns(session);
        _sessions.ReplaceJointAchesAsync(_userId, _sessionId, Arg.Any<IReadOnlyCollection<Guid>>(), Now, CancellationToken.None).Returns(true);

        // Act
        await _service.SaveJointAchesAsync(_userId, _sessionId, new SaveJointAchesRequest([squat, squat]), CancellationToken.None);

        // Assert
        await _sessions.Received(1).ReplaceJointAchesAsync(
            _userId, _sessionId, Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { squat })), Now, CancellationToken.None);
    }

    [Fact]
    public async Task SaveJointAchesAsync_AcceptsAnEmptyListToClearTheFlags()
    {
        // Arrange
        _sessions.GetByIdAsync(_sessionId, CancellationToken.None).Returns(Session(Now));
        _sessions.ReplaceJointAchesAsync(_userId, _sessionId, Arg.Any<IReadOnlyCollection<Guid>>(), Now, CancellationToken.None).Returns(true);

        // Act
        await _service.SaveJointAchesAsync(_userId, _sessionId, new SaveJointAchesRequest([]), CancellationToken.None);

        // Assert
        await _sessions.Received(1).ReplaceJointAchesAsync(_userId, _sessionId, Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 0), Now, CancellationToken.None);
    }

    [Fact]
    public async Task SaveJointAchesAsync_ThrowsSessionNotFound_WhenTheSessionIsGoneAtTheLock()
    {
        // Arrange
        _sessions.GetByIdAsync(_sessionId, CancellationToken.None).Returns(Session(Now));
        _sessions.ReplaceJointAchesAsync(_userId, _sessionId, Arg.Any<IReadOnlyCollection<Guid>>(), Now, CancellationToken.None).Returns(false);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.SaveJointAchesAsync(_userId, _sessionId, new SaveJointAchesRequest([]), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.SessionNotFound, exception.Code);
    }

    [Fact]
    public async Task SaveJointAchesAsync_RejectsAnExerciseThatWasNotInTheSession()
    {
        await AssertAchesRejectedAsync(Session(Now), [Guid.CreateVersion7()], ErrorCodes.SessionExerciseNotFound);
    }

    [Fact]
    public async Task SaveJointAchesAsync_RejectsTheWindowOpenAndForeignSessions()
    {
        await AssertAchesRejectedAsync(Session(Now.AddHours(-48).AddSeconds(-1)), [], ErrorCodes.SessionRatingWindowClosed);

        var open = Session(Now);
        open.FinishedAt = null;
        await AssertAchesRejectedAsync(open, [], ErrorCodes.SessionNotFinished);

        var foreign = Session(Now);
        foreign.UserId = Guid.CreateVersion7();
        await AssertAchesRejectedAsync(foreign, [], ErrorCodes.SessionNotFound);
        await AssertAchesRejectedAsync(null, [], ErrorCodes.SessionNotFound);
    }

    private async Task AssertAchesRejectedAsync(WorkoutSession? session, Guid[] exerciseIds, string code)
    {
        _sessions.GetByIdAsync(_sessionId, CancellationToken.None).Returns(session);

        var exception = await Assert.ThrowsAsync<BusinessLogicException>(() =>
            _service.SaveJointAchesAsync(_userId, _sessionId, new SaveJointAchesRequest(exerciseIds), CancellationToken.None));

        Assert.Equal(code, exception.Code);
        await _sessions.DidNotReceiveWithAnyArgs().ReplaceJointAchesAsync(default, default, default!, default, default);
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

    [Fact]
    public async Task GetPendingRatingAsync_ReturnsTheCorrectionAndRatingOfTheRecentSessionInMinutes()
    {
        // Arrange
        var rated = Session(Now.AddHours(-2));
        rated.SessionRpe = 7;
        rated.DurationOverrideSeconds = 3900;
        _sessions.GetLatestFinishedIdSinceAsync(_userId, Now.AddHours(-48), CancellationToken.None).Returns(_sessionId);
        _sessions.GetFinishedAsync(_userId, _sessionId, CancellationToken.None).Returns(rated);

        // Act
        var pending = await _service.GetPendingRatingAsync(_userId, new PendingRatingRequest(), CancellationToken.None);

        // Assert
        Assert.Null(pending.SessionId);
        Assert.Equal((_sessionId, 7, 65), (pending.Recent!.SessionId, pending.Recent.SessionRpe, pending.Recent.DurationMinutes));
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
