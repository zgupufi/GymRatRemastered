using GymRatService.Common.Enums;

namespace GymRatService.Common.DTOs.Exercises;

public sealed record SaveCustomExerciseRequest(
    string? Name,
    MuscleGroup? MainMuscle,
    Equipment? Equipment,
    string? Note,
    string? YoutubeLink);
