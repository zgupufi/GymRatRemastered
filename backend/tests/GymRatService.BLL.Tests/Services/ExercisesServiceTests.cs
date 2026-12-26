using GymRatService.Common.Enums;
using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.Errors;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Services;
using NSubstitute;

namespace GymRatService.BLL.Tests.Services;

public class ExercisesServiceTests
{
    private readonly IExerciseCardsRepository _repository = Substitute.For<IExerciseCardsRepository>();
    private readonly ExercisesService _service;

    public ExercisesServiceTests()
    {
        _service = new ExercisesService(_repository);
    }

    [Fact]
    public async Task GetExercisesAsync_MapsEveryEntityToADtoAndKeepsThePaging()
    {
        // Arrange
        var benchPress = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest, Equipment = Equipment.Barbell };
        var squat = new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs, Difficulty = Difficulty.Intermediate };
        var filter = new ExerciseFilter { Muscle = "Chest" };
        _repository.GetAllAsync(Guid.Empty, filter, Arg.Any<CancellationToken>()).Returns(new PagedResult<ExerciseCard>([benchPress, squat], 1, 20, 2));

        // Act
        var exercises = await _service.GetExercisesAsync(Guid.Empty, filter, CancellationToken.None);

        // Assert
        Assert.Collection(
            exercises.Items,
            first =>
            {
                Assert.Equal(benchPress.Id, first.Id);
                Assert.Equal("Bench Press", first.Name);
                Assert.Equal(MuscleGroup.Chest, first.MainMuscle);
                Assert.Equal(Equipment.Barbell, first.Equipment);
            },
            second =>
            {
                Assert.Equal("Squat", second.Name);
                Assert.Equal(MuscleGroup.Legs, second.MainMuscle);
                Assert.Equal(Difficulty.Intermediate, second.Difficulty);
            });
        Assert.Equal(1, exercises.Page);
        Assert.Equal(20, exercises.PageSize);
        Assert.Equal(2, exercises.TotalCount);
    }

    [Fact]
    public async Task GetExerciseAsync_ReturnsTheDto_WhenTheExerciseExists()
    {
        // Arrange
        var deadlift = new ExerciseCard
        {
            Name = "Deadlift",
            MainMuscle = MuscleGroup.Back,
            SecondaryMuscles = [new ExerciseSecondaryMuscle { Muscle = Muscle.Hamstrings }],
            YoutubeLink = "https://youtu.be/deadlift",
        };
        _repository.GetByIdAsync(Guid.Empty, deadlift.Id, Arg.Any<CancellationToken>()).Returns(deadlift);

        // Act
        var exercise = await _service.GetExerciseAsync(Guid.Empty, deadlift.Id, CancellationToken.None);

        // Assert
        Assert.Equal(deadlift.Id, exercise.Id);
        Assert.Equal("Deadlift", exercise.Name);
        Assert.Equal(MuscleGroup.Back, exercise.MainMuscle);
        Assert.Equal([Muscle.Hamstrings], exercise.SecondaryMuscles);
        Assert.Equal("https://youtu.be/deadlift", exercise.YoutubeLink);
    }

    [Fact]
    public async Task GetExerciseAsync_ThrowsExerciseNotFound_WhenTheExerciseIsMissing()
    {
        // Arrange
        var id = Guid.CreateVersion7();
        _repository.GetByIdAsync(Guid.Empty, id, Arg.Any<CancellationToken>()).Returns((ExerciseCard?)null);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.GetExerciseAsync(Guid.Empty, id, CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.ExerciseNotFound, exception.Code);
        Assert.Equal(id, Assert.Single(exception.Arguments));
    }

    private static SaveCustomExerciseRequest CustomRequest(string name) => new(name, MuscleGroup.Back, Equipment.Cable, null, null);

    [Fact]
    public async Task CreateCustomAsync_PassesTheLimitOfThreeHundredToTheRepository()
    {
        // Arrange
        var userId = Guid.CreateVersion7();
        _repository.CreateCustomAsync(Arg.Any<ExerciseCard>(), 300, Arg.Any<CancellationToken>()).Returns(CustomExerciseSaveResult.Saved);

        // Act
        var response = await _service.CreateCustomAsync(userId, CustomRequest("Row"), CancellationToken.None);

        // Assert
        Assert.Equal("Row", response.Name);
        await _repository.Received(1).CreateCustomAsync(Arg.Any<ExerciseCard>(), 300, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateCustomAsync_ThrowsLimitReached_WhenTheRepositoryRefusesTheExercise()
    {
        // Arrange
        var userId = Guid.CreateVersion7();
        _repository.CreateCustomAsync(Arg.Any<ExerciseCard>(), 300, Arg.Any<CancellationToken>()).Returns(CustomExerciseSaveResult.LimitReached);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.CreateCustomAsync(userId, CustomRequest("Row"), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.CustomExerciseLimitReached, exception.Code);
        Assert.Equal(300, Assert.Single(exception.Arguments));
    }

    [Fact]
    public async Task RestoreCustomAsync_Succeeds_WhenTheExerciseIsAlreadyActive()
    {
        // Arrange
        var userId = Guid.CreateVersion7();
        var id = Guid.CreateVersion7();
        _repository.IsOwnedActiveAsync(userId, id, Arg.Any<CancellationToken>()).Returns(true);

        // Act
        await _service.RestoreCustomAsync(userId, id, CancellationToken.None);

        // Assert
        await _repository.DidNotReceive().SaveCustomAsync(Arg.Any<ExerciseCard>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RestoreCustomAsync_Succeeds_WhenAParallelRestoreWonTheRace()
    {
        // Arrange
        var userId = Guid.CreateVersion7();
        var exercise = new ExerciseCard { Id = Guid.CreateVersion7(), OwnerId = userId, ArchivedAt = DateTimeOffset.UtcNow };
        _repository.GetOwnedArchivedAsync(userId, exercise.Id, Arg.Any<CancellationToken>()).Returns(exercise);
        _repository.SaveCustomAsync(exercise, Arg.Any<CancellationToken>()).Returns(CustomExerciseSaveResult.Archived);
        _repository.IsOwnedActiveAsync(userId, exercise.Id, Arg.Any<CancellationToken>()).Returns(true);

        // Act
        await _service.RestoreCustomAsync(userId, exercise.Id, CancellationToken.None);

        // Assert
        await _repository.Received(1).SaveCustomAsync(exercise, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RestoreCustomAsync_ClearsTheArchiveDate_EvenWhenTheUserIsAtTheLimit()
    {
        // Arrange
        var userId = Guid.CreateVersion7();
        var exercise = new ExerciseCard { Id = Guid.CreateVersion7(), OwnerId = userId, ArchivedAt = DateTimeOffset.UtcNow };
        _repository.GetOwnedArchivedAsync(userId, exercise.Id, Arg.Any<CancellationToken>()).Returns(exercise);
        _repository.SaveCustomAsync(exercise, Arg.Any<CancellationToken>()).Returns(CustomExerciseSaveResult.Saved);

        // Act
        await _service.RestoreCustomAsync(userId, exercise.Id, CancellationToken.None);

        // Assert
        Assert.Null(exercise.ArchivedAt);
        await _repository.Received(1).SaveCustomAsync(exercise, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RestoreCustomAsync_ThrowsExerciseNotFound_WhenThereIsNoArchivedExerciseOfTheCaller()
    {
        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.RestoreCustomAsync(Guid.CreateVersion7(), Guid.CreateVersion7(), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.ExerciseNotFound, exception.Code);
    }

    [Fact]
    public async Task CreateCustomAsync_OffersTheArchivedExercise_WhenTheNameBelongsToIt()
    {
        // Arrange
        var userId = Guid.CreateVersion7();
        var archived = new ExerciseCard { Id = Guid.CreateVersion7(), OwnerId = userId, ArchivedAt = DateTimeOffset.UtcNow };
        _repository.CreateCustomAsync(Arg.Any<ExerciseCard>(), 300, Arg.Any<CancellationToken>()).Returns(CustomExerciseSaveResult.DuplicateName);
        _repository.FindOwnedByNameAsync(userId, "ROW", Arg.Any<CancellationToken>()).Returns(archived);

        // Act
        var exception = await Assert.ThrowsAsync<ArchivedCustomExerciseNameException>(
            () => _service.CreateCustomAsync(userId, CustomRequest("Row"), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.ArchivedCustomExerciseName, exception.Code);
        Assert.Equal(archived.Id, exception.ExerciseId);
    }

    [Fact]
    public async Task CreateCustomAsync_ThrowsDuplicateName_WhenTheNameBelongsToAnActiveExercise()
    {
        // Arrange
        var userId = Guid.CreateVersion7();
        _repository.CreateCustomAsync(Arg.Any<ExerciseCard>(), 300, Arg.Any<CancellationToken>()).Returns(CustomExerciseSaveResult.DuplicateName);
        _repository.FindOwnedByNameAsync(userId, "ROW", Arg.Any<CancellationToken>()).Returns(new ExerciseCard { OwnerId = userId });

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.CreateCustomAsync(userId, CustomRequest("Row"), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.DuplicateCustomExerciseName, exception.Code);
    }
}
