using System.Reflection;
using GymRatService.Repository.Entities;

namespace GymRatService.BLL.Tests.Export;

public sealed class UserExportCoverageTests
{
    private static readonly Dictionary<Type, (string[] Exported, string[] LeftOut)> Coverage = new()
    {
        [typeof(User)] = (
            ["FirstName", "LastName", "Email", "WeightUnit", "DefaultRestTimeSeconds", "TrainingLevel", "CreatedAt", "LastLoginAt"],
            ["Id", "PasswordHash", "PasswordSalt"]),
        [typeof(Workout)] = (["Id", "Name", "CreatedAt"], ["UserId"]),
        [typeof(WorkoutExercise)] = (
            ["ExerciseId", "Position", "TargetSets", "RepsMin", "RepsMax", "RirMin", "RirMax", "WeightStepKg", "WeightStepChosenAt"],
            ["Id", "WorkoutId"]),
        [typeof(SplitDay)] = (["Day", "WorkoutId"], ["Id", "UserId"]),
        [typeof(WorkoutSession)] = (
            ["Id", "WorkoutId", "WorkoutName", "StartedAt", "FinishedAt", "DurationSeconds", "Readiness", "SessionRpe", "SessionRpeRecordedAt", "DurationOverrideSeconds"],
            ["UserId"]),
        [typeof(SessionSet)] = (
            ["ExerciseId", "SetNumber", "Reps", "WeightKg", "RepsInReserve", "TargetWeightKg", "TargetReps", "TargetReason", "PlannedSets", "PlannedRepsMin", "PlannedRirMin", "HitLimitEarly"],
            ["Id", "SessionId"]),
        [typeof(SessionJointAche)] = (["ExerciseId", "RecordedAt"], ["Id", "UserId", "SessionId"]),
        [typeof(CoachSuggestion)] = (
            [
                "Id", "WorkoutId", "Kind", "ExerciseId", "TargetSets", "RepsMin", "RepsMax", "WeightStepKg", "BeforeTargetSets", "BeforeRepsMin",
                "BeforeRepsMax", "BeforeWeightStepKg", "BeforeEffectiveWeightStepKg", "RirMin", "RirMax", "BeforeRirMin", "BeforeRirMax", "NewExerciseId",
                "Basis", "Pattern", "Evidence", "UserMessage", "BeforeExercises", "AfterExercises", "Rationale", "Status", "CreatedAt", "ResolvedAt",
            ],
            ["UserId"]),
        [typeof(Deload)] = (
            ["Id", "ExerciseId", "Status", "Trigger", "CreatedAt", "AvailableFrom", "StartsAt", "EndsAt", "ResolvedAt"],
            ["UserId"]),
        [typeof(ExerciseCard)] = (
            ["Id", "Name", "MainMuscle", "Equipment", "Note", "YoutubeLink", "ArchivedAt"],
            ["Difficulty", "MovementPattern", "OwnerId", "NormalizedName"]),
        [typeof(CoachUsage)] = ([], ["Id", "UserId", "Day", "RequestCount", "TokensUsed", "RecentRequests", "Version"]),
        [typeof(RefreshToken)] = (
            [],
            ["Id", "UserId", "FamilyId", "TokenHash", "SessionStartedAt", "CreatedAt", "ExpiresAt", "RotatedAt", "RotationCount", "RevokedAt", "ParentId", "SupersededAt"]),
    };

    [Fact]
    public void EveryStoredPropertyOfAUserOwnedEntityIsEitherExportedOrLeftOutOnPurpose()
    {
        // Arrange
        var problems = new List<string>();

        foreach (var (entity, (exported, leftOut)) in Coverage)
        {
            // Act
            var actual = entity.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => !IsNavigation(property.PropertyType))
                .Select(property => property.Name)
                .Order()
                .ToList();

            // Assert
            var listed = exported.Concat(leftOut).Order().ToList();

            foreach (var name in actual.Except(listed))
            {
                problems.Add($"{entity.Name}.{name} is neither exported nor left out");
            }

            foreach (var name in listed.Except(actual))
            {
                problems.Add($"{entity.Name}.{name} is listed but does not exist");
            }
        }

        Assert.Empty(problems);
    }

    private static bool IsNavigation(Type type)
    {
        var inner = type.IsGenericType ? type.GetGenericArguments()[0] : type;

        return inner.Namespace == typeof(User).Namespace && inner.IsClass;
    }
}
