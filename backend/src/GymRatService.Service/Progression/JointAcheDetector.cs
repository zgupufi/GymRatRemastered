namespace GymRatService.Service.Progression;

public static class JointAcheDetector
{
    public static bool IsRepeated(IReadOnlyList<ExerciseSession> sessions, DateTimeOffset? since) =>
        IsRepeated(sessions, since, JointAcheSettings.Default);

    public static bool IsRepeated(IReadOnlyList<ExerciseSession> sessions, DateTimeOffset? since, JointAcheSettings settings, DateTimeOffset? asOf = null) =>
        sessions
            .Where(session => since is not { } restart || session.StartedAt >= restart)
            .Where(session => asOf is not { } now || session.StartedAt > now - settings.Lifetime)
            .GroupBy(session => DateOnly.FromDateTime(session.StartedAt.UtcDateTime))
            .OrderByDescending(day => day.Key)
            .Take(settings.RecentSessions)
            .Count(day => day.Any(session => session.HadJointAche)) >= settings.FlaggedSessions;
}
