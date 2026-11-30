using FluentValidation;
using GymRatService.Common.DTOs.Sessions;

namespace GymRatService.API.Validators;

public sealed class CorrectSessionRequestValidator : AbstractValidator<CorrectSessionRequest>
{
    public CorrectSessionRequestValidator()
    {
        RuleFor(request => request.Sets)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(sets => sets.All(set => set is not null)
                && sets.Select(set => (set.ExerciseId, set.SetNumber)).Distinct().Count() == sets.Count)
            .WithMessage("Each set may be corrected once.");

        RuleForEach(request => request.Sets).ChildRules(set =>
        {
            set.RuleFor(item => item.ExerciseId).NotEmpty();
            set.RuleFor(item => item.SetNumber).GreaterThan(0);
            set.RuleFor(item => new SessionSetRequest(item.Reps, item.WeightKg, item.RepsInReserve))
                .SetValidator(new SessionSetRequestValidator())
                .OverridePropertyName("Values");
        });
    }
}
