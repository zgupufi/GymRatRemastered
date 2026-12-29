using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class JointAcheDetectorTests
{
    private static readonly DateTimeOffset Day = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("..x", false)]
    [InlineData(".xx", true)]
    [InlineData("x.x", true)]
    [InlineData("xx.", true)]
    [InlineData("xxx", true)]
    [InlineData("x..", false)]
    [InlineData("x...x", false)]
    [InlineData("xx...", false)]
    [InlineData("x", false)]
    [InlineData("xx", true)]
    [InlineData("", false)]
    public void IsRepeated_NeedsTwoFlagsInTheLastThreeSessions(string newestLast, bool expected)
    {
        var sessions = Sessions(newestLast);

        Assert.Equal(expected, JointAcheDetector.IsRepeated(sessions, null));
    }

    [Theory]
    [InlineData("xx.", true)]
    [InlineData("xx..", false)]
    [InlineData("x.x.", false)]
    [InlineData("x.x", true)]
    public void IsRepeated_ReleasesTheHoldAfterTheSecondCleanSession_WhenTheFlagsWereNextToEachOther(string newestLast, bool expected)
    {
        var sessions = Sessions(newestLast);

        Assert.Equal(expected, JointAcheDetector.IsRepeated(sessions, null, JointAcheSettings.Default, Day.AddDays(newestLast.Length)));
    }

    [Fact]
    public void IsRepeated_IgnoresTheOrderTheSessionsWereLoadedIn()
    {
        var sessions = Sessions("x...xx").AsEnumerable().Reverse().ToList();

        Assert.True(JointAcheDetector.IsRepeated(sessions, null));
    }

    [Fact]
    public void IsRepeated_CountsOnlySessionsAfterTheTrendRestart()
    {
        var sessions = Sessions("xx.");

        Assert.False(JointAcheDetector.IsRepeated(sessions, Day.AddDays(2)));
        Assert.False(JointAcheDetector.IsRepeated(sessions, Day.AddDays(1)));
        Assert.True(JointAcheDetector.IsRepeated(sessions, Day));
    }

    [Fact]
    public void IsRepeated_IgnoresAchesOlderThanTheOfferLifetime()
    {
        var sessions = new List<ExerciseSession>
        {
            new(Day, [], HadJointAche: true),
            new(Day.AddDays(3), [], HadJointAche: true),
            new(Day.AddDays(92), [], HadJointAche: false),
        };

        Assert.True(JointAcheDetector.IsRepeated(sessions, null));
        Assert.False(JointAcheDetector.IsRepeated(sessions, null, JointAcheSettings.Default, Day.AddDays(92)));
    }

    [Fact]
    public void IsRepeated_CountsTwoSessionsOfOneDayOnce()
    {
        var sessions = new List<ExerciseSession>
        {
            new(Day, [], HadJointAche: true),
            new(Day.AddHours(3), [], HadJointAche: false),
            new(Day.AddDays(1), [], HadJointAche: false),
        };

        Assert.False(JointAcheDetector.IsRepeated(sessions, null, JointAcheSettings.Default, Day.AddDays(2)));
        Assert.True(JointAcheDetector.IsRepeated([.. sessions, new ExerciseSession(Day.AddDays(1).AddHours(2), [], HadJointAche: true)], null, JointAcheSettings.Default, Day.AddDays(2)));
    }

    [Fact]
    public void IsRepeated_CountsAFlaggedSession_OfADayWhenOneOfTwoWasFlagged()
    {
        var sessions = new List<ExerciseSession>
        {
            new(Day, [], HadJointAche: true),
            new(Day.AddHours(3), [], HadJointAche: true),
        };

        Assert.False(JointAcheDetector.IsRepeated(sessions, null, JointAcheSettings.Default, Day.AddDays(1)));
    }

    private static List<ExerciseSession> Sessions(string newestLast) =>
        [.. newestLast.Select((mark, index) => new ExerciseSession(Day.AddDays(index), [], HadJointAche: mark == 'x'))];
}
