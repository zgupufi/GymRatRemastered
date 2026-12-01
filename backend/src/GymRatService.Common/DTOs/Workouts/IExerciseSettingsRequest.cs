namespace GymRatService.Common.DTOs.Workouts;

public interface IExerciseSettingsRequest
{
    Guid ExerciseId { get; }

    int TargetSets { get; }

    int? RepsMin { get; }

    int? RepsMax { get; }

    decimal? WeightStepKg { get; }
}
