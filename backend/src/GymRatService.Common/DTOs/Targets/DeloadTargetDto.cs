namespace GymRatService.Common.DTOs.Targets;

public sealed record DeloadTargetDto(Guid Id, DateTimeOffset? EndsAt, bool StartsNextSession, int? RirMin = null, int? RirMax = null);
