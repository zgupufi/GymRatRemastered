using System.Net.Http.Json;
using GymRatService.Common.DTOs.Auth;
using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.Enums;
using GymRatService.Common.Filtering;

namespace GymRatService.IntegrationTests.Database;

[Trait("Category", "Postgres")]
[Collection("Postgres")]
public sealed class ExerciseSearchCatalogTests : IDisposable
{
    private static readonly string[] None = [];

    private readonly GymRatApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private static readonly SearchCase[] Cases =
    [
        new("pull up", Start: ["Pull-ups", "Assisted Pull-ups"]),
        new("pullup", Start: ["Pull-ups", "Assisted Pull-ups"]),
        new("pullups", Start: ["Pull-ups", "Assisted Pull-ups"]),
        new("pull ups", Start: ["Pull-ups", "Assisted Pull-ups"]),
        new("pull-up", Start: ["Pull-ups", "Assisted Pull-ups"]),
        new("push up", Start: ["Push-ups", "Diamond Push-ups"]),
        new("pushups", Start: ["Push-ups", "Diamond Push-ups"]),
        new("chin up", Only: ["Chin-ups"]),
        new("chinups", Only: ["Chin-ups"]),
        new("sit up", Contains: ["Decline Sit-ups"]),
        new("step up", Contains: ["Step-ups"]),
        new("barbell squat", Contains: ["Squats", "Front Squats"]),
        new("back squat", Only: ["Squats"]),
        new("db press", Contains: ["Flat Dumbbell Press", "Incline Dumbbell Press", "Decline Dumbbell Press", "Dumbbell Shoulder Press"]),
        new("dumbell press", Contains: ["Flat Dumbbell Press", "Incline Dumbbell Press", "Decline Dumbbell Press", "Dumbbell Shoulder Press"]),
        new("db bench", Contains: ["Flat Dumbbell Press", "Incline Dumbbell Press", "Decline Dumbbell Press"]),
        new("dumbbell bench press", Contains: ["Flat Dumbbell Press", "Incline Dumbbell Press", "Decline Dumbbell Press"]),
        new("barbell bench press", Contains: ["Bench Press"]),
        new("flat bench", Contains: ["Bench Press"]),
        new("bench press", Start: ["Bench Press"]),
        new("military press", Only: ["Overhead Press"]),
        new("ohp", Only: ["Overhead Press"]),
        new("shoulder press", Contains: ["Shoulder Press Machine", "Dumbbell Shoulder Press", "Seated Barbell Shoulder Press", "Overhead Press"]),
        new("rdl", Contains: ["Romanian Deadlift (RDL)", "Dumbbell RDL", "Single-Leg Romanian Deadlift"]),
        new("stiff leg deadlift", Contains: ["Romanian Deadlift (RDL)", "Dumbbell RDL"]),
        new("seated row", Contains: ["Seated Cable Row", "Seated Machine Row"]),
        new("t bar row", Only: ["T-Bar Row"]),
        new("db row", Contains: ["One-Arm Dumbbell Row", "Bent-Over Dumbbell Row", "Chest-Supported Dumbbell Row"]),
        new("one arm row", Contains: ["One-Arm Dumbbell Row"]),
        new("single arm row", Contains: ["One-Arm Dumbbell Row"]),
        new("lat pull down", Contains: ["Lat Pulldown (Wide Grip)", "Lat Pulldown (Close Grip)", "Lat Pulldown (Reverse Grip)", "Single-Arm Lat Pulldown"]),
        new("pull down", Contains: ["Lat Pulldown (Wide Grip)", "Lat Pulldown (Close Grip)", "Lat Pulldown (Reverse Grip)", "Single-Arm Lat Pulldown"]),
        new("lats", Contains: ["Pull-ups", "Lat Pulldown (Wide Grip)"], Excludes: ["Lateral Raises", "Cable Lateral Raises", "Machine Lateral Raises"]),
        new("quads", Contains: ["Squats", "Leg Press", "Leg Extensions", "Front Squats"]),
        new("abs", Contains: ["Crunches"]),
        new("rear delts", Contains: ["Rear Delt Flyes", "Cable Rear Delt Flyes", "Barbell Rows"]),
        new("side raise", Contains: ["Lateral Raises", "Machine Lateral Raises", "Cable Lateral Raises"]),
        new("lat raise", Contains: ["Lateral Raises", "Machine Lateral Raises", "Cable Lateral Raises"]),
        new("facepull", Contains: ["Face Pulls"]),
        new("tricep extension", Contains: ["Triceps Extension Machine", "Overhead Cable Triceps Extension", "Overhead Dumbbell Triceps Extension"]),
        new("skull crusher", Contains: ["Dumbbell Skullcrushers", "EZ Bar Skullcrushers"]),
        new("tricep kickback", Contains: ["Triceps Kickbacks", "Cable Triceps Kickbacks"]),
        new("close grip bench", Contains: ["Close-Grip Bench Press"]),
        new("biceps curl", Contains: ["Barbell Bicep Curl"]),
        new("bicep curl", Contains: ["Barbell Bicep Curl"]),
        new("db curl", Contains: ["Alternating Dumbbell Curls", "Hammer Curls"]),
        new("ez curl", Contains: ["EZ Bar Curls", "EZ Bar Preacher Curls"]),
        new("incline curl", Contains: ["Incline Dumbbell Curls"]),
        new("hamstring curl", Contains: ["Lying Leg Curls", "Seated Leg Curls", "Nordic Hamstring Curls"]),
        new("chest fly", Contains: ["Pec Deck / Butterfly", "Flat Dumbbell Flyes", "Cable Crossovers"]),
        new("pec fly", Contains: ["Pec Deck / Butterfly"]),
        new("machine chest press", Contains: ["Chest Press Machine", "Incline Chest Press Machine"]),
        new("hyperextension", Only: ["Back Extensions"]),
        new("kettlebell swing", Only: None),
        new("trap bar deadlift", Only: None),
        new("farmers walk", Only: None),
    ];

