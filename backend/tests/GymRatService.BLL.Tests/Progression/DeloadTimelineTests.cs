using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class DeloadTimelineTests
{
    private static readonly DateTimeOffset Accepted = new(2026, 3, 2, 18, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(28 * 24 - 1, true)]
    [InlineData(28 * 24, false)]
    public void From_KeepsAPendingDeload_ForItsLifetime(int hoursLater, bool isCurrent)
    {
        // Arrange
        var record = Record(DeloadStatus.Accepted);

        // Act
        var timeline = DeloadTimeline.From([record], Accepted.AddHours(hoursLater));

        // Assert
        Assert.Equal(isCurrent, timeline.Current is not null);
        Assert.Null(timeline.TrendRestartsAt);
        Assert.Null(timeline.DeclinedAt);
    }

    [Theory]
    [InlineData(7 * 24 - 1, true)]
    [InlineData(7 * 24, false)]
    public void From_EndsARunningDeload_AtItsEnd(int hoursLater, bool isCurrent)
    {
        // Arrange
        var record = Record(DeloadStatus.Accepted, Accepted, Accepted.AddDays(7));

        // Act
        var timeline = DeloadTimeline.From([record], Accepted.AddHours(hoursLater));

        // Assert
        Assert.Equal(isCurrent, timeline.Current is not null);
        Assert.Equal(Accepted, timeline.TrendRestartsAt);
    }

    [Fact]
    public void From_TakesTheLatestRestartAndTheLatestRefusal()
    {
        // Arrange
        DeloadRecord[] records =
        [
            Record(DeloadStatus.Ended, Accepted, Accepted.AddDays(2)),
            Record(DeloadStatus.Accepted, Accepted.AddDays(30), Accepted.AddDays(37)),
            Record(DeloadStatus.Declined, resolvedAt: Accepted.AddDays(40)),
            Record(DeloadStatus.Cancelled, resolvedAt: Accepted.AddDays(45)),
            Record(DeloadStatus.Expired, resolvedAt: Accepted.AddDays(50)),
        ];

        // Act
        var timeline = DeloadTimeline.From(records, Accepted.AddDays(60));

        // Assert
        Assert.Null(timeline.Current);
        Assert.Equal(Accepted.AddDays(30), timeline.TrendRestartsAt);
        Assert.Equal(Accepted.AddDays(45), timeline.DeclinedAt);
    }

    [Fact]
    public void From_ReadsTheAcheRefusalsOnly_FromRecordsWithTheJointAcheTrigger()
    {
        // Arrange
        DeloadRecord[] records =
        [
            Record(DeloadStatus.Declined, resolvedAt: Accepted.AddDays(10)) with { Trigger = DeloadTrigger.JointAche },
            Record(DeloadStatus.Declined, resolvedAt: Accepted.AddDays(20)),
            Record(DeloadStatus.Declined, resolvedAt: Accepted.AddDays(30)) with { Trigger = DeloadTrigger.StallAfterRelief },
        ];

        // Act
        var timeline = DeloadTimeline.From(records, Accepted.AddDays(60));

        // Assert
        Assert.Equal(Accepted.AddDays(30), timeline.DeclinedAt);
        Assert.Equal(Accepted.AddDays(10), timeline.AcheDeclinedAt);
    }

    private static DeloadRecord Record(
        DeloadStatus status, DateTimeOffset? startsAt = null, DateTimeOffset? endsAt = null, DateTimeOffset? resolvedAt = null) =>
        new(Guid.CreateVersion7(), status, Accepted, startsAt, endsAt, resolvedAt);
}
