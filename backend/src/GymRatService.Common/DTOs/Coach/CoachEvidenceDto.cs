using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.Enums;

namespace GymRatService.Common.DTOs.Coach;

public sealed record CoachEvidenceDto(
    int ComparableSessions,
    bool RepeatedDeclines,
    int FailureSets,
    int SetsWithEffort,
    int FailureWindowDays,
    bool RisingLoad,
    StrengthConfidence? Confidence,
    DeloadOfferDto? Deload = null,
    bool JointAche = false);