    [PostgresFact]
    public async Task Search_FindsWhatLiftersTypeInTheRealCatalog()
    {
        // Arrange
        var client = await CreateClientAsync();
        var failures = new List<string>();

        foreach (var searchCase in Cases)
        {
            // Act
            var names = await SearchAsync(client, searchCase.Typed);

            // Assert
            if (searchCase.Start is { } start && !names.Take(start.Length).SequenceEqual(start))
            {
                failures.Add($"{searchCase.Typed}: starts with {string.Join(", ", names.Take(start.Length))}");
            }

            if (searchCase.Only is { } only && !names.Order().SequenceEqual(only.Order()))
            {
                failures.Add($"{searchCase.Typed}: returned {string.Join(", ", names)}");
            }

            foreach (var missing in (searchCase.Contains ?? None).Except(names))
            {
                failures.Add($"{searchCase.Typed}: missing {missing}");
            }

            foreach (var unexpected in (searchCase.Excludes ?? None).Intersect(names))
            {
                failures.Add($"{searchCase.Typed}: unexpected {unexpected}");
            }
        }

        Assert.Empty(failures);
    }

    [PostgresFact]
    public async Task Search_PutsTricepsExercisesFirstAndKeepsKickbacksOutOfBack()
    {
        // Arrange
        var client = await CreateClientAsync();

        // Act
        var triceps = await SearchExercisesAsync(client, "triceps");
        var back = await SearchAsync(client, "back");
        var bodyweight = await SearchExercisesAsync(client, "bodyweight");

        // Assert
        var mainTriceps = triceps.Count(exercise => exercise.MainMuscle == MuscleGroup.Triceps);
        Assert.All(triceps.Take(mainTriceps), exercise => Assert.Equal(MuscleGroup.Triceps, exercise.MainMuscle));
        Assert.True(mainTriceps >= 15);
        Assert.DoesNotContain("Triceps Kickbacks", back);
        Assert.DoesNotContain("Cable Kickbacks", back);
        Assert.All(bodyweight.Where(exercise => exercise.Equipment == Equipment.Bodyweight), exercise => Assert.NotNull(exercise.Name));
        Assert.True(bodyweight.Count(exercise => exercise.Equipment == Equipment.Bodyweight) >= 15);
    }

    [PostgresFact]
    public async Task Muscle_AcceptsSecondaryMuscleNamesAndShortForms()
    {
        // Arrange
        var client = await CreateClientAsync();

        // Act
        var glutes = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?muscle=Glutes&pagination.pageSize=100");
        var calves = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?muscle=calves&pagination.pageSize=100");
        var abs = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>("/api/exercises?muscle=abs&pagination.pageSize=100");

        // Assert
        Assert.Contains(glutes!.Items, exercise => exercise.Name == "Squats");
        Assert.Contains(calves!.Items, exercise => exercise.Name == "Leg Press");
        Assert.All(abs!.Items, exercise => Assert.Equal(MuscleGroup.Core, exercise.MainMuscle));
        Assert.NotEmpty(abs.Items);
    }

    private static async Task<List<string>> SearchAsync(HttpClient client, string typed) =>
        (await SearchExercisesAsync(client, typed)).Select(exercise => exercise.Name).ToList();

    private static async Task<List<ExerciseDto>> SearchExercisesAsync(HttpClient client, string typed)
    {
        var page = await client.GetFromJsonAsync<PagedResult<ExerciseDto>>(
            $"/api/exercises?search.term={Uri.EscapeDataString(typed)}&pagination.pageSize=100");

        return page!.Items.ToList();
    }

    private async Task<HttpClient> CreateClientAsync()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var accessToken = await _factory.RegisterAndLoginAsync(new RegisterRequest(email, "password123", "Ana", null, WeightUnit.Kilograms));

        return _factory.CreateBearerClient(accessToken);
    }

    private sealed record SearchCase(
        string Typed,
        string[]? Start = null,
        string[]? Only = null,
        string[]? Contains = null,
        string[]? Excludes = null);
}
