namespace GymRatService.Service.Progression;

public sealed record DatedExposure(DateTimeOffset StartedAt, TrendExposure Exposure);
