using FluentValidation;
using GymRatService.Common.Constants;
using GymRatService.Common.DTOs.Workouts;

namespace GymRatService.API.Validators;

public class WorkoutExerciseRequestValidator : ExerciseSettingsRequestValidator<WorkoutExerciseRequest>
{
    public WorkoutExerciseRequestValidator()
    {
        RuleFor(request => request.RirMin)
            .InclusiveBetween(EffortZones.Minimum, EffortZones.Maximum)
            .When(request => request.RirMin is not null);

        RuleFor(request => request.RirMax)
            .InclusiveBetween(EffortZones.Minimum, EffortZones.Maximum)
            .When(request => request.RirMax is not null);

        RuleFor(request => request.RirMax)
            .GreaterThanOrEqualTo(request => request.RirMin)
            .When(request => request.RirMin is not null && request.RirMax is not null);

        RuleFor(request => request.RirMax)
            .NotNull()
            .When(request => request.RirMin is not null);

        RuleFor(request => request.RirMin)
            .NotNull()
            .When(request => request.RirMax is not null);
    }
}
