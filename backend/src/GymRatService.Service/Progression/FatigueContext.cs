namespace GymRatService.Service.Progression;

public sealed record FatigueContext(bool HasRisingLoad, bool HasRepeatedFailures)
{
    public static FatigueContext None { get; } = new(false, false);

    public bool IsPresent => HasRisingLoad || HasRepeatedFailures;

    public static FatigueContext From(TrainingLoadState load, Guid exerciseId) =>
        From(load, exerciseId, FatigueSettings.Default);

    public static FatigueContext From(TrainingLoadState load, Guid exerciseId, FatigueSettings settings) =>
        From(load, exerciseId, 1, settings);

    public static FatigueContext From(TrainingLoadState load, Guid exerciseId, int repsInReserveMin) =>
        From(load, exerciseId, repsInReserveMin, FatigueSettings.Default);

    public static FatigueContext From(TrainingLoadState load, Guid exerciseId, int repsInReserveMin, FatigueSettings settings) => new(
        load.Comparison.RecentToBaselineRatio >= settings.RisingLoadRatio,
        load.ExerciseFailures.Any(failures =>
            failures.ExerciseId == exerciseId
            && ((repsInReserveMin > 0 && failures.Recent.FailureSetCount >= settings.RepeatedFailureSets)
                || failures.Recent.EarlyLimitSessionCount >= settings.RepeatedEarlyLimitSessions
                || failures.EarlyLimitInLatestSessions >= settings.RepeatedEarlyLimitSessions)));
}
