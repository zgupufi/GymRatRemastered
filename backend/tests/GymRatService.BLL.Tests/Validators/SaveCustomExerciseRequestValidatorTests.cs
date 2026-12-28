using GymRatService.API.Validators;
using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.Enums;

namespace GymRatService.BLL.Tests.Validators;

public class SaveCustomExerciseRequestValidatorTests
{
    private readonly SaveCustomExerciseRequestValidator _validator = new();

    [Theory]
    [InlineData(null, true)]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", true)]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", true)]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ", true)]
    [InlineData("https://youtube.com/shorts/dQw4w9WgXcQ", true)]
    [InlineData("https://www.youtube.com/shorts/dQw4w9WgXcQ?feature=share", true)]
    [InlineData("https://m.youtube.com/shorts/dQw4w9WgXcQ", true)]
    [InlineData("https://youtube.com/shorts/short", false)]
    [InlineData("https://youtube.com/shorts/", false)]
    [InlineData("http://youtube.com/shorts/dQw4w9WgXcQ", false)]
    [InlineData("https://example.com/shorts/dQw4w9WgXcQ", false)]
    public async Task Validate_AcceptsOnlyAnHttpsYoutubeVideoLink(string? link, bool expected)
    {
        // Arrange
        var request = new SaveCustomExerciseRequest("Low cable row", MuscleGroup.Back, Equipment.Cable, null, link);

        // Act
        var result = await _validator.ValidateAsync(request);

        // Assert
        Assert.Equal(expected, result.IsValid);
    }
}
