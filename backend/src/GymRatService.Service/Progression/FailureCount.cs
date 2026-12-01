namespace GymRatService.Service.Progression;

public sealed record FailureCount(int SetCount, int FailureSetCount, int SetsWithoutEffortCount);
