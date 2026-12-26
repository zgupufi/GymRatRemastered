using GymRatService.Common.Errors;

namespace GymRatService.Service.Exceptions;

public class ArchivedCustomExerciseNameException(Guid exerciseId) : BusinessLogicException(ErrorCodes.ArchivedCustomExerciseName)
{
    public Guid ExerciseId { get; } = exerciseId;
}
