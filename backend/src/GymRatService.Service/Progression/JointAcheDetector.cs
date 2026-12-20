namespace GymRatService.Service.Progression;

public static class JointAcheDetector
{
    public static bool IsRepeated(IReadOnlyList<ExerciseSession> sessions, DateTimeOffset? since) =>
        IsRepeated(sessions, since, JointAcheSettings.Default);

    public static bool IsRepeated(IReadOnlyList<ExerciseSession> sessions, DateTimeOffset? since, JointAcheSettings settings) =>
        sessions
            .Where(session => since is not { } restart || session.StartedAt >= restart)
            .OrderByDescending(session => session.StartedAt)
            .Take(settings.RecentSessions)
            .Count(session => session.HadJointAche) >= settings.FlaggedSessions;
}
