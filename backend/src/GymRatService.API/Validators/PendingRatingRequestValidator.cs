using FluentValidation;
using GymRatService.Common.Constants;
using GymRatService.Common.DTOs.Sessions;

namespace GymRatService.API.Validators;

public class PendingRatingRequestValidator : AbstractValidator<PendingRatingRequest>
{
    public PendingRatingRequestValidator()
    {
        RuleFor(request => request.SkippedSessionIds.Count)
            .LessThanOrEqualTo(SessionRatings.MaximumSkippedSessions)
            .OverridePropertyName(nameof(PendingRatingRequest.SkippedSessionIds));
    }
}
