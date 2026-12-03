namespace GymRatService.Service.Progression;

public sealed record ReliefPlan(ProgressionTarget Target, int Sets, DateTimeOffset? EndsAt);
