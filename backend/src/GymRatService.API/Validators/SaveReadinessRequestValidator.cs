using FluentValidation;
using GymRatService.Common.DTOs.Sessions;

namespace GymRatService.API.Validators;

public class SaveReadinessRequestValidator : AbstractValidator<SaveReadinessRequest>
{
    private const int MinimumReadiness = 1;

    private const int MaximumReadiness = 5;

    public SaveReadinessRequestValidator()
    {
        RuleFor(request => request.Readiness)
            .InclusiveBetween(MinimumReadiness, MaximumReadiness);
    }
}
