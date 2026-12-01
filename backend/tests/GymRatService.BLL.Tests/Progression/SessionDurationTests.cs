using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class SessionDurationTests
{
    [Theory]
    [InlineData(3600, null, 3600)]
    [InlineData(14400, null, 14400)]
    [InlineData(14401, null, null)]
    [InlineData(14401, 3900, 3900)]
    [InlineData(3600, 1800, 1800)]
    [InlineData(null, null, null)]
    [InlineData(null, 1800, 1800)]
    public void Effective_PrefersTheCorrectionAndDistrustsAnOverlongTimer(int? recorded, int? corrected, int? expected)
    {
        // Act
        var effective = SessionDuration.Effective(recorded, corrected, SessionRatingSettings.Default);

        // Assert
        Assert.Equal(expected, effective);
    }

    [Theory]
    [InlineData(14400, false)]
    [InlineData(14401, true)]
    public void NeedsCheck_StartsAboveFourHours(int recorded, bool expected)
    {
        // Act
        var needsCheck = SessionDuration.NeedsCheck(recorded, SessionRatingSettings.Default);

        // Assert
        Assert.Equal(expected, needsCheck);
    }
}
