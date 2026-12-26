using GymRatService.Common.Enums;

namespace GymRatService.Repository.Search;

public sealed record ExerciseSearchCandidate(
    Guid Id,
    IReadOnlyList<string> Names,
    string DisplayName,
    IReadOnlyList<string> SearchTerms,
    Equipment Equipment,
    MuscleGroup MainMuscle,
    IReadOnlyList<Muscle> SecondaryMuscles);
