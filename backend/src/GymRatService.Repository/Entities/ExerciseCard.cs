using GymRatService.Common.Enums;

namespace GymRatService.Repository.Entities;

public class ExerciseCard
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public MuscleGroup MainMuscle { get; set; }

    public Equipment Equipment { get; set; }

    public Difficulty? Difficulty { get; set; } = GymRatService.Common.Enums.Difficulty.Beginner;

    public MovementPattern? MovementPattern { get; set; } = GymRatService.Common.Enums.MovementPattern.Push;

    public string? YoutubeLink { get; set; }

    public Guid? OwnerId { get; set; }

    public string? NormalizedName { get; set; }

    public string? Note { get; set; }

    public DateTimeOffset? ArchivedAt { get; set; }

    public List<ExerciseSecondaryMuscle> SecondaryMuscles { get; set; } = [];

    public List<ExerciseTranslation> Translations { get; set; } = [];
}
