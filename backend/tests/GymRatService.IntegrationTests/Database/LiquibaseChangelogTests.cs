using System.Text.RegularExpressions;
using GymRatService.API.Health;
using GymRatService.Common.Enums;
using GymRatService.Repository;
using GymRatService.Repository.Entities;
using Microsoft.EntityFrameworkCore;

namespace GymRatService.IntegrationTests.Database;

public sealed partial class LiquibaseChangelogTests
{
    private const int CatalogSize = 89;

    private static readonly string ChangelogDirectory = Path.Combine(FindRepositoryRoot(), "database", "changelog");

    [Fact]
    public void MasterChangelog_IncludesEveryChangeFileInOrder()
    {
        // Act
        var master = File.ReadAllText(Path.Combine(ChangelogDirectory, "db.changelog-master.xml"));

        // Assert
        var included = IncludedFileRegex().Matches(master).Select(match => match.Groups[1].Value).ToList();
        var onDisk = Directory.GetFiles(Path.Combine(ChangelogDirectory, "changes"))
            .Select(path => $"changes/{Path.GetFileName(path)}")
            .Order()
            .ToList();
        Assert.Equal(onDisk, included);
    }

    [Fact]
    public void SchemaVersion_NamesTheNewestChangesetOfTheMasterChangelog()
    {
        // Arrange
        var master = File.ReadAllText(Path.Combine(ChangelogDirectory, "db.changelog-master.xml"));
        var lastFile = IncludedFileRegex().Matches(master).Select(match => match.Groups[1].Value).Last();
        var changes = File.ReadAllText(Path.Combine(ChangelogDirectory, lastFile));

        // Act
        var newest = ChangeSetIdRegex().Matches(changes).Select(match => match.Groups[1].Value).Last();

        // Assert
        Assert.Equal(SchemaVersion.NewestChangeset, newest);
    }

