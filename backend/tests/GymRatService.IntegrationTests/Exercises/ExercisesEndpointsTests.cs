using GymRatService.Common.Enums;
using System.Net;
using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Errors;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;

namespace GymRatService.IntegrationTests.Exercises;

public sealed class ExercisesEndpointsTests : IDisposable
{
    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task CustomExercise_IsPrivate_AndArchiveRetainsOwnerAccess()
    {
        await _factory.SeedAsync(_ => { });
        using var owner = _factory.CreateBearerClient(await _factory.RegisterAndLoginAsync(
            new RegisterRequest("owner@example.com", "password123", "Ana", null, WeightUnit.Kilograms)));
        using var other = _factory.CreateBearerClient(await _factory.RegisterAndLoginAsync(
            new RegisterRequest("other@example.com", "password123", "Dan", null, WeightUnit.Kilograms)));
        var request = new { name = " Single-arm cable row ", mainMuscle = "Back", equipment = "Cable", note = "Use the low pulley", youtubeLink = "https://youtu.be/dQw4w9WgXcQ" };

        var invalidVideo = await owner.PostAsJsonAsync("/api/exercises", request with { youtubeLink = "https://www.youtube.com.example.com/watch?v=dQw4w9WgXcQ" });
        Assert.Equal(HttpStatusCode.BadRequest, invalidVideo.StatusCode);
        Assert.Equal("YoutubeLink", Assert.Single((await invalidVideo.Content.ReadFromJsonAsync<ErrorResponse>())!.Errors!).Property);
        var created = await owner.PostAsJsonAsync("/api/exercises", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var exercise = (await created.Content.ReadFromJsonAsync<ExerciseDto>())!;
        var url = $"/api/exercises/{exercise.Id}";
        Assert.Equal("Single-arm cable row", exercise.Name);
        Assert.Equal("Use the low pulley", exercise.Note);
        Assert.Equal(request.youtubeLink, exercise.YoutubeLink);
        Assert.True(exercise.IsCustom);

        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/exercises", request with { name = "single-arm CABLE row" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await other.PostAsJsonAsync("/api/exercises", request)).StatusCode);
        Assert.Equal(exercise.Id, Assert.Single((await owner.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises"))!.Items).Id);
        Assert.DoesNotContain((await other.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?includeArchived=true"))!.Items, item => item.Id == exercise.Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await other.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await other.GetAsync($"{url}/progress")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await other.PatchAsJsonAsync(url, request)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await other.DeleteAsync(url)).StatusCode);

        var edited = await owner.PatchAsJsonAsync(url, request with { name = "Low cable row" });
        Assert.Equal("Low cable row", (await edited.Content.ReadFromJsonAsync<ExerciseDto>())!.Name);
        var workoutRequest = new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(exercise.Id, 3)]);
        var otherWorkoutId = await CreateWorkoutAsync(other);
        Assert.Equal(HttpStatusCode.BadRequest, (await other.PutAsJsonAsync($"/api/workouts/{otherWorkoutId}/exercises", workoutRequest)).StatusCode);
        var otherSession = await StartSessionAsync(other, otherWorkoutId);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveSetsAsync(other, otherSession, exercise.Id)).StatusCode);

        var ownerWorkoutId = await CreateWorkoutAsync(owner);
        var ownerWorkoutUrl = $"/api/workouts/{ownerWorkoutId}/exercises";
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutAsJsonAsync(ownerWorkoutUrl, workoutRequest)).StatusCode);
        var session = await StartSessionAsync(owner, ownerWorkoutId);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync(url)).StatusCode);
        Assert.Empty((await owner.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises"))!.Items);
        Assert.True((await owner.GetFromJsonAsync<ExerciseDto>(url))!.IsArchived);
        var archivedDuplicate = await owner.PostAsJsonAsync("/api/exercises", request with { name = "LOW cable row" });
        Assert.Equal(HttpStatusCode.BadRequest, archivedDuplicate.StatusCode);
        var archivedError = (await archivedDuplicate.Content.ReadFromJsonAsync<ErrorResponse>())!;
        Assert.Equal(ErrorCodes.ArchivedCustomExerciseName, archivedError.Code);
        Assert.Equal(exercise.Id, archivedError.ExerciseId);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutAsJsonAsync(ownerWorkoutUrl, workoutRequest)).StatusCode);
        var newWorkoutId = await CreateWorkoutAsync(owner);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync($"/api/workouts/{newWorkoutId}/exercises", workoutRequest)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SaveSetsAsync(owner, session, exercise.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/sessions/{session}/finish", null)).StatusCode);
        var point = Assert.Single((await owner.GetFromJsonAsync<ExerciseProgressResponseDto>($"{url}/progress"))!.Points);
        Assert.Equal(25m, point.BestSet.WeightKg);
        Assert.Equal(exercise.Id, Assert.Single((await owner.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?includeArchived=true"))!.Items).Id);

        Assert.Equal(HttpStatusCode.BadRequest, (await other.PostAsync($"{url}/restore", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"{url}/restore", null)).StatusCode);
        Assert.False((await owner.GetFromJsonAsync<ExerciseDto>(url))!.IsArchived);
        Assert.Equal(exercise.Id, Assert.Single((await owner.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises"))!.Items).Id);
        Assert.Equal(25m, Assert.Single((await owner.GetFromJsonAsync<ExerciseProgressResponseDto>($"{url}/progress"))!.Points).BestSet.WeightKg);
        var activeDuplicate = await owner.PostAsJsonAsync("/api/exercises", request with { name = "LOW cable row" });
        Assert.Equal(ErrorCodes.DuplicateCustomExerciseName, (await activeDuplicate.Content.ReadFromJsonAsync<ErrorResponse>())!.Code);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"{url}/restore", null)).StatusCode);
    }

    [Fact]
    public async Task CreateCustomExercise_RefusesTheThreeHundredAndFirst_AndStillRestoresAnArchivedOne()
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        using var client = _factory.CreateBearerClient(await _factory.RegisterAndLoginAsync(
            new RegisterRequest("limit@example.com", "password123", "Ana", null, WeightUnit.Kilograms)));
        Guid firstId = Guid.Empty;
        for (var index = 0; index < 300; index++)
        {
            var created = await client.PostAsJsonAsync("/api/exercises", new { name = $"Custom {index}", mainMuscle = "Back", equipment = "Cable" });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            if (index == 0)
            {
                firstId = (await created.Content.ReadFromJsonAsync<ExerciseDto>())!.Id;
            }
        }

        // Act
        var refused = await client.PostAsJsonAsync("/api/exercises", new { name = "One too many", mainMuscle = "Back", equipment = "Cable" });
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/exercises/{firstId}")).StatusCode);
        var refusedWhileArchived = await client.PostAsJsonAsync("/api/exercises", new { name = "One too many", mainMuscle = "Back", equipment = "Cable" });
        var restored = await client.PostAsync($"/api/exercises/{firstId}/restore", null);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(ErrorCodes.CustomExerciseLimitReached, (await refused.Content.ReadFromJsonAsync<ErrorResponse>())!.Code);
        Assert.Equal(HttpStatusCode.BadRequest, refusedWhileArchived.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, restored.StatusCode);
    }

    [Fact]
    public async Task UpdateCustomExercise_OffersTheArchivedExercise_WhenTheNewNameBelongsToIt()
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        using var owner = _factory.CreateBearerClient(await _factory.RegisterAndLoginAsync(
            new RegisterRequest("rename@example.com", "password123", "Ana", null, WeightUnit.Kilograms)));
        var archived = (await (await owner.PostAsJsonAsync("/api/exercises", new { name = "Old row", mainMuscle = "Back", equipment = "Cable" })).Content.ReadFromJsonAsync<ExerciseDto>())!;
        var active = (await (await owner.PostAsJsonAsync("/api/exercises", new { name = "New row", mainMuscle = "Back", equipment = "Cable" })).Content.ReadFromJsonAsync<ExerciseDto>())!;
        await owner.DeleteAsync($"/api/exercises/{archived.Id}");

        // Act
        var response = await owner.PatchAsJsonAsync($"/api/exercises/{active.Id}", new { name = "old ROW", mainMuscle = "Back", equipment = "Cable" });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = (await response.Content.ReadFromJsonAsync<ErrorResponse>())!;
        Assert.Equal(ErrorCodes.ArchivedCustomExerciseName, error.Code);
        Assert.Equal(archived.Id, error.ExerciseId);
    }

    private static async Task<Guid> CreateWorkoutAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/workouts", new CreateWorkoutRequest("Pull"));
        return (await response.Content.ReadFromJsonAsync<CreateWorkoutResponse>())!.Id;
    }

    private static async Task<Guid> StartSessionAsync(HttpClient client, Guid workoutId)
    {
        var response = await client.PostAsJsonAsync("/api/sessions", new StartSessionRequest(workoutId));
        return (await response.Content.ReadFromJsonAsync<StartSessionResponse>())!.Id;
    }

    private static Task<HttpResponseMessage> SaveSetsAsync(HttpClient client, Guid sessionId, Guid exerciseId) =>
        client.PutAsJsonAsync($"/api/sessions/{sessionId}/exercises/{exerciseId}/sets",
            new SaveExerciseSetsRequest([new SessionSetRequest(10, 25m)]));

    [Fact]
    public async Task GetExercises_ReturnsUnauthorized_WhenTheCallerIsNotAuthenticated()
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateClient();

        // Act
        var response = await client.GetAsync("/api/exercises");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetExercises_ReturnsEveryExerciseOrderedByName()
    {
        // Arrange
        await _factory.SeedAsync(context => context.Exercises.AddRange(
            new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs, Equipment = Equipment.Barbell },
            new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Difficulty = Difficulty.Intermediate }));
        var client = _factory.CreateAuthenticatedClient();

        // Act
        var response = await client.GetAsync("/api/exercises");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PagedResult<ExerciseDto>>();
        Assert.NotNull(page);
        Assert.Equal(new[] { 1, 20, 2 }, new[] { page.Page, page.PageSize, page.TotalCount });
        Assert.Collection(
            page.Items,
            first =>
            {
                Assert.Equal("Bench Press", first.Name);
                Assert.Equal(MuscleGroup.Chest, first.MainMuscle);
                Assert.Equal(Difficulty.Intermediate, first.Difficulty);
            },
            second =>
            {
                Assert.Equal("Squat", second.Name);
                Assert.Equal(MuscleGroup.Legs, second.MainMuscle);
                Assert.Equal(Equipment.Barbell, second.Equipment);
            });
    }

    [Theory]
    [InlineData("?search.term=PRESS", new[] { "Bench Press", "Shoulder Press" })]
    [InlineData("?search.term=glutes", new[] { "Squat" })]
    [InlineData("?search.term=legs", new[] { "Squat" })]
    [InlineData("?muscle=chest", new[] { "Bench Press" })]
    [InlineData("?muscle=Shoulders&search.term=press", new[] { "Shoulder Press" })]
    [InlineData("?muscle=Legs&search.term=press", new string[0])]
    [InlineData("?search.term=%20&muscle=", new[] { "Bench Press", "Shoulder Press", "Squat" })]
    [InlineData("?sort.direction=descending", new[] { "Squat", "Shoulder Press", "Bench Press" })]
    [InlineData("?sort.by=mainMuscle", new[] { "Bench Press", "Squat", "Shoulder Press" })]
    [InlineData("?sort.by=mainMuscle&sort.direction=descending", new[] { "Shoulder Press", "Squat", "Bench Press" })]
    [InlineData("?pagination.pageSize=2", new[] { "Bench Press", "Shoulder Press" })]
    [InlineData("?pagination.page=2&pagination.pageSize=2", new[] { "Squat" })]
    [InlineData("?pagination.page=3&pagination.pageSize=2", new string[0])]
    public async Task GetExercises_FiltersByNameMuscleAndSubMuscle(string query, string[] expectedNames)
    {
        // Arrange
        await _factory.SeedAsync(context => context.Exercises.AddRange(
            new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs, SecondaryMuscles = [new ExerciseSecondaryMuscle { Muscle = Muscle.Glutes }] },
            new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest },
            new ExerciseCard { Name = "Shoulder Press", MainMuscle = MuscleGroup.Shoulders }));
        var client = _factory.CreateAuthenticatedClient();

        // Act
        var response = await client.GetAsync($"/api/exercises{query}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PagedResult<ExerciseDto>>();
        Assert.Equal(expectedNames, page!.Items.Select(exercise => exercise.Name));
    }

    [Theory]
    [InlineData("?muscle=Glutes", new[] { "Squat" })]
    [InlineData("?muscle=glutes", new[] { "Squat" })]
    [InlineData("?muscle=Calves", new[] { "Squat" })]
    [InlineData("?muscle=abs", new[] { "Plank" })]
    [InlineData("?muscle=Chest", new[] { "Bench Press" })]
    [InlineData("?muscle=Quadriceps%2CGlutes", new string[0])]
    public async Task GetExercises_FiltersBySecondaryMuscleNamesAndShortForms(string query, string[] expectedNames)
    {
        // Arrange
        await _factory.SeedAsync(context => context.Exercises.AddRange(
            new ExerciseCard
            {
                Name = "Squat",
                MainMuscle = MuscleGroup.Legs,
                SecondaryMuscles = [new ExerciseSecondaryMuscle { Muscle = Muscle.Glutes }, new ExerciseSecondaryMuscle { Muscle = Muscle.Calves }],
            },
            new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest },
            new ExerciseCard { Name = "Plank", MainMuscle = MuscleGroup.Core }));
        var client = _factory.CreateAuthenticatedClient();

        // Act
        var page = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>($"/api/exercises{query}");

        // Assert
        Assert.Equal(expectedNames, page!.Items.Select(exercise => exercise.Name));
    }

    [Theory]
    [InlineData("?search.term=pull%20up", new[] { "Pull-ups", "Assisted Pull-ups" })]
    [InlineData("?search.term=pullups", new[] { "Pull-ups", "Assisted Pull-ups" })]
    [InlineData("?search.term=triceps", new[] { "Triceps Kickbacks", "Close-Grip Bench Press", "Bench Press" })]
    [InlineData("?search.term=db%20press&sort.by=name", new[] { "Flat Dumbbell Press" })]
    [InlineData("?search.term=pull%20up&sort.direction=descending", new[] { "Pull-ups", "Assisted Pull-ups" })]
    [InlineData("?search.term=press&pagination.pageSize=1&pagination.page=2", new[] { "Close-Grip Bench Press" })]
    [InlineData("?search.term=quads", new[] { "Squat" })]
    [InlineData("?search.term=roman&equipment=Dumbbells", new string[0])]
    [InlineData("?search.term=(((", new string[0])]
    public async Task GetExercises_RanksSearchResultsByRelevance(string query, string[] expectedNames)
    {
        // Arrange
        await _factory.SeedAsync(context => context.Exercises.AddRange(
            new ExerciseCard { Name = "Assisted Pull-ups", MainMuscle = MuscleGroup.Back, Equipment = Equipment.Machine },
            new ExerciseCard { Name = "Pull-ups", MainMuscle = MuscleGroup.Back, Equipment = Equipment.Bodyweight },
            new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, SecondaryMuscles = [new ExerciseSecondaryMuscle { Muscle = Muscle.Triceps }] },
            new ExerciseCard { Name = "Close-Grip Bench Press", MainMuscle = MuscleGroup.Triceps },
            new ExerciseCard { Name = "Triceps Kickbacks", MainMuscle = MuscleGroup.Triceps },
            new ExerciseCard
            {
                Name = "Squat",
                MainMuscle = MuscleGroup.Legs,
                SecondaryMuscles = [new ExerciseSecondaryMuscle { Muscle = Muscle.Quadriceps }],
            },
            new ExerciseCard
            {
                Name = "Flat Dumbbell Press",
                MainMuscle = MuscleGroup.Chest,
                Equipment = Equipment.Dumbbells,
                Translations = [new ExerciseTranslation { Culture = "en", Name = "Flat Dumbbell Press", Setup = "s", Execution = "e" }],
            }));
        var client = _factory.CreateAuthenticatedClient();

        // Act
        var page = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>($"/api/exercises{query}");

        // Assert
        Assert.Equal(expectedNames, page!.Items.Select(exercise => exercise.Name).Take(expectedNames.Length));
    }

    [Fact]
    public async Task GetExercises_FindsAnExerciseBySearchTermsStoredWithItsTranslation()
    {
        // Arrange
        await _factory.SeedAsync(context => context.Exercises.Add(new ExerciseCard
        {
            Name = "Overhead Press",
            MainMuscle = MuscleGroup.Shoulders,
            Translations = [new ExerciseTranslation { Culture = "en", Name = "Overhead Press", Setup = "s", Execution = "e", SearchTerms = "military press ohp" }],
        }));
        var client = _factory.CreateAuthenticatedClient();

        // Act
        var page = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?search.term=military%20press");

        // Assert
        Assert.Equal("Overhead Press", Assert.Single(page!.Items).Name);
        Assert.Equal(1, page.TotalCount);
    }

    [Fact]
    public async Task GetExercises_ReturnsThePageTogetherWithTheTotalNumberOfMatches()
    {
        // Arrange
        await _factory.SeedAsync(context => context.Exercises.AddRange(
            new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs },
            new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest },
            new ExerciseCard { Name = "Shoulder Press", MainMuscle = MuscleGroup.Shoulders }));
        var client = _factory.CreateAuthenticatedClient();

        // Act
        var page = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>(
            "/api/exercises?search.term=press&pagination.page=2&pagination.pageSize=1");

        // Assert
        Assert.NotNull(page);
        Assert.Equal("Shoulder Press", Assert.Single(page.Items).Name);
        Assert.Equal(2, page.Page);
        Assert.Equal(1, page.PageSize);
        Assert.Equal(2, page.TotalCount);
    }

    [Theory]
    [InlineData("?pagination.page=0", "Pagination.Page")]
    [InlineData("?pagination.pageSize=101", "Pagination.PageSize")]
    [InlineData("?search.term=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "Search.Term")]
    [InlineData("?muscle=mmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmm", "Muscle")]
    public async Task GetExercises_ReturnsBadRequestWithValidationErrors_WhenTheFilterIsNotValid(string query, string expectedProperty)
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateAuthenticatedClient();

        // Act
        var response = await client.GetAsync($"/api/exercises{query}");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ErrorCodes.InvalidRequest, error?.Code);
        Assert.Equal(expectedProperty, Assert.Single(error!.Errors!).Property);
    }

    [Fact]
    public async Task GetExercise_ReturnsTheExercise_WhenItExists()
    {
        // Arrange
        var deadlift = new ExerciseCard { Name = "Deadlift", MainMuscle = MuscleGroup.Back, SecondaryMuscles = [new ExerciseSecondaryMuscle { Muscle = Muscle.Hamstrings }], MovementPattern = MovementPattern.Hinge };
        await _factory.SeedAsync(context => context.Exercises.Add(deadlift));
        var client = _factory.CreateAuthenticatedClient();

        // Act
        var response = await client.GetAsync($"/api/exercises/{deadlift.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var exercise = await response.Content.ReadFromJsonAsync<ExerciseDto>();
        Assert.NotNull(exercise);
        Assert.Equal(deadlift.Id, exercise.Id);
        Assert.Equal("Deadlift", exercise.Name);
        Assert.Equal(MuscleGroup.Back, exercise.MainMuscle);
        Assert.Equal([Muscle.Hamstrings], exercise.SecondaryMuscles);
        Assert.Equal(MovementPattern.Hinge, exercise.MovementPattern);
        Assert.Null(exercise.Setup);
    }

    [Theory]
    [InlineData("en", "Deadlift", "Pull the bar from the floor.", "Set up over the bar.", "Stand up with the bar.")]
    [InlineData("ro", "Îndreptări", "Ridică bara de pe podea.", "Așază-te deasupra barei.", "Ridică-te cu bara.")]
    [InlineData("fr", "Deadlift", "Pull the bar from the floor.", "Set up over the bar.", "Stand up with the bar.")]
    public async Task GetExercise_ReturnsTheTranslationForTheRequestedCultureOrEnglish(
        string language,
        string expectedName,
        string expectedDescription,
        string expectedSetup,
        string expectedExecution)
    {
        // Arrange
        var deadlift = new ExerciseCard
        {
            Name = "Deadlift",
            MainMuscle = MuscleGroup.Back,
            Translations =
            [
                new ExerciseTranslation { Culture = "en", Name = "Deadlift", Description = "Pull the bar from the floor.", Setup = "Set up over the bar.", Execution = "Stand up with the bar." },
                new ExerciseTranslation { Culture = "ro", Name = "Îndreptări", Description = "Ridică bara de pe podea.", Setup = "Așază-te deasupra barei.", Execution = "Ridică-te cu bara." },
            ],
        };
        await _factory.SeedAsync(context => context.Exercises.Add(deadlift));
        var client = _factory.CreateAuthenticatedClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);

        // Act
        var exercise = await client.GetFromJsonAsync<ExerciseDto>($"/api/exercises/{deadlift.Id}");

        // Assert
        Assert.NotNull(exercise);
        Assert.Equal(expectedName, exercise.Name);
        Assert.Equal(expectedDescription, exercise.Description);
        Assert.Equal(expectedSetup, exercise.Setup);
        Assert.Equal(expectedExecution, exercise.Execution);
    }

    [Theory]
    [InlineData("?equipment=Barbell", new[] { "Bench Press", "Squat" })]
    [InlineData("?equipment=cable", new[] { "Cable Fly" })]
    [InlineData("?pattern=Isolation", new[] { "Cable Fly" })]
    [InlineData("?pattern=push&equipment=barbell", new[] { "Bench Press" })]
    [InlineData("?muscle=Triceps", new string[0])]
    [InlineData("?muscle=NotAMuscle", new string[0])]
    [InlineData("?muscle=1", new string[0])]
    [InlineData("?muscle=Chest,Legs", new string[0])]
    [InlineData("?search.term=front%20delt", new[] { "Bench Press" })]
    [InlineData("?search.term=chest", new[] { "Bench Press", "Cable Fly" })]
    public async Task GetExercises_FiltersByEquipmentPatternAndMuscleNames(string query, string[] expectedNames)
    {
        // Arrange
        await _factory.SeedAsync(context => context.Exercises.AddRange(
            new ExerciseCard
            {
                Name = "Bench Press",
                MainMuscle = MuscleGroup.Chest,
                Equipment = Equipment.Barbell,
                MovementPattern = MovementPattern.Push,
                SecondaryMuscles = [new ExerciseSecondaryMuscle { Muscle = Muscle.FrontDeltoids }],
            },
            new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs, Equipment = Equipment.Barbell, MovementPattern = MovementPattern.Squat },
            new ExerciseCard { Name = "Cable Fly", MainMuscle = MuscleGroup.Chest, Equipment = Equipment.Cable, MovementPattern = MovementPattern.Isolation }));
        var client = _factory.CreateAuthenticatedClient();

        // Act
        var page = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>($"/api/exercises{query}");

        // Assert
        Assert.Equal(expectedNames, page!.Items.Select(exercise => exercise.Name));
    }

    [Theory]
    [InlineData("?equipment=Spaceship")]
    [InlineData("?pattern=Teleport")]
    [InlineData("?equipment=99")]
    public async Task GetExercises_ReturnsBadRequestWithTheFilterNamed_WhenTheEquipmentOrPatternIsNotKnown(string query)
    {
        // Arrange
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateAuthenticatedClient();

        // Act
        var response = await client.GetAsync($"/api/exercises{query}");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains(query.Split('=')[0].TrimStart('?'), body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetExercises_SearchesAndSortsByTheTranslatedNameOfTheRequestedCulture()
    {
        // Arrange
        await _factory.SeedAsync(context => context.Exercises.AddRange(
            new ExerciseCard
            {
                Name = "Squat",
                MainMuscle = MuscleGroup.Legs,
                Translations =
                [
                    new ExerciseTranslation { Culture = "en", Name = "Squat", Setup = "s", Execution = "e" },
                    new ExerciseTranslation { Culture = "ro", Name = "Genuflexiuni", Setup = "s", Execution = "e" },
                ],
            },
            new ExerciseCard
            {
                Name = "Bench Press",
                MainMuscle = MuscleGroup.Chest,
                Translations =
                [
                    new ExerciseTranslation { Culture = "en", Name = "Bench Press", Setup = "s", Execution = "e" },
                    new ExerciseTranslation { Culture = "ro", Name = "Impins la piept", Setup = "s", Execution = "e" },
                ],
            }));
        var client = _factory.CreateAuthenticatedClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ro");

        // Act
        var sorted = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises");
        var found = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?search.term=genuflex");

        // Assert
        Assert.Equal(["Genuflexiuni", "Impins la piept"], sorted!.Items.Select(exercise => exercise.Name));
        Assert.Equal(["Genuflexiuni"], found!.Items.Select(exercise => exercise.Name));
    }

    [Fact]
    public async Task GetExercise_FallsBackToEnglishForTheFieldsMissingFromTheTranslation()
    {
        // Arrange
        var squat = new ExerciseCard
        {
            Name = "Squat",
            MainMuscle = MuscleGroup.Legs,
            Translations =
            [
                new ExerciseTranslation { Culture = "en", Name = "Squat", Description = "Sit down and stand up.", Setup = "s", Execution = "e" },
                new ExerciseTranslation { Culture = "ro", Name = "Genuflexiuni", Setup = "s-ro", Execution = "e-ro" },
            ],
        };
        await _factory.SeedAsync(context => context.Exercises.Add(squat));
        var client = _factory.CreateAuthenticatedClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ro");

        // Act
        var exercise = await client.GetFromJsonAsync<ExerciseDto>($"/api/exercises/{squat.Id}");

        // Assert
        Assert.Equal("Genuflexiuni", exercise!.Name);
        Assert.Equal("Sit down and stand up.", exercise.Description);
        Assert.Equal("s-ro", exercise.Setup);
    }

    [Theory]
    [InlineData("en", "Exercise {0} does not exist.")]
    [InlineData("ro", "Exercițiul {0} nu există.")]
    public async Task GetExercise_ReturnsBadRequestWithALocalizedError_WhenItDoesNotExist(
        string language,
        string expectedMessageFormat)
    {
        // Arrange
        var missingId = Guid.CreateVersion7();
        await _factory.SeedAsync(_ => { });
        var client = _factory.CreateAuthenticatedClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);

        // Act
        var response = await client.GetAsync($"/api/exercises/{missingId}");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(
            new ErrorResponse(ErrorCodes.ExerciseNotFound, string.Format(expectedMessageFormat, missingId)),
            error);
    }

    [Theory]
    [InlineData("?sort.by=Difficulty", new[] { "Plank", "Squat", "Bench Press", "Deadlift", "Custom" })]
    [InlineData("?sort.by=Difficulty&sort.direction=descending", new[] { "Deadlift", "Bench Press", "Plank", "Squat", "Custom" })]
    public async Task GetExercises_SortsByDifficultyFromEasiestToHardestWithNoLevelLast(string query, string[] expectedNames)
    {
        // Arrange
        await _factory.SeedAsync(context => context.Exercises.AddRange(
            new ExerciseCard { Name = "Deadlift", MainMuscle = MuscleGroup.Back, Difficulty = Difficulty.Advanced },
            new ExerciseCard { Name = "Plank", MainMuscle = MuscleGroup.Core, Difficulty = Difficulty.Beginner },
            new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Difficulty = Difficulty.Intermediate },
            new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs, Difficulty = Difficulty.Beginner }));
        var client = _factory.CreateBearerClient(await _factory.RegisterAndLoginAsync(
            new RegisterRequest("sorter@example.com", "password123", "Ana", null, WeightUnit.Kilograms)));
        await client.PostAsJsonAsync("/api/exercises", new { name = "Custom", mainMuscle = "Legs", equipment = "Cable" });

        // Act
        var page = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>($"/api/exercises{query}");

        // Assert
        Assert.Equal(expectedNames, page!.Items.Select(exercise => exercise.Name));
    }
}
