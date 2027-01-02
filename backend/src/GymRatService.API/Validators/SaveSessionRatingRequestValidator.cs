using FluentValidation;
using GymRatService.Common.Constants;
using GymRatService.Common.DTOs.Sessions;

namespace GymRatService.API.Validators;

public class SaveSessionRatingRequestValidator : AbstractValidator<SaveSessionRatingRequest>
{
    public SaveSessionRatingRequestValidator()
    {
        RuleFor(request => request.SessionRpe)
            .NotNull()
            .InclusiveBetween(SessionRatings.MinimumRpe, SessionRatings.MaximumRpe);

        RuleFor(request => request.DurationMinutes)
            .InclusiveBetween(SessionRatings.MinimumDurationMinutes, SessionRatings.MaximumDurationMinutes);
    }
}
