using FluentValidation;
using GymRatService.Common.Constants;
using GymRatService.Common.DTOs.Sessions;

namespace GymRatService.API.Validators;

public class SessionSetRequestValidator : AbstractValidator<SessionSetRequest>
{
    private const int MinimumRepsInReserve = 0;

    private const int MaximumRepsInReserve = 3;

    public SessionSetRequestValidator()
    {
        RuleFor(request => request.Reps)
            .InclusiveBetween(SetLimits.MinimumReps, SetLimits.MaximumReps);

        RuleFor(request => request.WeightKg)
            .InclusiveBetween(SetLimits.MinimumWeightKg, SetLimits.MaximumWeightKg)
            .PrecisionScale(7, 2, false);

        RuleFor(request => request.RepsInReserve)
            .InclusiveBetween(MinimumRepsInReserve, MaximumRepsInReserve)
            .When(request => request.RepsInReserve is not null);
    }
}
