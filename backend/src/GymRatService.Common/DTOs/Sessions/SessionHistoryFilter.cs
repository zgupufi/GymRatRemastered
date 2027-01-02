using GymRatService.Common.Filtering;

namespace GymRatService.Common.DTOs.Sessions;

public sealed class SessionHistoryFilter
{
    public DateOnly? From { get; set; }

    public DateOnly? To { get; set; }

    public string? TimeZone { get; set; }

    public PaginationFilter Pagination { get; set; } = new();
}
