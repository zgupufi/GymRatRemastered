namespace GymRatService.Service.Progression;

public sealed record ExerciseClassProfile(BodyRegion Region, ExerciseMechanic Mechanic)
{
    public static ExerciseClassProfile Neutral { get; } = new(BodyRegion.Unknown, ExerciseMechanic.Unknown);
}
