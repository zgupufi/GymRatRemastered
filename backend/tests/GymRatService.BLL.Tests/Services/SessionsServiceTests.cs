using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Progression;
using GymRatService.Service.Services;
using NSubstitute;

namespace GymRatService.BLL.Tests.Services;

public class SessionsServiceTests
{
    private readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly Guid _userId = Guid.CreateVersion7();
    private readonly Guid _workoutId = Guid.CreateVersion7();
    private readonly Guid _exerciseId = Guid.CreateVersion7();
    private readonly ISessionsRepository _sessions = Substitute.For<ISessionsRepository>();
    private readonly IWorkoutsRepository _workouts = Substitute.For<IWorkoutsRepository>();
    private readonly IExerciseCardsRepository _exercises = Substitute.For<IExerciseCardsRepository>();
    private readonly IDeloadsRepository _deloads = Substitute.For<IDeloadsRepository>();
    private readonly ITrainingLoadService _load = Substitute.For<ITrainingLoadService>();
    private readonly IAbandonedSessionsService _abandoned = Substitute.For<IAbandonedSessionsService>();
    private readonly SessionsService _service;

    public SessionsServiceTests()
    {
        _service = new SessionsService(
            _sessions,
            _workouts,
            _exercises,
            _deloads,
            Substitute.For<IUsersRepository>(),
            _abandoned,
            _load,
            TimeProvider.System);
    }

    [Fact]
    public async Task GetTargetInsightsAsync_FlagsRepeatedJointAche_WithoutAnOpenDeloadOffer()
    {
        var workout = new Workout { Id = _workoutId, UserId = _userId, Exercises = [new() { ExerciseId = _exerciseId }] };
        _workouts.GetByIdAsync(_workoutId, CancellationToken.None).Returns(workout);
        var sessions = Enumerable.Range(1, 3)
            .Select(day => new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, StartedAt = Now.AddDays(-day), FinishedAt = Now.AddDays(-day).AddMinutes(30), DurationSeconds = 1800 })
            .ToList();
        IReadOnlyList<SessionSet> history = [.. sessions.Select(session =>
            new SessionSet { ExerciseId = _exerciseId, SessionId = session.Id, Session = session, SetNumber = 1, Reps = 8, WeightKg = 100m, RepsInReserve = 2 })];
        _sessions.GetRecentSetsAsync(_userId, Arg.Any<IReadOnlyCollection<Guid>>(), 32, CancellationToken.None).Returns(history);
        _sessions.GetJointAchesAsync(_userId, Arg.Any<IReadOnlyCollection<Guid>>(), CancellationToken.None)
            .Returns([.. sessions.Take(2).Select(session => new SessionJointAche { SessionId = session.Id, ExerciseId = _exerciseId })]);
        _deloads.GetByExercisesAsync(_userId, Arg.Any<IReadOnlyCollection<Guid>>(), CancellationToken.None)
            .Returns([new Deload { Id = Guid.CreateVersion7(), UserId = _userId, ExerciseId = _exerciseId, Status = DeloadStatus.Declined, Trigger = DeloadTrigger.JointAche, ResolvedAt = Now.AddHours(-1) }]);
        var window = new LoadWindow(0, 0, 0, 0, 0m, new FailureCount(0, 0, 0));
        _load.GetTrainingLoadAsync(_userId, CancellationToken.None).Returns(new TrainingLoadState(
            Now, window, window, new LoadComparison(TrainingLoadComparisonStatus.ShortHistory, null, null, null), [], []));

        var insights = await _service.GetTargetInsightsAsync(_userId, _workoutId, CancellationToken.None);

