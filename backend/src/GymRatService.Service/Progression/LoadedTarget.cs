using GymRatService.Common.DTOs.Targets;
using GymRatService.Repository.Entities;

namespace GymRatService.Service.Progression;

public sealed record LoadedTarget(
    WorkoutExercise Entry,
    StrengthState State,
    DeloadTimeline Deloads,
    ProgressionRules Rules,
    bool HasRepeatedJointAche,
    ExerciseTargetDto Target);
