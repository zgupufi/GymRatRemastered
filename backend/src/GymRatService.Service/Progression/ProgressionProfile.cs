namespace GymRatService.Service.Progression;

public sealed record ProgressionProfile(int MaximumStepsUp, decimal MaximumMultiStepIncreaseFraction, int ExtraFlatSessions);
