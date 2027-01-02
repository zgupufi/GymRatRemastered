using GymRatService.Common.DTOs.Coach;

namespace GymRatService.Service.Mapping;

internal sealed record PlacedExercise(SuggestionExerciseSnapshot Snapshot, int Position);
