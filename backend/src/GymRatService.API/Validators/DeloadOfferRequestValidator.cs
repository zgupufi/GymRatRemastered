using FluentValidation;
using GymRatService.Common.DTOs.Deloads;

namespace GymRatService.API.Validators;

public class DeloadOfferRequestValidator : AbstractValidator<DeloadOfferRequest>
{
    public DeloadOfferRequestValidator()
    {
        RuleFor(request => request.WorkoutId)
            .NotEmpty();

        RuleFor(request => request.ExerciseId)
            .NotEmpty();
    }
}