        var insight = Assert.Single(insights.Exercises);
        Assert.True(insight.HasRepeatedJointAche);
        Assert.Null(insight.Target.DeloadOffer);
    }

    [Fact]
    public async Task GetWorkoutStrengthStatesAsync_LoadsOneEightSessionWindowAndIncludesExercisesWithoutHistory()
    {
        var otherExercise = Guid.CreateVersion7();
        var workout = new Workout
        {
            Id = _workoutId,
            UserId = _userId,
            Exercises = [new() { ExerciseId = _exerciseId }, new() { ExerciseId = otherExercise }],
        };
        _workouts.GetByIdAsync(_workoutId, CancellationToken.None).Returns(workout);

        var session = new WorkoutSession
        {
            Id = Guid.CreateVersion7(),
            UserId = _userId,
            StartedAt = Now.AddDays(-1),
            FinishedAt = Now.AddDays(-1).AddMinutes(20),
            DurationSeconds = 1200,
        };
        IReadOnlyList<SessionSet> history = [
            new() { ExerciseId = _exerciseId, SessionId = session.Id, Session = session, SetNumber = 1, Reps = 5, WeightKg = 100m, RepsInReserve = 0 },
        ];
        _sessions.GetRecentSetsAsync(_userId, Arg.Any<IReadOnlyCollection<Guid>>(), 32, CancellationToken.None).Returns(history);

        var states = await _service.GetWorkoutStrengthStatesAsync(_userId, _workoutId, CancellationToken.None);

        Assert.Equal(2, states.Count);
        Assert.Equal(1, states[_exerciseId].ExposureCount);
        Assert.Equal(1, states[_exerciseId].MaximumEffortSetCount);
        Assert.Empty(states[otherExercise].PointsOldestFirst);
        await _sessions.Received(1).GetRecentSetsAsync(_userId,
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2 && ids.Contains(_exerciseId) && ids.Contains(otherExercise)),
            32, CancellationToken.None);
    }

    [Fact]
    public async Task GetWorkoutStrengthStatesAsync_SkipsTheHistoryQueryForAnEmptyWorkout()
    {
        _workouts.GetByIdAsync(_workoutId, CancellationToken.None).Returns(new Workout { Id = _workoutId, UserId = _userId });

        Assert.Empty(await _service.GetWorkoutStrengthStatesAsync(_userId, _workoutId, CancellationToken.None));
        await _sessions.DidNotReceiveWithAnyArgs().GetRecentSetsAsync(default, default!, default, default);
    }

    [Fact]
    public async Task GetWorkoutStrengthStatesAsync_RejectsAnotherUsersWorkoutBeforeQueryingHistory()
    {
        _workouts.GetByIdAsync(_workoutId, CancellationToken.None).Returns(new Workout { Id = _workoutId, UserId = Guid.CreateVersion7() });

        var error = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.GetWorkoutStrengthStatesAsync(_userId, _workoutId, CancellationToken.None));

        Assert.Equal(ErrorCodes.WorkoutNotFound, error.Code);
        await _sessions.DidNotReceiveWithAnyArgs().GetRecentSetsAsync(default, default!, default, default);
    }

    [Fact]
    public async Task GetActiveSessionAsync_ReturnsTheSession_WhenItStartedWithinTheLastHours()
    {
        // Arrange
        var session = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, WorkoutId = _workoutId, StartedAt = Now.AddHours(-11) };
        _sessions.GetActiveAsync(_userId, Arg.Any<CancellationToken>()).Returns(session);

        // Act
        var active = await _service.GetActiveSessionAsync(_userId, CancellationToken.None);

        // Assert
        Assert.Equal(session.Id, active.SessionId);
        Assert.Equal(_workoutId, active.WorkoutId);
    }

    [Fact]
    public async Task GetActiveSessionAsync_ReturnsAnEmptyResult_WhenTheSessionStartedMoreThanTwelveHoursAgo()
    {
        // Arrange
        var session = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, WorkoutId = _workoutId, StartedAt = Now.AddHours(-13) };
        _sessions.GetActiveAsync(_userId, Arg.Any<CancellationToken>()).Returns(session);

        // Act
        var active = await _service.GetActiveSessionAsync(_userId, CancellationToken.None);

        // Assert
        Assert.Null(active.SessionId);
        Assert.Empty(active.Exercises);
    }

    [Fact]
    public async Task GetActiveSessionAsync_ReturnsAnEmptyResult_WhenThereIsNoUnfinishedSession()
    {
        // Act
        var active = await _service.GetActiveSessionAsync(_userId, CancellationToken.None);

        // Assert
        Assert.Null(active.SessionId);
        Assert.Null(active.StartedAt);
    }

    [Fact]
    public async Task StartSessionAsync_AddsASessionStartedNowForTheCallersWorkout()
    {
        // Arrange
        _workouts.GetByIdAsync(_workoutId, Arg.Any<CancellationToken>()).Returns(new Workout { Id = _workoutId, UserId = _userId });
        _sessions.TryAddAsync(Arg.Any<WorkoutSession>(), Arg.Any<CancellationToken>()).Returns(true);

        // Act
        await _service.StartSessionAsync(_userId, new StartSessionRequest(_workoutId), CancellationToken.None);

        // Assert
        await _sessions.Received(1).TryAddAsync(
            Arg.Is<WorkoutSession>(session => session.UserId == _userId && session.WorkoutId == _workoutId && session.StartedAt >= Now),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartSessionAsync_ThrowsWorkoutNotFound_WhenTheWorkoutWasDeletedWhileTheSessionWasAdded()
    {
        // Arrange
        _workouts.GetByIdAsync(_workoutId, Arg.Any<CancellationToken>()).Returns(new Workout { Id = _workoutId, UserId = _userId }, (Workout?)null);
        _sessions.TryAddAsync(Arg.Any<WorkoutSession>(), Arg.Any<CancellationToken>()).Returns(false);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.StartSessionAsync(_userId, new StartSessionRequest(_workoutId), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.WorkoutNotFound, exception.Code);
    }

    [Fact]
    public async Task StartSessionAsync_ReturnsTheOpenSession_WhenItIsForTheSameWorkoutAndRecent()
    {
        // Arrange
        _workouts.GetByIdAsync(_workoutId, Arg.Any<CancellationToken>()).Returns(new Workout { Id = _workoutId, UserId = _userId });
        var open = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, WorkoutId = _workoutId, StartedAt = Now.AddHours(-1) };
        _sessions.GetOpenAsync(_userId, Arg.Any<CancellationToken>()).Returns(open);

        // Act
        var response = await _service.StartSessionAsync(_userId, new StartSessionRequest(_workoutId), CancellationToken.None);

        // Assert
        Assert.Equal(open.Id, response.Id);
        await _sessions.DidNotReceive().TryAddAsync(Arg.Any<WorkoutSession>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartSessionAsync_FinishesAStaleOpenSessionAtItsLastSet_AndStartsANewOne()
    {
        // Arrange
        _workouts.GetByIdAsync(_workoutId, Arg.Any<CancellationToken>()).Returns(new Workout { Id = _workoutId, UserId = _userId });
        var stale = new WorkoutSession
        {
            Id = Guid.CreateVersion7(),
            UserId = _userId,
            WorkoutId = _workoutId,
            StartedAt = Now.AddHours(-30),
            Sets = [new SessionSet { ExerciseId = _exerciseId, SetNumber = 1, Reps = 5, WeightKg = 60 }],
        };
        _sessions.GetOpenAsync(_userId, Arg.Any<CancellationToken>()).Returns(stale);
        _sessions.TryAddAsync(Arg.Any<WorkoutSession>(), Arg.Any<CancellationToken>()).Returns(true);
        var end = CaptureClose(stale.Id, SessionCloseResult.Finished);

        // Act
        await _service.StartSessionAsync(_userId, new StartSessionRequest(_workoutId), CancellationToken.None);

        // Assert
        var (finishedAt, durationSeconds) = end(stale, [Guid.CreateVersion7(stale.StartedAt.AddHours(3))]);
        Assert.Equal(stale.StartedAt.AddHours(3).ToUnixTimeMilliseconds(), finishedAt.ToUnixTimeMilliseconds());
        Assert.InRange(durationSeconds, 3 * 3600 - 1, 3 * 3600);
        await _sessions.Received(1).TryAddAsync(Arg.Any<WorkoutSession>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartSessionAsync_ClosesAnOpenSessionForAnotherWorkoutThroughTheLockedRepositoryMethod()
    {
        // Arrange
        _workouts.GetByIdAsync(_workoutId, Arg.Any<CancellationToken>()).Returns(new Workout { Id = _workoutId, UserId = _userId });
        var empty = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, WorkoutId = Guid.CreateVersion7(), StartedAt = Now.AddMinutes(-5) };
        _sessions.GetOpenAsync(_userId, Arg.Any<CancellationToken>()).Returns(empty);
        _sessions.TryAddAsync(Arg.Any<WorkoutSession>(), Arg.Any<CancellationToken>()).Returns(true);
        _sessions.CloseOpenAsync(_userId, empty.Id, Arg.Any<Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)>>(), Arg.Any<CancellationToken>())
            .Returns(SessionCloseResult.Removed);

        // Act
        await _service.StartSessionAsync(_userId, new StartSessionRequest(_workoutId), CancellationToken.None);

        // Assert
        await _sessions.Received(1).CloseOpenAsync(_userId, empty.Id, Arg.Any<Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)>>(), Arg.Any<CancellationToken>());
        await _sessions.Received(1).TryAddAsync(Arg.Any<WorkoutSession>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartSessionAsync_ThrowsWorkoutNotFound_WhenTheWorkoutIsMissingOrBelongsToAnotherUser()
    {
        // Arrange
        var otherWorkoutId = Guid.CreateVersion7();
        _workouts.GetByIdAsync(otherWorkoutId, Arg.Any<CancellationToken>()).Returns(new Workout { Id = otherWorkoutId, UserId = Guid.CreateVersion7() });

        // Act
        var missing = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.StartSessionAsync(_userId, new StartSessionRequest(_workoutId), CancellationToken.None));
        var foreign = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.StartSessionAsync(_userId, new StartSessionRequest(otherWorkoutId), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.WorkoutNotFound, missing.Code);
        Assert.Equal(ErrorCodes.WorkoutNotFound, foreign.Code);
        await _sessions.DidNotReceive().TryAddAsync(Arg.Any<WorkoutSession>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaveExerciseSetsAsync_ReplacesTheSetsWithConsecutiveSetNumbers()
    {
        // Arrange
        var session = ArrangeOpenSession();
        var request = new SaveExerciseSetsRequest([new SessionSetRequest(8, 60), new SessionSetRequest(6, 62.5m)]);

        // Act
        await _service.SaveExerciseSetsAsync(_userId, session.Id, _exerciseId, request, CancellationToken.None);

        // Assert
        await _sessions.Received(1).SaveSetsAsync(
            _userId,
            session.Id,
            _exerciseId,
            Arg.Is<IReadOnlyList<SessionSet>>(sets =>
                sets.Count == 2
                && sets[0].SetNumber == 1 && sets[0].Reps == 8 && sets[0].WeightKg == 60 && sets[0].SessionId == session.Id && sets[0].ExerciseId == _exerciseId
                && sets[1].SetNumber == 2 && sets[1].Reps == 6 && sets[1].WeightKg == 62.5m),
            Arg.Any<IReadOnlyList<SessionSetRequest>?>(),
            Arg.Any<Func<CancellationToken, Task>>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(ProgressionReason.AddRep, true)]
    [InlineData(ProgressionReason.Deload, false)]
    [InlineData(ProgressionReason.ReducedVolume, false)]
    public async Task SaveExerciseSetsAsync_StoresTheSetRulesAndFlagsAnEarlySetThatHitTheLimit(ProgressionReason reason, bool snapshotted)
    {
        // Arrange
        var session = ArrangeOpenSession();
        session.WorkoutId = _workoutId;
        _workouts.GetByIdAsync(_workoutId, Arg.Any<CancellationToken>()).Returns(new Workout
        {
            Id = _workoutId,
            UserId = _userId,
            Exercises = [new() { ExerciseId = _exerciseId, TargetSets = 3, RepsMin = 8, RepsMax = 12, RirMin = 1, RirMax = 3 }],
        });
        var request = new SaveExerciseSetsRequest(
            [new SessionSetRequest(5, 60, 0), new SessionSetRequest(9, 57.5m, 0), new SessionSetRequest(5, 55, 0)],
            new ServedTargetRequest(60, 8, reason));

        // Act
        await _service.SaveExerciseSetsAsync(_userId, session.Id, _exerciseId, request, CancellationToken.None);

        // Assert
        await _sessions.Received(1).SaveSetsAsync(
            _userId,
            session.Id,
            _exerciseId,
            Arg.Is<IReadOnlyList<SessionSet>>(sets =>
                sets.Select(set => set.HitLimitEarly).SequenceEqual(new[] { snapshotted, false, false })
                && sets.All(set => snapshotted
                    ? set.PlannedSets == 3 && set.PlannedRepsMin == 8 && set.PlannedRirMin == 1
                    : set.PlannedSets == null && set.PlannedRepsMin == 8 && set.PlannedRirMin == null)),
            Arg.Any<IReadOnlyList<SessionSetRequest>?>(),
            Arg.Any<Func<CancellationToken, Task>>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(2, 2, true)]
    [InlineData(null, 1, false)]
    [InlineData(0, 1, false)]
    public async Task SaveExerciseSetsAsync_UsesTheServedEffortFloor_NeverBelowTheWorkoutEntry(int? servedRirMin, int storedRirMin, bool flagged)
    {
        // Arrange
        var session = ArrangeOpenSession();
        session.WorkoutId = _workoutId;
        _workouts.GetByIdAsync(_workoutId, Arg.Any<CancellationToken>()).Returns(new Workout
        {
            Id = _workoutId,
            UserId = _userId,
            Exercises = [new() { ExerciseId = _exerciseId, TargetSets = 3, RepsMin = 8, RepsMax = 12, RirMin = 1, RirMax = 3 }],
        });
        var request = new SaveExerciseSetsRequest(
            [new SessionSetRequest(9, 60, 0), new SessionSetRequest(8, 60, 1), new SessionSetRequest(8, 60, 1)],
            new ServedTargetRequest(60, 8, ProgressionReason.AddRep, servedRirMin));

        // Act
        await _service.SaveExerciseSetsAsync(_userId, session.Id, _exerciseId, request, CancellationToken.None);

        // Assert
        await _sessions.Received(1).SaveSetsAsync(
            _userId,
            session.Id,
            _exerciseId,
            Arg.Is<IReadOnlyList<SessionSet>>(sets => sets[0].HitLimitEarly == flagged && sets.All(set => set.PlannedRirMin == storedRirMin)),
            Arg.Any<IReadOnlyList<SessionSetRequest>?>(),
            Arg.Any<Func<CancellationToken, Task>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaveExerciseSetsAsync_StoresNoRulesAndNoFlag_WhenTheSessionHasNoWorkoutEntryForTheExercise()
    {
        // Arrange
        var session = ArrangeOpenSession();
        session.WorkoutId = _workoutId;
        _workouts.GetByIdAsync(_workoutId, Arg.Any<CancellationToken>()).Returns(new Workout { Id = _workoutId, UserId = _userId });
        var request = new SaveExerciseSetsRequest([new SessionSetRequest(3, 60, 0), new SessionSetRequest(3, 60, 0)]);

        // Act
        await _service.SaveExerciseSetsAsync(_userId, session.Id, _exerciseId, request, CancellationToken.None);

        // Assert
        await _sessions.Received(1).SaveSetsAsync(
            _userId,
            session.Id,
            _exerciseId,
            Arg.Is<IReadOnlyList<SessionSet>>(sets => sets.All(set => !set.HitLimitEarly && set.PlannedSets == null)),
            Arg.Any<IReadOnlyList<SessionSetRequest>?>(),
            Arg.Any<Func<CancellationToken, Task>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaveExerciseSetsAsync_ThrowsSessionNotFound_WhenTheSessionIsMissingOrBelongsToAnotherUser()
    {
        // Arrange
        var foreign = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = Guid.CreateVersion7(), StartedAt = Now };
        _sessions.GetByIdAsync(foreign.Id, Arg.Any<CancellationToken>()).Returns(foreign);
        var request = new SaveExerciseSetsRequest([]);

        // Act
        var missing = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.SaveExerciseSetsAsync(_userId, Guid.CreateVersion7(), _exerciseId, request, CancellationToken.None));
        var other = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.SaveExerciseSetsAsync(_userId, foreign.Id, _exerciseId, request, CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.SessionNotFound, missing.Code);
        Assert.Equal(ErrorCodes.SessionNotFound, other.Code);
    }

    [Fact]
    public async Task SaveExerciseSetsAsync_ThrowsSessionAlreadyFinished_WhenTheSessionIsClosed()
    {
        // Arrange
        var session = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, StartedAt = Now.AddHours(-1), FinishedAt = Now };
        _sessions.GetByIdAsync(session.Id, Arg.Any<CancellationToken>()).Returns(session);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.SaveExerciseSetsAsync(_userId, session.Id, _exerciseId, new SaveExerciseSetsRequest([]), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.SessionAlreadyFinished, exception.Code);
    }

    [Fact]
    public async Task SaveExerciseSetsAsync_ThrowsExerciseNotFound_WhenTheExerciseDoesNotExist()
    {
        // Arrange
        var session = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, StartedAt = Now };
        _sessions.GetByIdAsync(session.Id, Arg.Any<CancellationToken>()).Returns(session);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.SaveExerciseSetsAsync(_userId, session.Id, _exerciseId, new SaveExerciseSetsRequest([]), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.ExerciseNotFound, exception.Code);
        await _sessions.DidNotReceive().SaveSetsAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<IReadOnlyList<SessionSet>>(), Arg.Any<IReadOnlyList<SessionSetRequest>?>(), Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaveReadinessAsync_StoresTheValueOnTheOpenSession()
    {
        // Arrange
        var session = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, StartedAt = Now };
        _sessions.GetByIdAsync(session.Id, Arg.Any<CancellationToken>()).Returns(session);
        _sessions.SetReadinessAsync(_userId, session.Id, 4, Arg.Any<CancellationToken>()).Returns(true);

        // Act
        await _service.SaveReadinessAsync(_userId, session.Id, new SaveReadinessRequest(4), CancellationToken.None);

        // Assert
        await _sessions.Received(1).SetReadinessAsync(_userId, session.Id, 4, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaveReadinessAsync_ThrowsSessionNotFound_WhenTheSessionBelongsToAnotherUser()
    {
        // Arrange
        var foreign = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = Guid.CreateVersion7(), StartedAt = Now };
        _sessions.GetByIdAsync(foreign.Id, Arg.Any<CancellationToken>()).Returns(foreign);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.SaveReadinessAsync(_userId, foreign.Id, new SaveReadinessRequest(4), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.SessionNotFound, exception.Code);
        await _sessions.DidNotReceive().SetReadinessAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FinishSessionAsync_StoresTheElapsedSecondsAsTheDuration()
    {
        // Arrange
        var session = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, StartedAt = Now.AddMinutes(-45).AddSeconds(-30), Sets = [new SessionSet()] };
        _sessions.GetByIdAsync(session.Id, Arg.Any<CancellationToken>()).Returns(session);
        var end = CaptureClose(session.Id, SessionCloseResult.Finished);

        // Act
        await _service.FinishSessionAsync(_userId, session.Id, CancellationToken.None);

        // Assert
        var (finishedAt, seconds) = end(session, [Guid.CreateVersion7()]);
        Assert.True(finishedAt >= Now);
        Assert.InRange(seconds, 2730, 2739);
    }

    [Fact]
    public async Task FinishSessionAsync_StoresZeroSeconds_WhenTheSessionStartedAfterNow()
    {
        // Arrange
        var session = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, StartedAt = Now.AddMinutes(5), Sets = [new SessionSet()] };
        _sessions.GetByIdAsync(session.Id, Arg.Any<CancellationToken>()).Returns(session);
        var end = CaptureClose(session.Id, SessionCloseResult.Finished);

        // Act
        await _service.FinishSessionAsync(_userId, session.Id, CancellationToken.None);

        // Assert
        var (finishedAt, seconds) = end(session, [Guid.CreateVersion7()]);
        Assert.True(finishedAt >= Now);
        Assert.Equal(0, seconds);
    }

    [Theory]
    [InlineData(DeloadStatus.Accepted, false, 8.5)]
    [InlineData(DeloadStatus.Accepted, true, 7)]
    [InlineData(DeloadStatus.Ended, false, 7)]
    public async Task DeleteFinishedSessionAsync_MovesTheDeloadStart_ToTheNextSessionOfTheWindow(DeloadStatus status, bool trainedSince, double endsAfterDays)
    {
        // Arrange
        var (session, deload) = ArrangeDeloadSession(status);
        var next = session.StartedAt.AddDays(2);
        _sessions.GetFirstStartAsync(_userId, _exerciseId, deload.AvailableFrom, deload.EndsAt!.Value, Arg.Any<CancellationToken>()).Returns(next);
        _sessions.GetFirstStartAsync(_userId, _exerciseId, deload.EndsAt!.Value, DateTimeOffset.MaxValue, Arg.Any<CancellationToken>())
            .Returns(trainedSince ? Now : null);

        // Act
        await _service.DeleteFinishedSessionAsync(_userId, session.Id, CancellationToken.None);

        // Assert
        await _deloads.Received(1).MoveStartAsync(deload.Id, next, session.StartedAt.AddDays(endsAfterDays), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task DeleteFinishedSessionAsync_ExpiresTheDeload_OnlyWhenItWasOvertaken(bool trainedSince, bool hasNewerDeload)
    {
        // Arrange
        var (session, deload) = ArrangeDeloadSession(DeloadStatus.Accepted);
        var newer = new Deload { Id = Guid.CreateVersion7(), Status = DeloadStatus.Ended, CreatedAt = deload.CreatedAt.AddDays(1) };
        _deloads.GetByExercisesAsync(_userId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(hasNewerDeload ? [deload, newer] : [deload]);
        _sessions.GetFirstStartAsync(_userId, _exerciseId, deload.EndsAt!.Value, DateTimeOffset.MaxValue, Arg.Any<CancellationToken>())
            .Returns(trainedSince ? Now : null);
        var isOvertaken = trainedSince || hasNewerDeload;

        // Act
        await _service.DeleteFinishedSessionAsync(_userId, session.Id, CancellationToken.None);

        // Assert
        await _deloads.Received(isOvertaken ? 1 : 0).ExpireStartedAsync(deload.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        await _deloads.Received(isOvertaken ? 0 : 1).ClearStartAsync(_userId, _exerciseId, session.StartedAt, Arg.Any<CancellationToken>());
    }

    private (WorkoutSession Session, Deload Deload) ArrangeDeloadSession(DeloadStatus status)
    {
        var session = new WorkoutSession
        {
            Id = Guid.CreateVersion7(),
            UserId = _userId,
            StartedAt = Now.AddDays(-10),
            Sets = [new SessionSet { ExerciseId = _exerciseId }],
        };
        var deload = new Deload
        {
            Id = Guid.CreateVersion7(),
            Status = status,
            CreatedAt = Now.AddDays(-11),
            AvailableFrom = Now.AddDays(-11),
            StartsAt = session.StartedAt,
            EndsAt = session.StartedAt.AddDays(7),
        };
        _sessions.GetFinishedAsync(_userId, session.Id, Arg.Any<CancellationToken>()).Returns(session);
        _sessions.DeleteFinishedAsync(_userId, session.Id, Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await call.Arg<Func<CancellationToken, Task>>()(CancellationToken.None);
                return true;
            });
        _deloads.GetByExercisesAsync(_userId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([deload]);

        return (session, deload);
    }

    [Fact]
    public async Task FinishSessionAsync_EndsAtTheLastSet_WhenTheSessionWasLeftOpenForMoreThanTwelveHours()
    {
        // Arrange
        var session = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, StartedAt = Now.AddHours(-30), Sets = [new SessionSet()] };
        _sessions.GetByIdAsync(session.Id, Arg.Any<CancellationToken>()).Returns(session);
        var end = CaptureClose(session.Id, SessionCloseResult.Finished);

        // Act
        await _service.FinishSessionAsync(_userId, session.Id, CancellationToken.None);

        // Assert
        var (finishedAt, seconds) = end(session, [Guid.CreateVersion7(session.StartedAt.AddHours(2).AddMinutes(30))]);
        Assert.InRange(seconds, 8999, 9000);
        Assert.Equal(session.StartedAt.AddSeconds(9000).ToUnixTimeMilliseconds(), finishedAt.ToUnixTimeMilliseconds());
    }

    [Fact]
    public async Task FinishSessionAsync_ClosesTheSessionThroughTheLockedRepositoryMethod_WhenNoSetsWereSaved()
    {
        // Arrange
        var session = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, StartedAt = Now.AddMinutes(-10) };
        _sessions.GetByIdAsync(session.Id, Arg.Any<CancellationToken>()).Returns(session);
        _sessions.CloseOpenAsync(_userId, session.Id, Arg.Any<Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)>>(), Arg.Any<CancellationToken>())
            .Returns(SessionCloseResult.Removed);

        // Act
        await _service.FinishSessionAsync(_userId, session.Id, CancellationToken.None);

        // Assert
        await _sessions.Received(1).CloseOpenAsync(_userId, session.Id, Arg.Any<Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FinishSessionAsync_ThrowsSessionAlreadyFinished_WhenTheSessionWasFinishedBetweenTheCheckAndTheLock()
    {
        // Arrange
        var open = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, StartedAt = Now.AddMinutes(-10) };
        var finished = new WorkoutSession { Id = open.Id, UserId = _userId, StartedAt = open.StartedAt, FinishedAt = Now };
        _sessions.GetByIdAsync(open.Id, Arg.Any<CancellationToken>()).Returns(open, finished);
        _sessions.CloseOpenAsync(_userId, open.Id, Arg.Any<Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)>>(), Arg.Any<CancellationToken>())
            .Returns(SessionCloseResult.NotOpen);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.FinishSessionAsync(_userId, open.Id, CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.SessionAlreadyFinished, exception.Code);
    }

    [Fact]
    public async Task SaveExerciseSetsAsync_ThrowsSessionAlreadyFinished_WhenTheSessionWasFinishedBetweenTheCheckAndTheLock()
    {
        // Arrange
        var open = ArrangeOpenSession();
        var finished = new WorkoutSession { Id = open.Id, UserId = _userId, StartedAt = open.StartedAt, FinishedAt = Now };
        _sessions.GetByIdAsync(open.Id, Arg.Any<CancellationToken>()).Returns(open, finished);
        _sessions.SaveSetsAsync(
                _userId,
                open.Id,
                _exerciseId,
                Arg.Any<IReadOnlyList<SessionSet>>(),
                Arg.Any<IReadOnlyList<SessionSetRequest>?>(),
                Arg.Any<Func<CancellationToken, Task>>(),
                Arg.Any<CancellationToken>())
            .Returns(SetsSaveResult.SessionNotOpen);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.SaveExerciseSetsAsync(_userId, open.Id, _exerciseId, new SaveExerciseSetsRequest([new SessionSetRequest(8, 60)]), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.SessionAlreadyFinished, exception.Code);
    }

    [Fact]
    public async Task SaveExerciseSetsAsync_ThrowsSetsChanged_WhenTheStoredSetsAreNotTheOnesTheClientKnew()
    {
        // Arrange
        var session = ArrangeOpenSession();
        _sessions.SaveSetsAsync(
                _userId,
                session.Id,
                _exerciseId,
                Arg.Any<IReadOnlyList<SessionSet>>(),
                Arg.Any<IReadOnlyList<SessionSetRequest>?>(),
                Arg.Any<Func<CancellationToken, Task>>(),
                Arg.Any<CancellationToken>())
            .Returns(SetsSaveResult.SetsChanged);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.SaveExerciseSetsAsync(_userId, session.Id, _exerciseId, new SaveExerciseSetsRequest([new SessionSetRequest(8, 60)], null, []), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.SetsChanged, exception.Code);
    }

    [Fact]
    public async Task SaveExerciseSetsAsync_PassesThePreviousSetsAndTheDeloadStepToTheRepository()
    {
        // Arrange
        var session = ArrangeOpenSession();
        IReadOnlyList<SessionSetRequest> previous = [new SessionSetRequest(8, 60, 2)];

        // Act
        await _service.SaveExerciseSetsAsync(_userId, session.Id, _exerciseId, new SaveExerciseSetsRequest([new SessionSetRequest(8, 60, 2), new SessionSetRequest(8, 60, 1)], null, previous), CancellationToken.None);

        // Assert
        await _sessions.Received(1).SaveSetsAsync(
            _userId, session.Id, _exerciseId, Arg.Any<IReadOnlyList<SessionSet>>(), previous, Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>());
        await _deloads.Received(1).StartPendingAsync(_userId, _exerciseId, session.StartedAt, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FinishSessionAsync_ThrowsSessionAlreadyFinished_WhenTheSessionIsClosed()
    {
        // Arrange
        var session = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, StartedAt = Now.AddHours(-1), FinishedAt = Now };
        _sessions.GetByIdAsync(session.Id, Arg.Any<CancellationToken>()).Returns(session);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.FinishSessionAsync(_userId, session.Id, CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.SessionAlreadyFinished, exception.Code);
        await _sessions.DidNotReceive().CloseOpenAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetLastSessionAsync_ReturnsAnEmptySession_WhenThereIsNoFinishedSession()
    {
        // Arrange
        _workouts.GetByIdAsync(_workoutId, Arg.Any<CancellationToken>()).Returns(new Workout { Id = _workoutId, UserId = _userId });

        // Act
        var last = await _service.GetLastSessionAsync(_userId, _workoutId, CancellationToken.None);

        // Assert
        Assert.Null(last.SessionId);
        Assert.Null(last.StartedAt);
        Assert.Null(last.DurationSeconds);
        Assert.Empty(last.Exercises);
    }

    [Fact]
    public async Task GetLastSessionAsync_GroupsTheSetsPerExerciseOrderedBySetNumber()
    {
        // Arrange
        _workouts.GetByIdAsync(_workoutId, Arg.Any<CancellationToken>()).Returns(new Workout { Id = _workoutId, UserId = _userId });
        var squatId = Guid.CreateVersion7();
        var session = new WorkoutSession
        {
            Id = Guid.CreateVersion7(),
            UserId = _userId,
            WorkoutId = _workoutId,
            StartedAt = Now.AddHours(-1),
            DurationSeconds = 3600,
            Sets =
            [
                new SessionSet { ExerciseId = _exerciseId, SetNumber = 2, Reps = 6, WeightKg = 62.5m },
                new SessionSet { ExerciseId = squatId, SetNumber = 1, Reps = 5, WeightKg = 100 },
                new SessionSet { ExerciseId = _exerciseId, SetNumber = 1, Reps = 8, WeightKg = 60 },
            ],
        };
        _sessions.GetLastFinishedAsync(_userId, _workoutId, Arg.Any<CancellationToken>()).Returns(session);

        // Act
        var last = await _service.GetLastSessionAsync(_userId, _workoutId, CancellationToken.None);

        // Assert
        Assert.Equal(session.Id, last.SessionId);
        Assert.Equal(Now.AddHours(-1), last.StartedAt);
        Assert.Equal(3600, last.DurationSeconds);
        Assert.Equal([_exerciseId, squatId], last.Exercises.Select(exercise => exercise.ExerciseId));
        Assert.Equal([new SessionSetDto(1, 8, 60), new SessionSetDto(2, 6, 62.5m)], last.Exercises[0].Sets);
        Assert.Equal([new SessionSetDto(1, 5, 100)], last.Exercises[1].Sets);
    }

    [Fact]
    public async Task GetLastSessionAsync_ThrowsWorkoutNotFound_WhenTheWorkoutBelongsToAnotherUser()
    {
        // Arrange
        _workouts.GetByIdAsync(_workoutId, Arg.Any<CancellationToken>()).Returns(new Workout { Id = _workoutId, UserId = Guid.CreateVersion7() });

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.GetLastSessionAsync(_userId, _workoutId, CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.WorkoutNotFound, exception.Code);
    }

    [Fact]
    public async Task GetExerciseProgressAsync_ReturnsTheBestSetAndLowConfidenceEstimatePerDay_WhenNoRepsInReserveWasLogged()
    {
        // Arrange
        _exercises.GetByIdAsync(_userId, _exerciseId, Arg.Any<CancellationToken>()).Returns(new ExerciseCard { Id = _exerciseId });
        var day1 = new WorkoutSession { StartedAt = new DateTimeOffset(2026, 10, 20, 18, 0, 0, TimeSpan.Zero) };
        var day2 = new WorkoutSession { StartedAt = new DateTimeOffset(2026, 10, 22, 8, 0, 0, TimeSpan.Zero) };
        var sets = new List<SessionSet>
        {
            new() { Session = day2, Reps = 1, WeightKg = 105 },
            new() { Session = day1, Reps = 10, WeightKg = 80 },
            new() { Session = day1, Reps = 5, WeightKg = 100 },
            new() { Session = day1, Reps = 3, WeightKg = 100 },
        };
        _sessions.GetFinishedSetsAsync(_userId, _exerciseId, Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>()).Returns(sets);

        // Act
        var progress = (await _service.GetExerciseProgressAsync(_userId, _exerciseId, new ProgressFilter(), CancellationToken.None)).Points;

        // Assert
        Assert.Equal(2, progress.Count);
        Assert.Equal(new DateOnly(2026, 10, 20), progress[0].Date);
        Assert.Equal(new BestSetDto(5, 100), progress[0].BestSet);
        Assert.Equal(116.67m, progress[0].EstimatedOneRepMax);
        Assert.Equal(new DateOnly(2026, 10, 22), progress[1].Date);
        Assert.Equal(new BestSetDto(1, 105), progress[1].BestSet);
        Assert.Equal(105m, progress[1].EstimatedOneRepMax);
        Assert.All(progress, point => Assert.True(point.IsLowConfidence));
    }

    [Fact]
    public async Task GetExerciseProgressAsync_UsesOnlySetsWithRepsInReserveAndAtMostTwelveReps()
    {
        // Arrange
        _exercises.GetByIdAsync(_userId, _exerciseId, Arg.Any<CancellationToken>()).Returns(new ExerciseCard { Id = _exerciseId });
        var session = new WorkoutSession { StartedAt = new DateTimeOffset(2026, 10, 20, 18, 0, 0, TimeSpan.Zero) };
        var sessionId = Guid.NewGuid();
        var sets = new List<SessionSet>
        {
            new() { Session = session, SessionId = sessionId, SetNumber = 1, Reps = 20, WeightKg = 80, RepsInReserve = 0 },
            new() { Session = session, SessionId = sessionId, SetNumber = 2, Reps = 10, WeightKg = 100 },
            new() { Session = session, SessionId = sessionId, SetNumber = 3, Reps = 6, WeightKg = 80, RepsInReserve = 1 },
        };
        _sessions.GetFinishedSetsAsync(_userId, _exerciseId, Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>()).Returns(sets);

        // Act
        var progress = (await _service.GetExerciseProgressAsync(_userId, _exerciseId, new ProgressFilter(), CancellationToken.None)).Points;

        // Assert
        var point = Assert.Single(progress);
        Assert.Equal(new BestSetDto(6, 80), point.BestSet);
        Assert.Equal(98.67m, point.EstimatedOneRepMax);
        Assert.False(point.IsLowConfidence);
    }

    [Fact]
    public async Task GetExerciseProgressAsync_OmitsTheDay_WhenEverySetIsAboveTwelveReps()
    {
        // Arrange
        _exercises.GetByIdAsync(_userId, _exerciseId, Arg.Any<CancellationToken>()).Returns(new ExerciseCard { Id = _exerciseId });
        var session = new WorkoutSession { StartedAt = new DateTimeOffset(2026, 10, 20, 18, 0, 0, TimeSpan.Zero) };
        _sessions.GetFinishedSetsAsync(_userId, _exerciseId, Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>())
            .Returns(new List<SessionSet> { new() { Session = session, SessionId = Guid.NewGuid(), Reps = 20, WeightKg = 50, RepsInReserve = 0 } });

        // Act
        var response = await _service.GetExerciseProgressAsync(_userId, _exerciseId, new ProgressFilter(), CancellationToken.None);

        // Assert
        Assert.Empty(response.Points);
        Assert.Equal(1, response.OmittedDays);
    }

    [Fact]
    public async Task GetExerciseProgressAsync_BucketsTheSessionsByTheRequestedTimeZone()
    {
        // Arrange
        _exercises.GetByIdAsync(_userId, _exerciseId, Arg.Any<CancellationToken>()).Returns(new ExerciseCard { Id = _exerciseId });
        var session = new WorkoutSession { StartedAt = new DateTimeOffset(2026, 11, 10, 22, 30, 0, TimeSpan.Zero) };
        _sessions.GetFinishedSetsAsync(_userId, _exerciseId, Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>())
            .Returns(new List<SessionSet> { new() { Session = session, Reps = 5, WeightKg = 100 } });

        // Act
        var progress = (await _service.GetExerciseProgressAsync(_userId, _exerciseId, new ProgressFilter { TimeZone = "Europe/Bucharest" }, CancellationToken.None)).Points;

        // Assert
        Assert.Equal(new DateOnly(2026, 11, 11), Assert.Single(progress).Date);
    }

    [Theory]
    [InlineData(2026, 3, 28, 21, 30, 28)]
    [InlineData(2026, 3, 28, 22, 30, 29)]
    [InlineData(2026, 10, 24, 20, 30, 24)]
    [InlineData(2026, 10, 24, 21, 30, 25)]
    public async Task GetExerciseProgressAsync_BucketsTheSessionsAcrossDaylightSavingTransitions(int year, int month, int day, int hour, int minute, int expectedDay)
    {
        // Arrange
        _exercises.GetByIdAsync(_userId, _exerciseId, Arg.Any<CancellationToken>()).Returns(new ExerciseCard { Id = _exerciseId });
        var session = new WorkoutSession { StartedAt = new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.Zero) };
        _sessions.GetFinishedSetsAsync(_userId, _exerciseId, Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>())
            .Returns(new List<SessionSet> { new() { Session = session, Reps = 5, WeightKg = 100 } });

        // Act
        var progress = (await _service.GetExerciseProgressAsync(_userId, _exerciseId, new ProgressFilter { TimeZone = "Europe/Bucharest" }, CancellationToken.None)).Points;

        // Assert
        Assert.Equal(expectedDay, Assert.Single(progress).Date.Day);
    }

    [Fact]
    public async Task GetExerciseProgressAsync_UsesUtc_WhenTheTimeZoneIsEmpty()
    {
        // Arrange
        _exercises.GetByIdAsync(_userId, _exerciseId, Arg.Any<CancellationToken>()).Returns(new ExerciseCard { Id = _exerciseId });
        var session = new WorkoutSession { StartedAt = new DateTimeOffset(2026, 11, 10, 22, 30, 0, TimeSpan.Zero) };
        _sessions.GetFinishedSetsAsync(_userId, _exerciseId, Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>())
            .Returns(new List<SessionSet> { new() { Session = session, Reps = 5, WeightKg = 100 } });

        // Act
        var progress = (await _service.GetExerciseProgressAsync(_userId, _exerciseId, new ProgressFilter { TimeZone = "" }, CancellationToken.None)).Points;

        // Assert
        Assert.Equal(new DateOnly(2026, 11, 10), Assert.Single(progress).Date);
    }

    [Theory]
    [InlineData(ProgressRange.ThreeMonths, 3)]
    [InlineData(ProgressRange.OneYear, 12)]
    [InlineData(ProgressRange.All, 0)]
    public async Task GetExerciseProgressAsync_AsksTheRepositoryOnlyForTheRequestedRange(ProgressRange range, int months)
    {
        // Arrange
        _exercises.GetByIdAsync(_userId, _exerciseId, Arg.Any<CancellationToken>()).Returns(new ExerciseCard { Id = _exerciseId });
        _sessions.GetFinishedSetsAsync(_userId, _exerciseId, Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>()).Returns(new List<SessionSet>());
        var before = DateTimeOffset.UtcNow;

        // Act
        await _service.GetExerciseProgressAsync(_userId, _exerciseId, new ProgressFilter { Range = range }, CancellationToken.None);

        // Assert
        var since = (DateTimeOffset?)_sessions.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(ISessionsRepository.GetFinishedSetsAsync)).GetArguments()[2];
        if (months == 0)
        {
            Assert.Null(since);
        }
        else
        {
            Assert.InRange(since!.Value, before.AddMonths(-months), DateTimeOffset.UtcNow.AddMonths(-months));
        }
    }

    [Fact]
    public async Task GetExerciseProgressAsync_ReturnsAnEmptyList_WhenThereAreNoSets()
    {
        // Arrange
        _exercises.GetByIdAsync(_userId, _exerciseId, Arg.Any<CancellationToken>()).Returns(new ExerciseCard { Id = _exerciseId });
        _sessions.GetFinishedSetsAsync(_userId, _exerciseId, Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>()).Returns(new List<SessionSet>());

        // Act
        var progress = (await _service.GetExerciseProgressAsync(_userId, _exerciseId, new ProgressFilter(), CancellationToken.None)).Points;

        // Assert
        Assert.Empty(progress);
    }

    [Fact]
    public async Task GetExerciseProgressAsync_ThrowsExerciseNotFound_WhenTheExerciseDoesNotExist()
    {
        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.GetExerciseProgressAsync(_userId, _exerciseId, new ProgressFilter(), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.ExerciseNotFound, exception.Code);
    }

    private WorkoutSession ArrangeOpenSession()
    {
        var session = new WorkoutSession { Id = Guid.CreateVersion7(), UserId = _userId, StartedAt = Now };
        _sessions.GetByIdAsync(session.Id, Arg.Any<CancellationToken>()).Returns(session);
        _exercises.GetByIdAsync(_userId, _exerciseId, Arg.Any<CancellationToken>()).Returns(new ExerciseCard { Id = _exerciseId });

        _sessions.SaveSetsAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<SessionSet>>(),
                Arg.Any<IReadOnlyList<SessionSetRequest>?>(),
                Arg.Any<Func<CancellationToken, Task>>(),
                Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await call.ArgAt<Func<CancellationToken, Task>>(5)(CancellationToken.None);

                return SetsSaveResult.Saved;
            });

        return session;
    }

    private Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)> CaptureClose(Guid sessionId, SessionCloseResult result)
    {
        Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)>? end = null;
        _sessions.CloseOpenAsync(_userId, sessionId, Arg.Do<Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)>>(captured => end = captured), Arg.Any<CancellationToken>())
            .Returns(result);

        return (session, ids) => end!(session, ids);
    }
}
