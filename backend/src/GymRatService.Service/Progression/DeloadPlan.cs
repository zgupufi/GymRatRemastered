namespace GymRatService.Service.Progression;

public sealed record DeloadPlan(ProgressionTarget Target, int Sets, ProgressionSettings Settings);
