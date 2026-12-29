using FluentValidation;
using GymRatService.Common.DTOs.Sessions;

namespace GymRatService.API.Validators;

public class SaveExerciseSetsRequestValidator : AbstractValidator<SaveExerciseSetsRequest>
{
    private const int MaximumSets = 50;

    public SaveExerciseSetsRequestValidator()
    {
        RuleFor(request => request.Sets)
            .NotNull()
            .Must(sets => sets is null || (sets.Count <= MaximumSets && sets.All(set => set is not null)));

        RuleFor(request => request.PreviousSets)
            .Must(sets => sets is null || (sets.Count <= MaximumSets && sets.All(set => set is not null)));

        RuleForEach(request => request.Sets)
            .SetValidator(new SessionSetRequestValidator());

        RuleFor(request => request.Target)
            .SetValidator((IValidator<ServedTargetRequest?>)new ServedTargetRequestValidator())
            .When(request => request.Target is not null);
    }
}
