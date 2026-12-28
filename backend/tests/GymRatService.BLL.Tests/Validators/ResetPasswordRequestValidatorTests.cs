using GymRatService.API.Validators;
using GymRatService.Common.DTOs.Auth;

namespace GymRatService.BLL.Tests.Validators;

public class ResetPasswordRequestValidatorTests
{
    private readonly ResetPasswordRequestValidator _validator = new();

    [Fact]
    public async Task Passes_WhenTheRequestIsValid()
    {
        // Act
        var result = await _validator.ValidateAsync(new ResetPasswordRequest("abc123", "new-password"));

        // Assert
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("", "new-password", "Token")]
    [InlineData("abc", "short", "NewPassword")]
    [InlineData("abc", "", "NewPassword")]
    public async Task Fails_WhenARuleIsBroken(string token, string password, string expectedProperty)
    {
        // Act
        var result = await _validator.ValidateAsync(new ResetPasswordRequest(token, password));

        // Assert
        Assert.Contains(result.Errors, error => error.PropertyName == expectedProperty);
    }

    [Fact]
    public async Task Fails_WhenTheTokenOrThePasswordIsTooLong()
    {
        // Act
        var result = await _validator.ValidateAsync(new ResetPasswordRequest(new string('a', 129), new string('p', 129)));

        // Assert
        Assert.Equal(2, result.Errors.Count);
    }
}
