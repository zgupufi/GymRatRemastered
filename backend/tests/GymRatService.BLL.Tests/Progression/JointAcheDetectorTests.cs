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

    private static List<ExerciseSession> Sessions(string newestLast) =>
        [.. newestLast.Select((mark, index) => new ExerciseSession(Day.AddDays(index), [], HadJointAche: mark == 'x'))];
}