    [Fact]
    public void ExercisesSchema_DefinesEveryColumnOfTheExerciseEntity()
    {
        // Arrange
        var schema = File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "001-initial-schema.xml"))
            + File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "012-structured-exercise-catalog.xml"))
            + File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "015-custom-exercises.xml"));
        var options = new DbContextOptionsBuilder<GymRatDbContext>()
            .UseNpgsql("Host=localhost;Database=gymrat_model_check")
            .Options;
        using var context = new GymRatDbContext(options);
        var entityType = context.Model.FindEntityType(typeof(ExerciseCard))!;

        // Act
        var columns = entityType.GetProperties().Select(property => property.GetColumnName()).ToList();

        // Assert
        Assert.Equal("ExerciseCards", entityType.GetTableName());
        Assert.Equal(11, columns.Count);
        Assert.All(columns, column => Assert.Contains($"<column name=\"{column}\"", schema));
    }

    [Fact]
    public void UsersSchema_DefinesEveryColumnOfTheUserEntity()
    {
        // Arrange
        var schema = File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "003-users.xml"))
            + File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "018-training-level.xml"));
        var options = new DbContextOptionsBuilder<GymRatDbContext>()
            .UseNpgsql("Host=localhost;Database=gymrat_model_check")
            .Options;
        using var context = new GymRatDbContext(options);
        var entityType = context.Model.FindEntityType(typeof(User))!;

        // Act
        var columns = entityType.GetProperties().Select(property => property.GetColumnName()).ToList();

        // Assert
        Assert.Equal("Users", entityType.GetTableName());
        Assert.Equal(11, columns.Count);
        Assert.All(columns, column => Assert.Contains($"<column name=\"{column}\"", schema));
        Assert.Contains("indexName=\"IX_Users_Email\" unique=\"true\"", schema);
        Assert.Contains("CREATE OR REPLACE FUNCTION uuid_generate_v7()", schema);
        Assert.Contains("<column name=\"Id\" type=\"uuid\" defaultValueComputed=\"uuid_generate_v7()\">", schema);
        Assert.Contains("<addDefaultValue tableName=\"Exercises\" columnName=\"Id\" defaultValueComputed=\"uuid_generate_v7()\" />", schema);
    }

    [Fact]
    public void WorkoutsSchema_DefinesEveryColumnOfTheWorkoutEntities()
    {
        // Arrange
        var schema = File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "004-workouts.xml"))
            + File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "007-smart-training.xml"))
            + File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "019-target-effort-zone.xml"))
            + File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "024-learned-weight-steps.xml"));
        var options = new DbContextOptionsBuilder<GymRatDbContext>()
            .UseNpgsql("Host=localhost;Database=gymrat_model_check")
            .Options;
        using var context = new GymRatDbContext(options);
        var workout = context.Model.FindEntityType(typeof(Workout))!;
        var workoutExercise = context.Model.FindEntityType(typeof(WorkoutExercise))!;

        // Act
        var workoutColumns = workout.GetProperties().Select(property => property.GetColumnName()).ToList();
        var workoutExerciseColumns = workoutExercise.GetProperties().Select(property => property.GetColumnName()).ToList();

        // Assert
        Assert.Equal("Workouts", workout.GetTableName());
        Assert.Equal("WorkoutExercises", workoutExercise.GetTableName());
        Assert.Equal(4, workoutColumns.Count);
        Assert.Equal(11, workoutExerciseColumns.Count);
        Assert.All(workoutColumns.Concat(workoutExerciseColumns), column => Assert.Contains($"<column name=\"{column}\"", schema));
        Assert.Contains("<column name=\"Id\" type=\"uuid\" defaultValueComputed=\"uuid_generate_v7()\">", schema);
    }

    [Fact]
    public void WorkoutSessionsSchema_DefinesEveryColumnOfTheSessionEntities()
    {
        // Arrange
        var schema = File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "006-workout-sessions.xml"))
            + File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "007-smart-training.xml"))
            + File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "016-session-workout-name.xml"))
            + File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "017-session-readiness.xml"))
            + File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "020-session-rating.xml"))
            + File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "025-session-early-limit.xml"));
        var options = new DbContextOptionsBuilder<GymRatDbContext>()
            .UseNpgsql("Host=localhost;Database=gymrat_model_check")
            .Options;
        using var context = new GymRatDbContext(options);
        var session = context.Model.FindEntityType(typeof(WorkoutSession))!;
        var set = context.Model.FindEntityType(typeof(SessionSet))!;

        // Act
        var sessionColumns = session.GetProperties().Select(property => property.GetColumnName()).ToList();
        var setColumns = set.GetProperties().Select(property => property.GetColumnName()).ToList();

        // Assert
        Assert.Equal("WorkoutSessions", session.GetTableName());
        Assert.Equal("SessionSets", set.GetTableName());
        Assert.Equal(11, sessionColumns.Count);
        Assert.Equal(14, setColumns.Count);
        Assert.All(sessionColumns.Concat(setColumns), column => Assert.Contains($"<column name=\"{column}\"", schema));
        Assert.Contains("<column name=\"Id\" type=\"uuid\" defaultValueComputed=\"uuid_generate_v7()\">", schema);
        Assert.Contains("onDelete=\"SET NULL\"", schema);
        Assert.Contains("CHECK (\"Readiness\" IS NULL OR \"Readiness\" BETWEEN 1 AND 5)", schema);
        Assert.Contains("CHECK (\"SessionRpe\" IS NULL OR \"SessionRpe\" BETWEEN 0 AND 10)", schema);
        Assert.Contains("CHECK (\"DurationOverrideSeconds\" IS NULL OR \"DurationOverrideSeconds\" &gt; 0)", schema);
    }

    [Fact]
    public void SeedChangelog_HasEveryExerciseWithUniqueGuidV7IdsAndNames()
    {
        // Arrange
        var seed = File.ReadAllText(Path.Combine(ChangelogDirectory, "data", "exercise-catalog.csv"));

        // Act
        var rows = SeedRowRegex().Matches(seed).Select(match => (Id: Guid.Parse(match.Groups[1].Value), Name: match.Groups[2].Value)).ToList();

        // Assert
        Assert.Equal(CatalogSize, rows.Count);
        Assert.All(rows, row => Assert.Equal(7, row.Id.Version));
        Assert.Equal(CatalogSize, rows.Select(row => row.Id).Distinct().Count());
        Assert.Equal(CatalogSize, rows.Select(row => row.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains(rows, row => row.Name == "Bench Press");
    }

    [Fact]
    public void ExtendedCatalog_AddsOnlyNewUniqueExercisesWithValidValues()
    {
        // Arrange
        var seed = File.ReadAllText(Path.Combine(ChangelogDirectory, "data", "exercise-catalog.csv"));
        var changeset = File.ReadAllText(Path.Combine(ChangelogDirectory, "changes", "009-extend-exercise-catalog.xml"));
        var existingNames = SeedRowRegex().Matches(seed).Select(match => match.Groups[2].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Act
        var added = ExtendedRowRegex().Matches(changeset)
            .Select(match => (Name: match.Groups[1].Value, Muscle: match.Groups[2].Value, Equipment: match.Groups[3].Value, Difficulty: match.Groups[4].Value))
            .ToList();

        // Assert
        Assert.NotEmpty(added);
        Assert.All(added, row => Assert.DoesNotContain(row.Name, existingNames));
        Assert.Equal(added.Count, added.Select(row => row.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(added, row => Assert.Contains(row.Muscle, new[] { "Back", "Biceps", "Chest", "Core", "Legs", "Shoulders", "Triceps" }));
        Assert.All(added, row => Assert.Contains(row.Equipment, new[] { "Barbell", "Bench", "Bodyweight", "Cable", "Dumbbells", "Machine" }));
        Assert.All(added, row => Assert.Contains(row.Difficulty, new[] { "Beginner", "Intermediate", "Advanced" }));
        Assert.Contains(added, row => row.Name == "Cable Rear Delt Flyes");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "infra")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("infra directory was not found above the test output directory.");
    }

    [GeneratedRegex("<changeSet\\s+id=\"([^\"]+)\"")]
    private static partial Regex ChangeSetIdRegex();

    [GeneratedRegex("<include file=\"([^\"]+)\"")]
    private static partial Regex IncludedFileRegex();

    [GeneratedRegex("^\\s+\\('([^']+)', '([^']+)', '[^']*', '([^']+)', '([^']+)', '", RegexOptions.Multiline)]
    private static partial Regex ExtendedRowRegex();

    [GeneratedRegex("^\"((?:[^\"]|\"\")*)\",\"([A-Za-z]+)\",\"([^\"]*)\",\"([^\"]*)\"", RegexOptions.Multiline)]
    private static partial Regex InstructionRowRegex();

    [GeneratedRegex("^\"([0-9a-f-]{36})\",\"((?:[^\"]|\"\")*)\"", RegexOptions.Multiline)]
    private static partial Regex SeedRowRegex();

    [Theory]
    [InlineData("exercise-catalog.csv", "e0efcb90d2e518af92c5afbb17a72b5613cf6c0905b3421b70e7bed5803fdb48")]
    [InlineData("exercise-instructions.csv", "59b16c4eb4a8970491e217d907dd84d5bae9642bf3ed50c9fb60494e8980d12c")]
    public void SeedFile_IsUnchangedBecauseItsChangesetWasAlreadyApplied(string file, string expectedHash)
    {
        // Arrange
        var text = File.ReadAllText(Path.Combine(ChangelogDirectory, "data", file)).Replace("\r\n", "\n");

        // Act
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));

        // Assert
        Assert.True(
            expectedHash == hash,
            $"{file} changed. It was applied by an earlier database change, so add a new changeset that corrects the data instead of editing the file.");
    }
}
