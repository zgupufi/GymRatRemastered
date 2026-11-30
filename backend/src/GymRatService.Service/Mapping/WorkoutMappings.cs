using GymRatService.Common.DTOs.Workouts;
using GymRatService.Repository.Entities;

namespace GymRatService.Service.Mapping;

internal static class WorkoutMappings
{
    public static bool CanRetainArchivedExercises(this Workout workout, IReadOnlyList<ExerciseCard> cards, IReadOnlyList<Guid> requestedIds) =>
        cards.Where(exercise => exercise.ArchivedAt.HasValue).All(exercise =>
            requestedIds.Count(id => id == exercise.Id) <= workout.Exercises.Count(entry => entry.ExerciseId == exercise.Id));

    public static WorkoutSummaryDto ToSummaryDto(this Workout workout) => new(
        workout.Id,
        workout.Name,
        workout.Exercises.Count,
        workout.Exercises
            .OrderBy(entry => entry.Position)
            .Select(entry => entry.Exercise)
            .OfType<ExerciseCard>()
            .Select(exercise => exercise.MainMuscle.ToString())
            .Distinct()
            .ToList());

    public static WorkoutDto ToDto(this Workout workout) => new(
        workout.Id,
        workout.Name,
        workout.Exercises
            .OrderBy(entry => entry.Position)
            .Where(entry => entry.Exercise is not null)
            .Select((entry, index) => new WorkoutExerciseDto(
                index + 1,
                entry.TargetSets,
                entry.RepsMin,
                entry.RepsMax,
                entry.RirMin,
                entry.RirMax,
                entry.WeightStepKg,
                entry.Exercise!.ToDto()))
            .ToList());
}
