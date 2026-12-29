using FluentValidation;
using GymRatService.Common.DTOs.Sessions;

namespace GymRatService.API.Validators;

public sealed class RecoveredSessionRequestValidator : AbstractValidator<RecoveredSessionRequest>
{
    private const int MaximumExercises = 30;

    private const int MaximumSets = 50;

    private const int MaximumNameLength = 100;

    public RecoveredSessionRequestValidator()
    {
        RuleFor(request => request.SessionId)
            .NotEmpty();

        RuleFor(request => request.StartedAt)
            .NotEqual(default(DateTimeOffset));

        RuleFor(request => request.WorkoutName)
            .MaximumLength(MaximumNameLength);

        RuleFor(request => request.Exercises)
            .NotNull()
            .Must(exercises => exercises is null || (exercises.Count is >= 1 and <= MaximumExercises && exercises.All(exercise => exercise is not null)))
            .Must(exercises => exercises is null || exercises.Any(exercise => exercise is null) || exercises.Select(exercise => exercise.ExerciseId).Distinct().Count() == exercises.Count);

        RuleForEach(request => request.Exercises)
            .ChildRules(exercise =>
            {
                exercise.RuleFor(item => item.Sets)
                    .NotNull()
                    .Must(sets => sets is null || (sets.Count is >= 1 and <= MaximumSets && sets.All(set => set is not null)));

                exercise.RuleForEach(item => item.Sets)
                    .SetValidator(new SessionSetRequestValidator());

                exercise.RuleFor(item => item.Target)
                    .SetValidator((IValidator<ServedTargetRequest?>)new ServedTargetRequestValidator())
                    .When(item => item.Target is not null);
            })
            .When(request => request.Exercises is not null);
    }
}
