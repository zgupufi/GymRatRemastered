using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Services;
using NSubstitute;

namespace GymRatService.BLL.Tests.Services;

public class AbandonedSessionsServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly Guid _userId = Guid.CreateVersion7();
    private readonly ISessionsRepository _sessions = Substitute.For<ISessionsRepository>();
    private readonly AbandonedSessionsService _service;

    public AbandonedSessionsServiceTests()
    {
        _service = new AbandonedSessionsService(_sessions, new AdjustableTimeProvider(Now));
    }

    [Fact]
    public async Task CloseAsync_DoesNothing_WhenThereIsNoOpenSession()
    {
        await _service.CloseAsync(_userId, CancellationToken.None);

        await _sessions.DidNotReceiveWithAnyArgs().CloseOpenAsync(default, default, default!, default);
    }

    [Fact]
    public async Task CloseAsync_DoesNothing_WhenTheOpenSessionIsYoungAndHasAWorkout()
    {
        _sessions.GetOpenHeaderAsync(_userId, Arg.Any<CancellationToken>())
            .Returns(new WorkoutSession { Id = Guid.CreateVersion7(), WorkoutId = Guid.CreateVersion7(), StartedAt = Now.AddHours(-11) });

        await _service.CloseAsync(_userId, CancellationToken.None);

        await _sessions.DidNotReceiveWithAnyArgs().CloseOpenAsync(default, default, default!, default);
    }

    [Theory]
    [InlineData(13, true)]
    [InlineData(1, false)]
    public async Task CloseAsync_ClosesAnOldSessionOrOneWithoutWorkout_AtTheTimeOfItsLastSet(int hoursOld, bool hasWorkout)
    {
        var open = new WorkoutSession
        {
            Id = Guid.CreateVersion7(),
            WorkoutId = hasWorkout ? Guid.CreateVersion7() : null,
            StartedAt = Now.AddHours(-hoursOld),
        };
        _sessions.GetOpenHeaderAsync(_userId, Arg.Any<CancellationToken>()).Returns(open);
        Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)>? end = null;
        _sessions.CloseOpenAsync(_userId, open.Id, Arg.Do<Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)>>(captured => end = captured), Arg.Any<CancellationToken>())
            .Returns(SessionCloseResult.Finished);

        await _service.CloseAsync(_userId, CancellationToken.None);

        var lastSet = open.StartedAt.AddMinutes(50);
        var (finishedAt, seconds) = end!(open, [Guid.CreateVersion7(open.StartedAt.AddMinutes(10)), Guid.CreateVersion7(lastSet)]);
        Assert.Equal(lastSet.ToUnixTimeMilliseconds(), finishedAt.ToUnixTimeMilliseconds());
        Assert.InRange(seconds, 2999, 3000);
    }

    [Fact]
    public async Task CloseAsync_KeepsTheEndBetweenTheStartAndTwelveHoursAfterIt()
    {
        var open = new WorkoutSession { Id = Guid.CreateVersion7(), StartedAt = Now.AddHours(-30) };
        _sessions.GetOpenHeaderAsync(_userId, Arg.Any<CancellationToken>()).Returns(open);
        Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)>? end = null;
        _sessions.CloseOpenAsync(_userId, open.Id, Arg.Do<Func<WorkoutSession, IReadOnlyList<Guid>, (DateTimeOffset FinishedAt, int DurationSeconds)>>(captured => end = captured), Arg.Any<CancellationToken>())
            .Returns(SessionCloseResult.Finished);

        await _service.CloseAsync(_userId, CancellationToken.None);

        var late = end!(open, [Guid.CreateVersion7(open.StartedAt.AddHours(20))]);
        var early = end(open, [Guid.CreateVersion7(open.StartedAt.AddHours(-1))]);
        Assert.Equal((open.StartedAt.AddHours(12), 43200), late);
        Assert.Equal((open.StartedAt, 0), early);
    }
}
