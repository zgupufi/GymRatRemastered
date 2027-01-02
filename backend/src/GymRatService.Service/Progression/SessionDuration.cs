namespace GymRatService.Service.Progression;

public static class SessionDuration
{
    public static bool NeedsCheck(int recordedSeconds, SessionRatingSettings settings) =>
        recordedSeconds > settings.MaximumTrustedDuration.TotalSeconds;

    public static int? Effective(int? recordedSeconds, int? overrideSeconds, SessionRatingSettings settings)
    {
        if (overrideSeconds is not null)
        {
            return overrideSeconds;
        }

        return recordedSeconds is { } recorded && !NeedsCheck(recorded, settings) ? recorded : null;
    }
}
