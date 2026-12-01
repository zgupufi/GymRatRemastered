using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class TrainingLoadCalculator
{
    private const decimal SecondsPerMinute = 60m;

    public static TrainingLoadState Calculate(
        IReadOnlyList<TrainingLoadSession> sessions,
        bool hasHistoryBeforeBaseline,
        DateTimeOffset asOf,
        TrainingLoadSettings settings)
    {
        var baselineSessions = sessions
            .Where(session => IsWithin(session.StartedAt, asOf, settings.BaselineWindow))
            .OrderBy(session => session.StartedAt)
            .ThenBy(session => session.SessionId)
            .ToList();
        var recentSessions = baselineSessions
            .Where(session => IsWithin(session.StartedAt, asOf, settings.RecentWindow))
            .ToList();
        var loads = baselineSessions.Select(session => Load(session, settings)).ToList();
        var recent = Window(loads.Where(load => IsWithin(load.StartedAt, asOf, settings.RecentWindow)).ToList(), recentSessions, settings);
        var baseline = Window(loads, baselineSessions, settings);
        var activeWeeks = baselineSessions
            .Select(session => (asOf - session.StartedAt).Ticks / settings.RecentWindow.Ticks)
            .Distinct()
            .Count();

        return new TrainingLoadState(
            asOf,
            recent,
            baseline,
            Compare(recent, baseline, hasHistoryBeforeBaseline, activeWeeks, settings),
            loads,
            ExerciseFailures(baselineSessions, recentSessions, settings));
    }

    private static bool IsWithin(DateTimeOffset startedAt, DateTimeOffset asOf, TimeSpan window) =>
        startedAt > asOf - window && startedAt <= asOf;

    private static SessionLoad Load(TrainingLoadSession session, TrainingLoadSettings settings)
    {
        var durationSeconds = SessionDuration.Effective(
            session.RecordedDurationSeconds, session.DurationOverrideSeconds, settings.SessionRating);

        return new SessionLoad(
            session.SessionId,
            session.StartedAt,
            session.SessionRpe,
            durationSeconds,
            session.SessionRpe * durationSeconds / SecondsPerMinute,
            Count(session.Sets, settings));
    }

    private static LoadWindow Window(
        IReadOnlyList<SessionLoad> loads,
        IReadOnlyList<TrainingLoadSession> sessions,
        TrainingLoadSettings settings)
    {
        var known = loads.Where(load => load.Load is not null).ToList();

        return new LoadWindow(
            loads.Count,
            loads.Count(load => load.SessionRpe is null),
            loads.Count(load => load.DurationSeconds is null),
            known.Count,
            loads.Count > 0 && known.Count == 0 ? null : known.Sum(load => load.Load.GetValueOrDefault()),
            Count(sessions.SelectMany(session => session.Sets), settings));
    }

    private static FailureCount Count(IEnumerable<TrainingLoadSet> sets, TrainingLoadSettings settings)
    {
        var all = sets.ToList();

        return new FailureCount(
            all.Count,
            all.Count(set => set.RepsInReserve == settings.FailureRepsInReserve),
            all.Count(set => set.RepsInReserve is null));
    }

    private static List<ExerciseFailureCount> ExerciseFailures(
        IReadOnlyList<TrainingLoadSession> baselineSessions,
        IReadOnlyList<TrainingLoadSession> recentSessions,
        TrainingLoadSettings settings)
    {
        var recentByExercise = recentSessions.SelectMany(session => session.Sets).ToLookup(set => set.ExerciseId);

        return baselineSessions
            .SelectMany(session => session.Sets)
            .GroupBy(set => set.ExerciseId)
            .OrderBy(group => group.Key)
            .Select(group => new ExerciseFailureCount(
                group.Key,
                Count(recentByExercise[group.Key], settings),
                Count(group, settings)))
            .ToList();
    }

    private static LoadComparison Compare(
        LoadWindow recent,
        LoadWindow baseline,
        bool hasHistoryBeforeBaseline,
        int activeWeeks,
        TrainingLoadSettings settings)
    {
        if (!hasHistoryBeforeBaseline)
        {
            return Unavailable(TrainingLoadComparisonStatus.ShortHistory);
        }

        if (activeWeeks < settings.MinimumActiveBaselineWeeks)
        {
            return Unavailable(TrainingLoadComparisonStatus.TooFewActiveWeeks);
        }

        if (EstimatedLoad(recent, settings) is not { } recentLoad)
        {
            return Unavailable(TrainingLoadComparisonStatus.LowRecentCoverage);
        }

        if (EstimatedLoad(baseline, settings) is not { } baselineLoad)
        {
            return Unavailable(TrainingLoadComparisonStatus.LowBaselineCoverage);
        }

        var averageLoad = baselineLoad * settings.RecentWindow.Ticks / settings.BaselineWindow.Ticks;

        return averageLoad == 0
            ? Unavailable(TrainingLoadComparisonStatus.NoBaselineLoad)
            : new LoadComparison(TrainingLoadComparisonStatus.Available, recentLoad, averageLoad, recentLoad / averageLoad);
    }

    private static decimal? EstimatedLoad(LoadWindow window, TrainingLoadSettings settings)
    {
        if (window.SessionCount == 0)
        {
            return 0;
        }

        if (window.SessionsWithLoad == 0 || window.SessionsWithLoad < window.SessionCount * settings.MinimumKnownLoadShare)
        {
            return null;
        }

        return window.KnownLoad * window.SessionCount / window.SessionsWithLoad;
    }

    private static LoadComparison Unavailable(TrainingLoadComparisonStatus status) => new(status, null, null, null);
}
