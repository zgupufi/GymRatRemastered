using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record RollingEstimate(decimal ValueKg, StrengthEstimateBasis Basis, bool IsLowerBound);
