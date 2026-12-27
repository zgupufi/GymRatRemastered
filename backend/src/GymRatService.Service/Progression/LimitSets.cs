namespace GymRatService.Service.Progression;

internal static class LimitSets
{
    public static bool IsLimit(ProgressionSettings settings, LoggedSet set) =>
        set.RepsInReserve is { } left
            ? left < SetScoringSettings.Default.MaximumRepsInReserve
                && (set.WeightKg > 0 || left <= 0)
                && set.Reps + left < settings.RepsMin + settings.RirMin
            : set.WeightKg > 0 && set.Reps < settings.RepsMin;
}
