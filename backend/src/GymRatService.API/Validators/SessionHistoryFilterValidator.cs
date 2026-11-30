using FluentValidation;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.Filtering;

namespace GymRatService.API.Validators;

public sealed class SessionHistoryFilterValidator : AbstractValidator<SessionHistoryFilter>
{
    public SessionHistoryFilterValidator()
    {
        RuleFor(filter => filter.To)
            .GreaterThan(filter => filter.From)
            .When(filter => filter.From is not null && filter.To is not null);

        // The surrounding dates keep time-zone conversion in DateTimeOffset's supported range.
        RuleFor(filter => filter.From).ExclusiveBetween(DateOnly.MinValue, DateOnly.MaxValue);
        RuleFor(filter => filter.To).ExclusiveBetween(DateOnly.MinValue, DateOnly.MaxValue);

        RuleFor(filter => filter.TimeZone)
            .MaximumLength(100)
            .Must(id => TimeZoneInfo.TryFindSystemTimeZoneById(id!, out _))
            .When(filter => !string.IsNullOrEmpty(filter.TimeZone));

        RuleFor(filter => filter.Pagination.Page).InclusiveBetween(1, int.MaxValue / PaginationFilter.MaximumPageSize);
        RuleFor(filter => filter.Pagination.PageSize).InclusiveBetween(1, PaginationFilter.MaximumPageSize);
    }
}
