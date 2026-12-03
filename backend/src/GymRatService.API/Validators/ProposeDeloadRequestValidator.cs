using FluentValidation;
using GymRatService.Common.DTOs.Coach;

namespace GymRatService.API.Validators;

public class ProposeDeloadRequestValidator : AbstractValidator<ProposeDeloadRequest>
{
    public ProposeDeloadRequestValidator()
    {
        RuleFor(request => request.WorkoutId)
            .NotEmpty();

        RuleFor(request => request.ExerciseId)
            .NotEmpty();

        RuleFor(request => request.Rationale)
            .NotEmpty();
    }
}
