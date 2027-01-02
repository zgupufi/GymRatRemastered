using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.BLL.Tests.Progression;

public class TrainingLevelsTests
{
    [Theory]
    [InlineData(null, TrainingLevel.Intermediate)]
    [InlineData(TrainingLevel.Beginner, TrainingLevel.Beginner)]
    [InlineData(TrainingLevel.Intermediate, TrainingLevel.Intermediate)]
    [InlineData(TrainingLevel.Advanced, TrainingLevel.Advanced)]
    public void Effective_TreatsAnUnsetLevelAsIntermediate(TrainingLevel? level, TrainingLevel expected)
    {
        // Act
        var effective = level.Effective();

        // Assert
        Assert.Equal(expected, effective);
    }
}
