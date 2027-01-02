using GymRatService.Common.Enums;

namespace GymRatService.Common.DTOs.Users;

public sealed record UserProfileDto(
    Guid Id,
    string FirstName,
    string? LastName,
    string Email,
    WeightUnit WeightUnit,
    int DefaultRestTimeSeconds,
    TrainingLevel? TrainingLevel);
