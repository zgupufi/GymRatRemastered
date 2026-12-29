using FluentValidation;
using GymRatService.Common.Constants;
using GymRatService.Common.DTOs.Sessions;

namespace GymRatService.API.Validators;

public class ServedTargetRequestValidator : AbstractValidator<ServedTargetRequest>
{
    public ServedTargetRequestValidator()
    {
        RuleFor(request => request.Reps)
            .InclusiveBetween(SetLimits.MinimumReps, SetLimits.MaximumReps);

        RuleFor(request => request.WeightKg)
            .InclusiveBetween(SetLimits.MinimumWeightKg, SetLimits.MaximumWeightKg)
            .When(request => request.WeightKg is not null);

        RuleFor(request => request.RirMin)
            .InclusiveBetween(EffortZones.Minimum, EffortZones.Maximum)
            .When(request => request.RirMin is not null);

        RuleFor(request => request.Reason)
            .IsInEnum();
    }
}
