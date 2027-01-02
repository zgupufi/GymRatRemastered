using GymRatService.Common.DTOs.Sessions;
using GymRatService.API.Validators;

namespace GymRatService.BLL.Tests.Validators;

public class SessionValidatorsTests
{
    [Fact]
    public async Task StartSessionRequestValidator_FailsOnlyWhenTheWorkoutIdIsEmpty()
    {
        // Arrange
        var validator = new StartSessionRequestValidator();

        // Act
        var empty = await validator.ValidateAsync(new StartSessionRequest(Guid.Empty));
        var valid = await validator.ValidateAsync(new StartSessionRequest(Guid.CreateVersion7()));

        // Assert
        Assert.Equal("WorkoutId", Assert.Single(empty.Errors).PropertyName);
        Assert.True(valid.IsValid);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public async Task SaveReadinessRequestValidator_AcceptsOnlyOneToFive(int readiness, bool expected)
    {
        // Arrange
        var validator = new SaveReadinessRequestValidator();

        // Act
        var result = await validator.ValidateAsync(new SaveReadinessRequest(readiness));

        // Assert
        Assert.Equal(expected, result.IsValid);
    }

    [Theory]
    [InlineData(null, null, "SessionRpe")]
    [InlineData(-1, null, "SessionRpe")]
    [InlineData(11, null, "SessionRpe")]
    [InlineData(0, null, null)]
    [InlineData(10, 1, null)]
    [InlineData(5, 360, null)]
    [InlineData(5, 0, "DurationMinutes")]
    [InlineData(5, 361, "DurationMinutes")]
    public async Task SaveSessionRatingRequestValidator_RequiresZeroToTenAndBoundsTheDuration(int? rpe, int? minutes, string? invalid)
    {
        // Arrange
        var validator = new SaveSessionRatingRequestValidator();

        // Act
        var result = await validator.ValidateAsync(new SaveSessionRatingRequest(rpe, minutes));

        // Assert
        Assert.Equal(invalid, result.Errors.SingleOrDefault()?.PropertyName);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public async Task PendingRatingRequestValidator_LimitsTheSkippedSessions(int count, bool expected)
    {
        // Arrange
        var validator = new PendingRatingRequestValidator();
        var request = new PendingRatingRequest { SkippedSessionIds = [.. Enumerable.Range(0, count).Select(_ => Guid.CreateVersion7())] };

        // Act
        var result = await validator.ValidateAsync(request);

        // Assert
        Assert.Equal(expected, result.IsValid);
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(1001, 50)]
    [InlineData(5, -1)]
    [InlineData(5, 2000.5)]
    [InlineData(5, 20.123)]
    public async Task SessionSetRequestValidator_Fails_WhenTheRepsOrWeightAreOutOfRange(int reps, double weightKg)
    {
        // Act
        var result = await new SessionSetRequestValidator().ValidateAsync(new SessionSetRequest(reps, (decimal)weightKg));

        // Assert
        Assert.False(result.IsValid);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1000, 2000)]
    [InlineData(8, 62.5)]
    public async Task SessionSetRequestValidator_Passes_WhenTheRepsAndWeightAreInRange(int reps, double weightKg)
    {
        // Act
        var result = await new SessionSetRequestValidator().ValidateAsync(new SessionSetRequest(reps, (decimal)weightKg));

        // Assert
        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task SaveExerciseSetsRequestValidator_Passes_WhenTheSetsAreEmptyOrValid()
    {
        // Arrange
        var validator = new SaveExerciseSetsRequestValidator();

        // Act
        var empty = await validator.ValidateAsync(new SaveExerciseSetsRequest([]));
        var valid = await validator.ValidateAsync(new SaveExerciseSetsRequest([new SessionSetRequest(8, 60)]));

        // Assert
        Assert.True(empty.IsValid);
        Assert.True(valid.IsValid);
    }

    [Fact]
    public async Task SaveExerciseSetsRequestValidator_Fails_WhenTheSetsAreNullTooManyOrInvalid()
    {
        // Arrange
        var validator = new SaveExerciseSetsRequestValidator();
        var tooMany = Enumerable.Range(0, 51).Select(_ => new SessionSetRequest(5, 50)).ToList();

        // Act
        var missing = await validator.ValidateAsync(new SaveExerciseSetsRequest(null!));
        var overflowing = await validator.ValidateAsync(new SaveExerciseSetsRequest(tooMany));
        var invalid = await validator.ValidateAsync(new SaveExerciseSetsRequest([new SessionSetRequest(0, 50)]));

        // Assert
        Assert.False(missing.IsValid);
        Assert.False(overflowing.IsValid);
        Assert.Equal("Sets[0].Reps", Assert.Single(invalid.Errors).PropertyName);
    }

    [Fact]
    public async Task SaveExerciseSetsRequestValidator_AcceptsAnyStoredValuesInPreviousSets_ButNotTooManyOrNullItems()
    {
        // Arrange
        var validator = new SaveExerciseSetsRequestValidator();
        var sets = new List<SessionSetRequest> { new(8, 60) };

        // Act
        var old = await validator.ValidateAsync(new SaveExerciseSetsRequest(sets, null, [new SessionSetRequest(0, 0), new SessionSetRequest(5000, 9000, 9)]));
        var empty = await validator.ValidateAsync(new SaveExerciseSetsRequest(sets, null, []));
        var tooMany = await validator.ValidateAsync(new SaveExerciseSetsRequest(sets, null, Enumerable.Repeat(new SessionSetRequest(5, 50), 51).ToList()));
        var withNull = await validator.ValidateAsync(new SaveExerciseSetsRequest(sets, null, [null!]));

        // Assert
        Assert.True(old.IsValid);
        Assert.True(empty.IsValid);
        Assert.False(tooMany.IsValid);
        Assert.False(withNull.IsValid);
    }
}
