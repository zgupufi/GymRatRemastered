using GymRatService.Common.Enums;

namespace GymRatService.Common.DTOs.Targets;

public sealed record DeloadOfferDto(
    DeloadTrigger Trigger,
    int Sets,
    decimal? WeightKg,
    int Reps,
    int RirMin,
    int RirMax,
    bool? WithoutLighterWeek = null);
