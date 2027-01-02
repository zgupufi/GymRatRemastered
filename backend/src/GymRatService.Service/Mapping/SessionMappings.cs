using GymRatService.Common.DTOs.Sessions;
using GymRatService.Repository.Entities;
using GymRatService.Service.Progression;

namespace GymRatService.Service.Mapping;

internal static class SessionMappings
{
    public static SessionSetDto ToDto(this SessionSet set) => new(set.SetNumber, set.Reps, set.WeightKg, set.RepsInReserve);

    public static bool ReachedLimitEarly(this SessionSet set) =>
        set is { PlannedSets: { } plannedSets, PlannedRepsMin: { } repsMin, PlannedRirMin: { } rirMin }
        && EarlyLimitCalculator.Reached(new EarlyLimitSnapshot(plannedSets, repsMin, rirMin), set.SetNumber, set.Reps, set.RepsInReserve);

    public static LoggedSet ToLoggedSet(this SessionSet set) => new(set.Reps, set.WeightKg, set.RepsInReserve);

    public static TrainingLoadSession ToTrainingLoadSession(this WorkoutSession session) => new(
        session.Id,
        session.StartedAt,
        session.SessionRpe,
        session.DurationSeconds,
        session.DurationOverrideSeconds,
        session.Sets.Select(set => new TrainingLoadSet(set.ExerciseId, set.RepsInReserve, set.HitLimitEarly)).ToList());

    public static ActiveSessionDto ToActiveSessionDto(this WorkoutSession session) => new(
        session.Id,
        session.WorkoutId,
        session.StartedAt,
        session.Readiness,
        session.Sets
            .GroupBy(set => set.ExerciseId)
            .Select(group => new LastSessionExerciseDto(
                group.Key,
                group.OrderBy(set => set.SetNumber).Select(set => set.ToDto()).ToList()))
            .ToList());

    public static LastSessionDto ToLastSessionDto(this WorkoutSession session) => new(
        session.Id,
        session.StartedAt,
        session.DurationSeconds,
        session.Sets
            .GroupBy(set => set.ExerciseId)
            .Select(group => new LastSessionExerciseDto(
                group.Key,
                group.OrderBy(set => set.SetNumber).Select(set => set.ToDto()).ToList()))
            .ToList());
}
