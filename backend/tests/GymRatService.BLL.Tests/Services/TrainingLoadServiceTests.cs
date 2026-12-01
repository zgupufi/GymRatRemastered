using GymRatService.Common.Enums;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Progression;
using GymRatService.Service.Services;
using NSubstitute;

namespace GymRatService.BLL.Tests.Services;

public class TrainingLoadServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly Guid _userId = Guid.CreateVersion7();
    private readonly ISessionsRepository _sessions = Substitute.For<ISessionsRepository>();
    private readonly AdjustableTimeProvider _time = new(Now);
    private readonly TrainingLoadService _service;

    public TrainingLoadServiceTests()
    {
        _service = new TrainingLoadService(_sessions, _time);
        _sessions.GetFinishedStartedBetweenAsync(_userId, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), CancellationToken.None)
            .Returns([]);
    }

    [Fact]
    public async Task GetTrainingLoadAsync_ReadsTheTwentyEightDaysBeforeNow()
    {
        // Act
        var state = await _service.GetTrainingLoadAsync(_userId, CancellationToken.None);

        // Assert
        Assert.Equal(Now, state.AsOf);
        Assert.Equal(0, state.Baseline.SessionCount);
        await _sessions.Received(1).GetFinishedStartedBetweenAsync(_userId, Now.AddDays(-28), Now, CancellationToken.None);
        await _sessions.Received(1).HasFinishedStartedByAsync(_userId, Now.AddDays(-28), CancellationToken.None);
    }

    [Fact]
    public async Task GetTrainingLoadAsync_MapsTheLoggedSessionsIntoTheCalculation()
    {
        // Arrange
        var exerciseId = Guid.CreateVersion7();
        var sessions = new[] { 1, 10, 17 }.Select(days => new WorkoutSession
        {
            Id = Guid.CreateVersion7(),
            UserId = _userId,
            StartedAt = Now.AddDays(-days),
            DurationSeconds = 20000,
            DurationOverrideSeconds = 3600,
            SessionRpe = 6,
            Sets = [new SessionSet { ExerciseId = exerciseId, RepsInReserve = 0 }],
        }).ToList();
        _sessions.GetFinishedStartedBetweenAsync(_userId, Now.AddDays(-28), Now, CancellationToken.None).Returns(sessions);
        _sessions.HasFinishedStartedByAsync(_userId, Now.AddDays(-28), CancellationToken.None).Returns(true);

        // Act
        var state = await _service.GetTrainingLoadAsync(_userId, CancellationToken.None);

        // Assert
        Assert.Equal(new LoadComparison(TrainingLoadComparisonStatus.Available, 360m, 270m, 360m / 270m), state.Comparison);
        Assert.Equal(
            new ExerciseFailureCount(exerciseId, new FailureCount(1, 1, 0), new FailureCount(3, 3, 0)),
            Assert.Single(state.ExerciseFailures));
    }
}
