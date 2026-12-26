using GymRatService.Common.DTOs.Coach;
using GymRatService.Common.Enums;

namespace GymRatService.Common.DTOs.Export;

public sealed record ExportCoachSuggestionDto(
    Guid Id,
    SuggestionKind Kind,
    Guid WorkoutId,
    string WorkoutName,
    Guid? ExerciseId,
    string ExerciseName,
    int? TargetSets,
    int? RepsMin,
    int? RepsMax,
    decimal? WeightStepKg,
    int? BeforeTargetSets,
    int? BeforeRepsMin,
    int? BeforeRepsMax,
    decimal? BeforeWeightStepKg,
    string Rationale,
    SuggestionStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt,
    int? RirMin,
    int? RirMax,
    int? BeforeRirMin,
    int? BeforeRirMax,
    Guid? NewExerciseId,
    string? NewExerciseName,
    CoachProposalBasis? Basis,
    CoachPattern? Pattern,
    CoachEvidenceDto? Evidence,
    string? UserMessage,
    IReadOnlyList<SuggestionExerciseSnapshot>? BeforeExercises = null,
    IReadOnlyList<SuggestionExerciseSnapshot>? AfterExercises = null,
    decimal? BeforeEffectiveWeightStepKg = null);
