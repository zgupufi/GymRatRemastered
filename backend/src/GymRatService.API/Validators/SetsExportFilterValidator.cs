using FluentValidation;
using GymRatService.Common.Filtering;

namespace GymRatService.API.Validators;

public class SetsExportFilterValidator : AbstractValidator<SetsExportFilter>
{
    private const int MaximumTimeZoneLength = 100;

    public SetsExportFilterValidator()
    {
        RuleFor(filter => filter.TimeZone)
            .MaximumLength(MaximumTimeZoneLength)
            .Must(timeZone => TimeZoneInfo.TryFindSystemTimeZoneById(timeZone!, out _))
            .When(filter => !string.IsNullOrEmpty(filter.TimeZone));
    }
}
