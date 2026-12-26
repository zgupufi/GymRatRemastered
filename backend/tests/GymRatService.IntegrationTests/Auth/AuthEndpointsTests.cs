using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Users;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using Microsoft.IdentityModel.JsonWebTokens;

namespace GymRatService.IntegrationTests.Auth;

public sealed class AuthEndpointsTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Register_ReturnsCreatedAndTheNewUserCanLogIn()
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(" Ana@Example.com ", "password123", " Ana ", " Pop ", WeightUnit.Pounds, TrainingLevel.Beginner));

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("ana@example.com", "password123"));
        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        var token = new JsonWebToken(login.AccessToken);
        Assert.Equal(7, Guid.Parse(token.Subject).Version);

        var profile = await _factory.CreateBearerClient(login.AccessToken).GetFromJsonAsync<UserProfileDto>("/api/users/me");
        Assert.NotNull(profile);
        Assert.Equal(new UserProfileDto(profile.Id, "Ana", "Pop", "ana@example.com", WeightUnit.Pounds, 90, TrainingLevel.Beginner), profile);
    }

    [Fact]
    public async Task Register_LeavesTheTrainingLevelUnset_WhenTheBodyOmitsIt()
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new { email = "ana@example.com", password = "password123", firstName = "Ana", weightUnit = 0 });

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("ana@example.com", "password123"));
        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        var profile = await _factory.CreateBearerClient(login.AccessToken).GetFromJsonAsync<UserProfileDto>("/api/users/me");
        Assert.NotNull(profile);
        Assert.Equal(new UserProfileDto(profile.Id, "Ana", null, "ana@example.com", WeightUnit.Kilograms, 90, null), profile);
    }

    [Theory]
    [InlineData("en", "The request is not valid.", "'Training Level' has a range of values which does not include '3'.")]
    [InlineData("ro", "Cererea nu este validă.", "'Training Level' are o serie de valori care nu sunt incluse în '3'.")]
    public async Task Register_ReturnsInvalidRequest_WhenTheTrainingLevelIsUnknown(string language, string expectedMessage, string expectedFieldMessage)
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);

        // Act
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new { email = "ana@example.com", password = "password123", firstName = "Ana", weightUnit = 0, trainingLevel = 3 });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.NotNull(error);
        Assert.Equal(ErrorCodes.InvalidRequest, error.Code);
        Assert.Equal(expectedMessage, error.Message);
        Assert.Equal(new ValidationError("TrainingLevel", expectedFieldMessage), Assert.Single(error.Errors!));
    }

    [Theory]
    [InlineData("en", "An account with this email already exists.")]
    [InlineData("ro", "Există deja un cont cu această adresă de email.")]
    public async Task Register_ReturnsBadRequestWithEmailAlreadyExists_WhenTheEmailIsTaken(string language, string expectedMessage)
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
        await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("ana@example.com", "password123", "Ana", null, WeightUnit.Kilograms));

        // Act
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("ANA@example.com", "another-password", "Ana", null, WeightUnit.Kilograms));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(new ErrorResponse(ErrorCodes.EmailAlreadyExists, expectedMessage), error);
    }

    [Fact]
    public async Task Register_ReturnsOneCreatedAndOneBadRequestWithEmailAlreadyExists_WhenTheSameEmailIsRegisteredInParallel()
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateClient();
        var request = new RegisterRequest("ana@example.com", "password123", "Ana", null, WeightUnit.Kilograms);

        // Act
        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => client.PostAsJsonAsync("/api/auth/register", request))));

        // Assert
        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        var rejected = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.BadRequest);
        var error = await rejected.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ErrorCodes.EmailAlreadyExists, error!.Code);
    }

    [Fact]
    public async Task Register_ReturnsBadRequestWithEveryValidationError_WhenTheRequestIsInvalid()
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("not-an-email", "1234567", "", null, WeightUnit.Kilograms));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.NotNull(error);
        Assert.Equal(ErrorCodes.InvalidRequest, error.Code);
        Assert.Equal("The request is not valid.", error.Message);
        Assert.Equal(
        [
            new ValidationError("Email", "'Email' is not a valid email address."),
            new ValidationError("Password", "The length of 'Password' must be at least 8 characters. You entered 7 characters."),
            new ValidationError("FirstName", "'First Name' must not be empty."),
        ], error.Errors);
    }

    [Fact]
    public async Task Register_ReturnsRomanianValidationMessages_WhenTheLanguageIsRomanian()
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ro");

        // Act
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("ana@example.com", "password123", "", null, WeightUnit.Kilograms));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.NotNull(error);
        Assert.Equal("Cererea nu este validă.", error.Message);
        var validationError = Assert.Single(error.Errors!);
        Assert.Equal("FirstName", validationError.Property);
        Assert.Equal("'First Name' nu ar trebui să fie goală.", validationError.Message);
    }

    [Fact]
    public async Task Login_ReturnsATokenThatAuthenticatesTheProfileEndpoint()
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateClient();
        await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("ana@example.com", "password123", "Ana", "Pop", WeightUnit.Pounds));

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("ANA@example.com", "password123"));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        Assert.False(string.IsNullOrEmpty(login.AccessToken));
        Assert.InRange(login.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(14), DateTimeOffset.UtcNow.AddMinutes(16));

        var profile = await _factory.CreateBearerClient(login.AccessToken).GetFromJsonAsync<UserProfileDto>("/api/users/me");
        Assert.NotNull(profile);
        Assert.Equal(new UserProfileDto(profile.Id, "Ana", "Pop", "ana@example.com", WeightUnit.Pounds, 90, null), profile);
    }

    [Theory]
    [InlineData("ana@example.com", "wrong-password", "en", "The email or password is incorrect.")]
    [InlineData("nobody@example.com", "password123", "en", "The email or password is incorrect.")]
    [InlineData("ana@example.com", "wrong-password", "ro", "Adresa de email sau parola este incorectă.")]
    public async Task Login_ReturnsBadRequestWithInvalidCredentials_WhenTheCredentialsAreWrong(
        string email,
        string password,
        string language,
        string expectedMessage)
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
        await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("ana@example.com", "password123", "Ana", null, WeightUnit.Kilograms));

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(new ErrorResponse(ErrorCodes.InvalidCredentials, expectedMessage), error);
    }

    [Theory]
    [InlineData(0, 11, "Email")]
    [InlineData(101, 11, "Email")]
    [InlineData(15, 0, "Password")]
    [InlineData(15, 129, "Password")]
    public async Task Login_ReturnsInvalidRequest_WhenAFieldIsEmptyOrTooLong(int emailLength, int passwordLength, string expectedProperty)
    {
        // Arrange
        var client = _factory.CreateClient();
        var request = new LoginRequest(new string('e', emailLength), new string('p', passwordLength));

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login", request);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ErrorCodes.InvalidRequest, error?.Code);
        Assert.Equal(expectedProperty, Assert.Single(error!.Errors!).Property);
    }
}
