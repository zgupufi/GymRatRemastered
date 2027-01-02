using GymRatService.Common.Enums;
using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.DTOs.Workouts;
using GymRatService.Common.Errors;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Services;
using NSubstitute;

namespace GymRatService.BLL.Tests.Services;

public class WorkoutsServiceTests
{
    private readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly Guid _userId = Guid.CreateVersion7();
    private readonly IWorkoutsRepository _workouts = Substitute.For<IWorkoutsRepository>();
    private readonly IExerciseCardsRepository _exercises = Substitute.For<IExerciseCardsRepository>();
    private readonly WorkoutsService _service;

    public WorkoutsServiceTests()
    {
        _service = new WorkoutsService(
            _workouts,
            _exercises,
            new AdjustableTimeProvider(Now));
    }

    [Fact]
    public async Task GetWorkoutSummariesAsync_ReturnsTheCountAndDistinctMainMusclesInOrder()
    {
        // Arrange
        var chest = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest };
        var legs = new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs };
        var workout = new Workout
        {
            Name = "Push",
            UserId = _userId,
            Exercises =
            [
                new WorkoutExercise { Position = 2, TargetSets = 3, Exercise = legs },
                new WorkoutExercise { Position = 1, TargetSets = 3, Exercise = chest },
                new WorkoutExercise { Position = 3, TargetSets = 3, Exercise = chest },
            ],
        };
        var filter = new WorkoutFilter();
        _workouts.GetByUserAsync(_userId, filter, Arg.Any<CancellationToken>()).Returns(new PagedResult<Workout>([workout], 1, 20, 1));

        // Act
        var summaries = await _service.GetWorkoutSummariesAsync(_userId, filter, CancellationToken.None);

        // Assert
        Assert.Equal(1, summaries.TotalCount);
        var summary = Assert.Single(summaries.Items);
        Assert.Equal(workout.Id, summary.Id);
        Assert.Equal("Push", summary.Name);
        Assert.Equal(3, summary.ExerciseCount);
        Assert.Equal(["Chest", "Legs"], summary.MainMuscles);
    }

    [Fact]
    public async Task GetWorkoutAsync_ReturnsTheExercisesInOrderWithTargetSets()
    {
        // Arrange
        var chest = new ExerciseCard { Name = "Bench Press", MainMuscle = MuscleGroup.Chest };
        var legs = new ExerciseCard { Name = "Squat", MainMuscle = MuscleGroup.Legs };
        var workout = new Workout
        {
            Name = "Push",
            UserId = _userId,
            Exercises =
            [
                new WorkoutExercise { Position = 2, TargetSets = 5, Exercise = legs },
                new WorkoutExercise { Position = 1, TargetSets = 4, Exercise = chest },
            ],
        };
        _workouts.GetByIdAsync(workout.Id, Arg.Any<CancellationToken>()).Returns(workout);

        // Act
        var result = await _service.GetWorkoutAsync(_userId, workout.Id, CancellationToken.None);

        // Assert
        Assert.Equal(workout.Id, result.Id);
        Assert.Equal("Push", result.Name);
        Assert.Equal([1, 2], result.Exercises.Select(entry => entry.Order));
        Assert.Equal([4, 5], result.Exercises.Select(entry => entry.TargetSets));
        Assert.Equal(["Bench Press", "Squat"], result.Exercises.Select(entry => entry.Exercise.Name));
        Assert.Equal([MuscleGroup.Chest, MuscleGroup.Legs], result.Exercises.Select(entry => entry.Exercise.MainMuscle));
        Assert.All(result.Exercises, entry => Assert.Equal(2.5m, entry.WeightStepKg));
    }

    [Fact]
    public async Task GetWorkoutAsync_ThrowsWorkoutNotFound_WhenTheWorkoutBelongsToAnotherUser()
    {
        // Arrange
        var workout = new Workout { Name = "Push", UserId = Guid.CreateVersion7() };
        _workouts.GetByIdAsync(workout.Id, Arg.Any<CancellationToken>()).Returns(workout);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.GetWorkoutAsync(_userId, workout.Id, CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.WorkoutNotFound, exception.Code);
        Assert.Equal(workout.Id, Assert.Single(exception.Arguments));
    }

    [Fact]
    public async Task GetWorkoutAsync_ThrowsWorkoutNotFound_WhenTheWorkoutIsMissing()
    {
        // Arrange
        var id = Guid.CreateVersion7();
        _workouts.GetByIdAsync(id, Arg.Any<CancellationToken>()).Returns((Workout?)null);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.GetWorkoutAsync(_userId, id, CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.WorkoutNotFound, exception.Code);
    }

    [Fact]
    public async Task CreateWorkoutAsync_StoresTheTrimmedNameForTheUserAndReturnsTheId()
    {
        // Arrange
        Workout? stored = null;
        await _workouts.AddAsync(Arg.Do<Workout>(workout =>
        {
            workout.Id = Guid.CreateVersion7();
            stored = workout;
        }), Arg.Any<CancellationToken>());

        // Act
        var response = await _service.CreateWorkoutAsync(_userId, new CreateWorkoutRequest(" Push Day "), CancellationToken.None);

        // Assert
        Assert.NotNull(stored);
        Assert.Equal("Push Day", stored.Name);
        Assert.Equal(_userId, stored.UserId);
        Assert.InRange(stored.CreatedAt, Now, DateTimeOffset.UtcNow);
        Assert.Equal(stored.Id, response.Id);
    }

    [Fact]
    public async Task RenameWorkoutAsync_RenamesTheOwnedWorkoutWithTheTrimmedName()
    {
        // Arrange
        var workout = new Workout { Name = "Push", UserId = _userId };
        _workouts.GetByIdAsync(workout.Id, Arg.Any<CancellationToken>()).Returns(workout);

        // Act
        await _service.RenameWorkoutAsync(_userId, workout.Id, new RenameWorkoutRequest(" Pull "), CancellationToken.None);

        // Assert
        await _workouts.Received(1).RenameAsync(workout.Id, "Pull", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RenameWorkoutAsync_ThrowsWorkoutNotFound_WhenTheWorkoutBelongsToAnotherUser()
    {
        // Arrange
        var workout = new Workout { Name = "Push", UserId = Guid.CreateVersion7() };
        _workouts.GetByIdAsync(workout.Id, Arg.Any<CancellationToken>()).Returns(workout);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.RenameWorkoutAsync(_userId, workout.Id, new RenameWorkoutRequest("Pull"), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.WorkoutNotFound, exception.Code);
        await _workouts.DidNotReceiveWithAnyArgs().RenameAsync(default, default!, default);
    }

    [Fact]
    public async Task ReplaceWorkoutExercisesAsync_MarksOnlyAChangedStepAsChosen()
    {
        // Arrange
        var chosenAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var kept = Guid.CreateVersion7();
        var changed = Guid.CreateVersion7();
        var added = Guid.CreateVersion7();
        var workout = new Workout { Name = "Push", UserId = _userId };
        workout.Exercises.Add(new WorkoutExercise { ExerciseId = kept, Position = 1, WeightStepKg = 2.5m, WeightStepChosenAt = chosenAt });
        workout.Exercises.Add(new WorkoutExercise { ExerciseId = changed, Position = 2, WeightStepKg = 5m });
        _workouts.GetByIdAsync(workout.Id, Arg.Any<CancellationToken>()).Returns(workout);
        _exercises.GetByIdsAsync(_userId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([
                new ExerciseCard { Id = kept, Equipment = Equipment.Machine },
                new ExerciseCard { Id = changed, Equipment = Equipment.Cable },
                new ExerciseCard { Id = added, Equipment = Equipment.Machine },
            ]);
        IReadOnlyList<WorkoutExercise>? stored = null;
        await _workouts.ReplaceExercisesAsync(
            workout.Id,
            Arg.Do<IReadOnlyList<WorkoutExercise>>(entries => stored = entries),
            Arg.Any<IReadOnlyList<Guid>?>(),
            Arg.Any<CancellationToken>());
        var request = new ReplaceWorkoutExercisesRequest(
        [
            new WorkoutExerciseRequest(kept, 3, WeightStepKg: 2.5m),
            new WorkoutExerciseRequest(changed, 3, WeightStepKg: 2.5m),
            new WorkoutExerciseRequest(added, 3),
        ]);

        // Act
        await _service.ReplaceWorkoutExercisesAsync(_userId, workout.Id, request, CancellationToken.None);

        // Assert
        Assert.NotNull(stored);
        Assert.Equal([2.5m, 2.5m, 5m], stored.Select(entry => entry.WeightStepKg));
        Assert.Equal(chosenAt, stored[0].WeightStepChosenAt);
        Assert.Equal(Now, stored[1].WeightStepChosenAt);
        Assert.Null(stored[2].WeightStepChosenAt);
    }

    [Fact]
    public async Task ReplaceWorkoutExercisesAsync_StoresTheEntriesInRequestOrder()
    {
        // Arrange
        var workout = new Workout { Name = "Push", UserId = _userId };
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        _workouts.GetByIdAsync(workout.Id, Arg.Any<CancellationToken>()).Returns(workout);
        _exercises.GetByIdsAsync(_userId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([new ExerciseCard { Id = first, Equipment = Equipment.Barbell }, new ExerciseCard { Id = second, Equipment = Equipment.Dumbbells }]);
        IReadOnlyList<WorkoutExercise>? stored = null;
        await _workouts.ReplaceExercisesAsync(
            workout.Id,
            Arg.Do<IReadOnlyList<WorkoutExercise>>(entries => stored = entries),
            Arg.Any<IReadOnlyList<Guid>?>(),
            Arg.Any<CancellationToken>());
        var request = new ReplaceWorkoutExercisesRequest(
        [
            new WorkoutExerciseRequest(first, 4),
            new WorkoutExerciseRequest(second, 3),
            new WorkoutExerciseRequest(first, 2),
        ]);

        // Act
        await _service.ReplaceWorkoutExercisesAsync(_userId, workout.Id, request, CancellationToken.None);

        // Assert
        Assert.NotNull(stored);
        Assert.Equal([first, second, first], stored.Select(entry => entry.ExerciseId));
        Assert.Equal([1, 2, 3], stored.Select(entry => entry.Position));
        Assert.Equal([4, 3, 2], stored.Select(entry => entry.TargetSets));
        Assert.Equal([2.5m, 2m, 2.5m], stored.Select(entry => entry.WeightStepKg));
        Assert.All(stored, entry => Assert.Equal((8, 12), (entry.RepsMin, entry.RepsMax)));
        Assert.All(stored, entry => Assert.Equal(workout.Id, entry.WorkoutId));
    }

    [Fact]
    public async Task ReplaceWorkoutExercisesAsync_ThrowsExerciseNotFound_WhenAnExerciseDoesNotExist()
    {
        // Arrange
        var workout = new Workout { Name = "Push", UserId = _userId };
        _workouts.GetByIdAsync(workout.Id, Arg.Any<CancellationToken>()).Returns(workout);
        _exercises.GetByIdsAsync(_userId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([]);
        var request = new ReplaceWorkoutExercisesRequest([new WorkoutExerciseRequest(Guid.CreateVersion7(), 3)]);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.ReplaceWorkoutExercisesAsync(_userId, workout.Id, request, CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.WorkoutExerciseNotFound, exception.Code);
        await _workouts.DidNotReceiveWithAnyArgs().ReplaceExercisesAsync(default, default!, default, default);
    }

    [Fact]
    public async Task ReplaceWorkoutExercisesAsync_ThrowsWorkoutChanged_WhenTheStoredListDiffersFromThePreviousOne()
    {
        // Arrange
        var workout = new Workout { Id = Guid.NewGuid(), UserId = _userId, Name = "Push" };
        _workouts.GetByIdAsync(workout.Id, Arg.Any<CancellationToken>()).Returns(workout);
        _workouts.ReplaceExercisesAsync(workout.Id, Arg.Any<IReadOnlyList<WorkoutExercise>>(), Arg.Any<IReadOnlyList<Guid>?>(), Arg.Any<CancellationToken>())
            .Returns(ReplaceExercisesResult.Changed);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.ReplaceWorkoutExercisesAsync(_userId, workout.Id, new ReplaceWorkoutExercisesRequest([], [Guid.NewGuid()]), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.WorkoutChanged, exception.Code);
    }

    [Theory]
    [InlineData(99, true)]
    [InlineData(100, false)]
    public async Task CreateWorkoutAsync_RefusesTheHundredAndFirstWorkout(int existing, bool accepted)
    {
        // Arrange
        _workouts.CountByUserAsync(_userId, Arg.Any<CancellationToken>()).Returns(existing);

        // Act
        var create = () => _service.CreateWorkoutAsync(_userId, new CreateWorkoutRequest("Push"), CancellationToken.None);

        // Assert
        if (accepted)
        {
            await create();
            await _workouts.Received(1).AddAsync(Arg.Any<Workout>(), Arg.Any<CancellationToken>());
        }
        else
        {
            var exception = await Assert.ThrowsAsync<BusinessLogicException>(create);
            Assert.Equal(ErrorCodes.TooManyWorkouts, exception.Code);
            await _workouts.DidNotReceive().AddAsync(Arg.Any<Workout>(), Arg.Any<CancellationToken>());
        }
    }

    [Fact]
    public async Task ReplaceWorkoutExercisesAsync_ThrowsWorkoutNotFound_WhenTheWorkoutWasDeletedMeanwhile()
    {
        // Arrange
        var workout = new Workout { Id = Guid.NewGuid(), UserId = _userId, Name = "Push" };
        _workouts.GetByIdAsync(workout.Id, Arg.Any<CancellationToken>()).Returns(workout);
        _workouts.ReplaceExercisesAsync(workout.Id, Arg.Any<IReadOnlyList<WorkoutExercise>>(), Arg.Any<IReadOnlyList<Guid>?>(), Arg.Any<CancellationToken>())
            .Returns(ReplaceExercisesResult.WorkoutNotFound);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.ReplaceWorkoutExercisesAsync(_userId, workout.Id, new ReplaceWorkoutExercisesRequest([]), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.WorkoutNotFound, exception.Code);
    }

    [Fact]
    public async Task ReplaceWorkoutExercisesAsync_ThrowsWorkoutNotFound_WhenTheWorkoutBelongsToAnotherUser()
    {
        // Arrange
        var workout = new Workout { Name = "Push", UserId = Guid.CreateVersion7() };
        _workouts.GetByIdAsync(workout.Id, Arg.Any<CancellationToken>()).Returns(workout);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.ReplaceWorkoutExercisesAsync(_userId, workout.Id, new ReplaceWorkoutExercisesRequest([]), CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.WorkoutNotFound, exception.Code);
    }

    [Fact]
    public async Task DeleteWorkoutAsync_DeletesTheOwnedWorkout()
    {
        // Arrange
        var workout = new Workout { Name = "Push", UserId = _userId };
        _workouts.GetByIdAsync(workout.Id, Arg.Any<CancellationToken>()).Returns(workout);

        // Act
        await _service.DeleteWorkoutAsync(_userId, workout.Id, CancellationToken.None);

        // Assert
        await _workouts.Received(1).DeleteAsync(workout.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteWorkoutAsync_ThrowsWorkoutNotFound_WhenTheWorkoutBelongsToAnotherUser()
    {
        // Arrange
        var workout = new Workout { Name = "Push", UserId = Guid.CreateVersion7() };
        _workouts.GetByIdAsync(workout.Id, Arg.Any<CancellationToken>()).Returns(workout);

        // Act
        var exception = await Assert.ThrowsAsync<BusinessLogicException>(
            () => _service.DeleteWorkoutAsync(_userId, workout.Id, CancellationToken.None));

        // Assert
        Assert.Equal(ErrorCodes.WorkoutNotFound, exception.Code);
        await _workouts.DidNotReceiveWithAnyArgs().DeleteAsync(default, default);
    }
}
