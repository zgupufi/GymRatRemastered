using System.Globalization;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.Enums;
using GymRatService.API.Validators;

namespace GymRatService.BLL.Tests.Validators;

public class RegisterRequestValidatorTests
{
    private readonly RegisterRequestValidator _validator = new();

    [Fact]
    public async Task Validate_Passes_WhenTheRequestIsValid()
    {
        // Act
        var result = await _validator.ValidateAsync(
            new RegisterRequest("ana@example.com", "password123", "Ana", null, WeightUnit.Pounds, TrainingLevel.Beginner));

        // Assert
        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task Validate_ReportsEveryFailingRule()
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo("en");

        // Act
        var result = await _validator.ValidateAsync(
            new RegisterRequest("not-an-email", "short", "", new string('p', 51), (WeightUnit)5, (TrainingLevel)3));

        // Assert
        Assert.Equal(
            ["Email", "Password", "FirstName", "LastName", "WeightUnit", "TrainingLevel"],
            result.Errors.Select(error => error.PropertyName));
    }

    [Theory]
    [InlineData("en", "'First Name' must not be empty.")]
    [InlineData("ro", "'First Name' nu ar trebui să fie goală.")]
    public async Task Validate_UsesTheLocalizedFluentValidationMessages(string culture, string expectedMessage)
    {
        // Arrange
        CultureInfo.CurrentUICulture = new CultureInfo(culture);

        // Act
        var result = await _validator.ValidateAsync(
            new RegisterRequest("ana@example.com", "password123", "", null, WeightUnit.Kilograms));

        // Assert
        var error = Assert.Single(result.Errors);
        Assert.Equal(expectedMessage, error.ErrorMessage);
    }

    [Fact]
    public async Task Validate_Fails_WhenThePasswordIsLongerThanTheMaximum()
    {
        // Act
        var result = await _validator.ValidateAsync(
            new RegisterRequest("ana@example.com", new string('p', 129), "Ana", null, WeightUnit.Kilograms));

        // Assert
        Assert.Equal("Password", Assert.Single(result.Errors).PropertyName);
    }
}
