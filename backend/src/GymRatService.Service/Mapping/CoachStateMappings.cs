using System.Globalization;
using GymRatService.Common.DTOs.Coach;
using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.Service.Mapping;

internal static class CoachStateMappings
{
    public static CoachWorkoutStateDto ToCoachState(
        this WorkoutInsights insights,
        TrainingLoadSettings loadSettings,
        CoachStateSettings settings,
        IReadOnlyDictionary<Guid, CoachProposalOptionsDto> proposals,
        IReadOnlyDictionary<Guid, string> names,
        IReadOnlyDictionary<Guid, IReadOnlyList<CoachRecentCardDto>> recentCards,
        WeightUnit unit)
    {
        var load = insights.TrainingLoad;
        var failures = load.ExerciseFailures.ToDictionary(entry => entry.ExerciseId);
        var none = new FailureCount(0, 0, 0);

        return new CoachWorkoutStateDto(
            insights.Exercises
                .Select(insight =>
                {
                    var counted = failures.GetValueOrDefault(insight.Target.ExerciseId);

                    return new CoachExerciseStateDto(
                        names.GetValueOrDefault(insight.Target.ExerciseId, string.Empty),
                        insight.Target.ToCoachTarget(),
                        insight.DeloadTrigger?.ToString(),
                        insight.Trend.ToCoachDto(unit),
                        new CoachExerciseFailuresDto(
                            (counted?.Recent ?? none).ToCoachDto(),
                            (counted?.Baseline ?? none).ToCoachDto()),
                        proposals.GetValueOrDefault(insight.Target.ExerciseId),
                        recentCards.GetValueOrDefault(insight.Target.ExerciseId));
                })
                .ToList(),
            load.ToCoachDto(loadSettings, settings));
    }

    private static ExerciseTargetDto ToCoachTarget(this ExerciseTargetDto target) => target with
    {
        SetAdjustment = null,
        ConfidenceReasons = NullWhenEmpty(target.ConfidenceReasons),
        ReasonDetails = NullWhenEmpty(target.ReasonDetails),
        Modifiers = NullWhenEmpty(target.Modifiers),
    };

    private static CoachTrendDto ToCoachDto(this TrendSummary summary, WeightUnit unit) => new(
        summary.Trend.ToString(),
        NullWhenEmpty(summary.Evidence.Select(evidence => evidence.ToString()).ToList()),
        summary.ComparableExposureCount,
        NullWhenEmpty(summary.EvidenceExposuresOldestFirst.Select(entry => Describe(entry, unit)).ToList()),
        summary.RestartedAt is { } restartedAt ? DateOnly.FromDateTime(restartedAt.UtcDateTime) : null);

    private static string Describe(DatedExposure entry, WeightUnit unit)
    {
        var exposure = entry.Exposure;
        var effort = exposure.TypicalRepsInReserve is { } reserve
            ? string.Create(CultureInfo.InvariantCulture, $" RIR{reserve}")
            : string.Empty;

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{entry.StartedAt.UtcDateTime:yyyy-MM-dd} {WeightUnitConversion.FromKilograms(exposure.WeightKg, unit):0.##}{WeightUnitConversion.Symbol(unit)} {exposure.TypicalReps}reps{effort} {exposure.SetCount}sets");
    }

    private static IReadOnlyList<T>? NullWhenEmpty<T>(IReadOnlyList<T>? items) => items is { Count: > 0 } ? items : null;

    private static CoachFailureCountDto ToCoachDto(this FailureCount count) =>
        new(count.SetCount, count.FailureSetCount, count.SetsWithoutEffortCount > 0 ? count.SetsWithoutEffortCount : null,
            count.EarlyLimitSessionCount > 0 ? count.EarlyLimitSessionCount : null);

    private static CoachTrainingLoadDto ToCoachDto(
        this TrainingLoadState load, TrainingLoadSettings loadSettings, CoachStateSettings settings) => new(
        load.Recent.ToCoachDto(loadSettings.RecentWindow, settings),
        load.Baseline.ToCoachDto(loadSettings.BaselineWindow, settings),
        load.Comparison.Status.ToString(),
        Round(load.Comparison.EstimatedRecentLoad, settings.LoadDecimals),
        Round(load.Comparison.EstimatedBaselineAverageLoad, settings.LoadDecimals),
        Round(load.Comparison.RecentToBaselineRatio, settings.RatioDecimals));

    private static CoachLoadWindowDto ToCoachDto(this LoadWindow window, TimeSpan length, CoachStateSettings settings) => new(
        length.Days,
        window.SessionCount,
        window.SessionsWithoutRpe,
        window.SessionsWithoutDuration,
        window.SessionsWithLoad,
        Round(window.KnownLoad, settings.LoadDecimals),
        window.Failures.ToCoachDto());

    private static decimal? Round(decimal? value, int decimals) =>
        value is { } number ? Math.Round(number, decimals, MidpointRounding.AwayFromZero) : null;
}
