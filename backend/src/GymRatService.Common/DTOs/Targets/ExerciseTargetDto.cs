using GymRatService.Common.Enums;

namespace GymRatService.Common.DTOs.Targets;

public sealed record ExerciseTargetDto(
    int Order,
    Guid ExerciseId,
    int Sets,
    int RepsMin,
    int RepsMax,
    decimal? WeightKg,
    int Reps,
    ProgressionReason Reason,
    decimal? LastWeightKg,
    IReadOnlyList<int> LastReps,
    StrengthConfidence? Confidence = null,
    StrengthEstimateBasis? EstimateBasis = null,
    IReadOnlyList<StrengthConfidenceReason>? ConfidenceReasons = null,
    IReadOnlyList<TargetReasonDetail>? ReasonDetails = null,
    SetAdjustmentDto? SetAdjustment = null,
    int? PlannedSets = null,
    DateTimeOffset? ReliefEndsAt = null,
    DeloadTargetDto? Deload = null,
    DeloadOfferDto? DeloadOffer = null,
    IReadOnlyList<TargetModifier>? Modifiers = null,
    int? AdjustedRirMin = null,
    int? AdjustedRirMax = null,
    decimal? WeightStepKg = null,
    bool IsAssisted = false);
