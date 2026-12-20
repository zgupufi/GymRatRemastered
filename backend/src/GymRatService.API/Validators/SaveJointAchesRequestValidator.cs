using FluentValidation;
using GymRatService.Common.DTOs.Sessions;

namespace GymRatService.API.Validators;

public class SaveJointAchesRequestValidator : AbstractValidator<SaveJointAchesRequest>
{
    private const int MaximumExercises = 50;

    public SaveJointAchesRequestValidator()
    {
        RuleFor(request => request.ExerciseIds)
            .NotNull();

        RuleFor(request => request.ExerciseIds!.Count)
            .LessThanOrEqualTo(MaximumExercises)
            .When(request => request.ExerciseIds is not null);

        RuleForEach(request => request.ExerciseIds)
            .NotEmpty();
    }
}
