namespace GymRatService.Common.DTOs.Sessions;

public sealed record SaveSessionRatingRequest(int? SessionRpe, int? DurationMinutes = null);
