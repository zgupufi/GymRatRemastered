using FluentValidation;
using GymRatService.Common.DTOs.Coach;

namespace GymRatService.API.Validators;

public class ProposeExerciseSwapRequestValidator : AbstractValidator<ProposeExerciseSwapRequest>
{
    public ProposeExerciseSwapRequestValidator()
    {
        RuleFor(request => request.WorkoutId)
            .NotEmpty();

        RuleFor(request => request.ExerciseId)
            .NotEmpty();

        RuleFor(request => request.VariantExerciseId)
            .NotEmpty();

        RuleFor(request => request.Rationale)
            .NotEmpty();
    }
}
