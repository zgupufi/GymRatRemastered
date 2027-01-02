using FluentValidation;
using GymRatService.Common.Constants;
using FluentValidation.Results;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.DTOs.Targets;
using GymRatService.Common.Enums;
using GymRatService.Common.Filtering;
using GymRatService.Common.Errors;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Mapping;
using GymRatService.Service.Progression;

namespace GymRatService.Service.Services;

public class SessionsService(
    ISessionsRepository sessionsRepository,
    IWorkoutsRepository workoutsRepository,
    IExerciseCardsRepository exerciseCardsRepository,
    IDeloadsRepository deloadsRepository,
    IUsersRepository usersRepository,
    IAbandonedSessionsService abandonedSessions,
    ITrainingLoadService trainingLoadService,
    TimeProvider timeProvider) : ISessionsService
{
    private const int HistorySessionCount = 5;

    private const int StartSessionAttempts = 3;

    private static readonly TimeSpan RecoveredSessionMaximumAge = TimeSpan.FromDays(30);

    public async Task<SessionHistoryDto> GetHistoryAsync(Guid userId, SessionHistoryFilter filter, CancellationToken cancellationToken)
    {
        await abandonedSessions.CloseAsync(userId, cancellationToken);

        var timeZone = ResolveTimeZone(filter.TimeZone);
        var (page, starts) = await sessionsRepository.GetHistoryAsync(
            userId, StartOfDayUtc(filter.From, timeZone), StartOfDayUtc(filter.To, timeZone), filter.Pagination, cancellationToken);
        var days = starts
            .GroupBy(start => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(start, timeZone).DateTime))
            .OrderBy(group => group.Key)
            .Select(group => new SessionHistoryDayDto(group.Key, group.Count()))
            .ToList();
        var items = page.Items
            .Select(row => new SessionSummaryDto(
                row.Id,
                row.WorkoutName,
                row.StartedAt,
                SessionDuration.Effective(row.DurationSeconds, row.DurationOverrideSeconds, SessionRatingSettings.Default)))
            .ToList();
        return new SessionHistoryDto(items, page.Page, page.PageSize, page.TotalCount, days);
    }

    public async Task<SessionDetailDto> GetFinishedSessionAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var session = await sessionsRepository.GetFinishedAsync(userId, id, cancellationToken)
            ?? throw new BusinessLogicException(ErrorCodes.SessionNotFound, id);

        var workoutName = session.WorkoutId is { } workoutId
            ? await workoutsRepository.GetNameAsync(userId, workoutId, cancellationToken)
            : null;

        return new SessionDetailDto(
            session.Id,
            workoutName ?? session.WorkoutName,
            session.StartedAt,
            SessionDuration.Effective(session.DurationSeconds, session.DurationOverrideSeconds, SessionRatingSettings.Default),
            session.Sets.OrderBy(set => set.Id).GroupBy(set => set.ExerciseId)
                .Select(group => new SessionDetailExerciseDto(
                    group.Key,
                    group.First().Exercise.Name,
                    group.OrderBy(set => set.SetNumber).Select(set => set.ToDto()).ToList()))
                .ToList());
    }

    public async Task CorrectSessionAsync(Guid userId, Guid id, CorrectSessionRequest request, CancellationToken cancellationToken)
    {
        var result = await sessionsRepository.CorrectFinishedAsync(userId, id, request.Sets, SessionMappings.ReachedLimitEarly, cancellationToken);
        if (result == SessionCorrectionResult.SessionNotFound)
        {
            throw new BusinessLogicException(ErrorCodes.SessionNotFound, id);
        }

        if (result == SessionCorrectionResult.SetNotFound)
        {
            throw new ValidationException([new ValidationFailure(nameof(request.Sets), "Each correction must identify a set in this session.")]);
        }
    }

    public async Task DeleteFinishedSessionAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var session = await sessionsRepository.GetFinishedAsync(userId, id, cancellationToken)
            ?? throw new BusinessLogicException(ErrorCodes.SessionNotFound, id);

        async Task ReleaseDeloadStartsAsync(CancellationToken token)
        {
            foreach (var exerciseId in session.Sets.Select(set => set.ExerciseId).Distinct())
            {
                await ReleaseDeloadStartAsync(userId, exerciseId, session.StartedAt, token);
            }
        }

        if (!await sessionsRepository.DeleteFinishedAsync(userId, id, ReleaseDeloadStartsAsync, cancellationToken))
        {
            throw new BusinessLogicException(ErrorCodes.SessionNotFound, id);
        }
    }

    private async Task ReleaseDeloadStartAsync(
        Guid userId, Guid exerciseId, DateTimeOffset removedStart, CancellationToken cancellationToken)
    {
        var deloads = await deloadsRepository.GetByExercisesAsync(userId, [exerciseId], cancellationToken);
        var started = deloads.FirstOrDefault(deload => deload.StartsAt == removedStart);
        if (started is null)
        {
            return;
        }

        var isEnded = started.Status == DeloadStatus.Ended;
        var endsAt = started.EndsAt.GetValueOrDefault();
        var nextStart = await sessionsRepository.GetFirstStartAsync(userId, exerciseId, started.AvailableFrom, endsAt, cancellationToken);
        var trainedSince = await sessionsRepository.GetFirstStartAsync(userId, exerciseId, endsAt, DateTimeOffset.MaxValue, cancellationToken) is not null;

        if (nextStart is { } startsAt)
        {
            var movedEnd = isEnded || trainedSince ? endsAt : startsAt + DeloadSettings.Default.Duration;
            await deloadsRepository.MoveStartAsync(started.Id, startsAt, movedEnd, cancellationToken);
        }
        else if (!isEnded && (trainedSince || deloads.Any(deload => deload.CreatedAt > started.CreatedAt)))
        {
            await deloadsRepository.ExpireStartedAsync(started.Id, timeProvider.GetUtcNow(), cancellationToken);
        }
        else
        {
            await deloadsRepository.ClearStartAsync(userId, exerciseId, removedStart, cancellationToken);
        }
    }

    private static TimeZoneInfo ResolveTimeZone(string? timeZone) =>
        string.IsNullOrEmpty(timeZone) ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(timeZone);

    private static DateTimeOffset? StartOfDayUtc(DateOnly? date, TimeZoneInfo timeZone)
    {
        if (date is not { } day)
        {
            return null;
        }

        var local = day.ToDateTime(TimeOnly.MinValue);
        while (timeZone.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }

        var offset = timeZone.IsAmbiguousTime(local) ? timeZone.GetAmbiguousTimeOffsets(local).Max() : timeZone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    public async Task<StartSessionResponse> StartSessionAsync(Guid userId, StartSessionRequest request, CancellationToken cancellationToken)
    {
        await abandonedSessions.CloseAsync(userId, cancellationToken);

        var workoutName = await workoutsRepository.GetNameAsync(userId, request.WorkoutId, cancellationToken)
            ?? throw new BusinessLogicException(ErrorCodes.WorkoutNotFound, request.WorkoutId);

        for (var attempt = 0; attempt < StartSessionAttempts; attempt++)
        {
            var now = timeProvider.GetUtcNow();
            var open = await sessionsRepository.GetOpenAsync(userId, cancellationToken);

            if (open is not null)
            {
                if (open.WorkoutId == request.WorkoutId && now - open.StartedAt < ActiveSessions.MaximumAge)
                {
                    return new StartSessionResponse(open.Id);
                }

                await CloseOpenSessionAsync(userId, open, now, false, cancellationToken);
            }

            var session = new WorkoutSession
            {
                UserId = userId,
                WorkoutId = request.WorkoutId,
                WorkoutName = workoutName,
                StartedAt = now,
            };

            if (await sessionsRepository.TryAddAsync(session, cancellationToken))
            {
                return new StartSessionResponse(session.Id);
            }

            if (await workoutsRepository.GetByIdAsync(request.WorkoutId, cancellationToken) is null)
            {
                throw new BusinessLogicException(ErrorCodes.WorkoutNotFound, request.WorkoutId);
            }
        }

        var existing = await sessionsRepository.GetOpenAsync(userId, cancellationToken);

        return existing is not null && existing.WorkoutId == request.WorkoutId
            ? new StartSessionResponse(existing.Id)
            : throw new InvalidOperationException("Could not start a session because another one was opened at the same time.");
    }

    private async Task<SessionCloseResult> CloseOpenSessionAsync(
        Guid userId, WorkoutSession session, DateTimeOffset now, bool endAtNow, CancellationToken cancellationToken) =>
        await sessionsRepository.CloseOpenAsync(
            userId,
            session.Id,
            (stored, setIds) => endAtNow && now - stored.StartedAt < ActiveSessions.MaximumAge
                ? (now, (int)Math.Max(0, (now - stored.StartedAt).TotalSeconds))
                : ActiveSessions.EndAtLastSet(stored, setIds, now),
            cancellationToken);

    public async Task<ActiveSessionDto> GetActiveSessionAsync(Guid userId, CancellationToken cancellationToken)
    {
        await abandonedSessions.CloseAsync(userId, cancellationToken);

        var session = await sessionsRepository.GetActiveAsync(userId, cancellationToken);

        return session is not null && timeProvider.GetUtcNow() - session.StartedAt < ActiveSessions.MaximumAge
            ? session.ToActiveSessionDto()
            : new ActiveSessionDto(null, null, null, null, []);
    }

    public async Task SaveReadinessAsync(Guid userId, Guid id, SaveReadinessRequest request, CancellationToken cancellationToken)
    {
        await abandonedSessions.CloseAsync(userId, cancellationToken);

        var session = await GetOpenSessionAsync(userId, id, cancellationToken);

        if (!await sessionsRepository.SetReadinessAsync(userId, session.Id, request.Readiness, cancellationToken))
        {
            await ThrowSessionNotOpenAsync(userId, id, cancellationToken);
        }
    }

    public async Task SaveExerciseSetsAsync(Guid userId, Guid id, Guid exerciseId, SaveExerciseSetsRequest request, CancellationToken cancellationToken)
    {
        var session = await GetOpenSessionAsync(userId, id, cancellationToken);

        var exercise = await GetVisibleExerciseAsync(userId, exerciseId, cancellationToken);
        if (exercise.ArchivedAt.HasValue &&
            request.Sets.Count > 0 &&
            session.Sets.All(set => set.ExerciseId != exerciseId) &&
            (session.WorkoutId is not { } workoutId ||
                await workoutsRepository.GetEntryAsync(userId, workoutId, exerciseId, cancellationToken) is null))
        {
            throw new BusinessLogicException(ErrorCodes.ExerciseNotFound, exerciseId);
        }

        var (snapshot, plannedRepsMin) = await EarlyLimitSnapshotOfAsync(userId, session, exerciseId, request.Target, cancellationToken);
        var sets = request.Sets
            .Select((set, index) => new SessionSet
            {
                SessionId = session.Id,
                ExerciseId = exerciseId,
                SetNumber = index + 1,
                Reps = set.Reps,
                WeightKg = set.WeightKg,
                RepsInReserve = set.RepsInReserve,
                TargetWeightKg = RoundWeight(request.Target?.WeightKg),
                TargetReps = request.Target?.Reps,
                TargetReason = request.Target?.Reason,
                PlannedSets = snapshot?.PlannedSets,
                PlannedRepsMin = plannedRepsMin,
                PlannedRirMin = snapshot?.RirMin,
            })
            .ToList();

        foreach (var set in sets)
        {
            set.HitLimitEarly = set.ReachedLimitEarly();
        }

        var result = await sessionsRepository.SaveSetsAsync(
            userId,
            session.Id,
            exerciseId,
            sets,
            request.PreviousSets,
            token => SyncDeloadWindowAsync(userId, exerciseId, session.StartedAt, sets.Count > 0, request.Target?.Reason, token),
            cancellationToken);

        if (result == SetsSaveResult.SessionNotOpen)
        {
            await ThrowSessionNotOpenAsync(userId, id, cancellationToken);
        }

        if (result == SetsSaveResult.SetsChanged)
        {
            throw new BusinessLogicException(ErrorCodes.SetsChanged, id);
        }
    }

    public async Task RecoverSessionAsync(Guid userId, RecoveredSessionRequest request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        var existing = await sessionsRepository.GetByIdAsync(request.SessionId, cancellationToken);
        if (existing is not null)
        {
            CheckRecoveredSessionRepeat(userId, existing, request);

            return;
        }

        if (request.StartedAt > now.AddMinutes(5) || request.StartedAt < now - RecoveredSessionMaximumAge)
        {
            throw new BusinessLogicException(ErrorCodes.RecoveredSessionOutOfRange, request.SessionId);
        }

        var workout = request.WorkoutId is { } workoutId ? await workoutsRepository.GetByIdAsync(workoutId, cancellationToken) : null;
        var owned = workout is not null && workout.UserId == userId ? workout : null;

        var session = new WorkoutSession
        {
            Id = request.SessionId,
            UserId = userId,
            WorkoutId = owned?.Id,
            WorkoutName = owned?.Name ?? request.WorkoutName?.Trim(),
            StartedAt = request.StartedAt,
        };

        var finishedAt = request.StartedAt + ActiveSessions.MaximumAge < now ? request.StartedAt + ActiveSessions.MaximumAge : now;
        session.FinishedAt = finishedAt < request.StartedAt ? request.StartedAt : finishedAt;

        foreach (var exercise in request.Exercises)
        {
            await GetVisibleExerciseAsync(userId, exercise.ExerciseId, cancellationToken);

            var (snapshot, plannedRepsMin) = await EarlyLimitSnapshotOfAsync(userId, session, exercise.ExerciseId, exercise.Target, cancellationToken);
            foreach (var (set, index) in exercise.Sets.Select((set, index) => (set, index)))
            {
                var stored = new SessionSet
                {
                    ExerciseId = exercise.ExerciseId,
                    SetNumber = index + 1,
                    Reps = set.Reps,
                    WeightKg = set.WeightKg,
                    RepsInReserve = set.RepsInReserve,
                    TargetWeightKg = RoundWeight(exercise.Target?.WeightKg),
                    TargetReps = exercise.Target?.Reps,
                    TargetReason = exercise.Target?.Reason,
                    PlannedSets = snapshot?.PlannedSets,
                    PlannedRepsMin = plannedRepsMin,
                    PlannedRirMin = snapshot?.RirMin,
                };
                stored.HitLimitEarly = stored.ReachedLimitEarly();
                session.Sets.Add(stored);
            }
        }

        var result = await sessionsRepository.AddRecoveredAsync(
            session,
            async token =>
            {
                foreach (var exercise in request.Exercises)
                {
                    await SyncDeloadWindowAsync(userId, exercise.ExerciseId, session.StartedAt, true, exercise.Target?.Reason, token);
                }
            },
            cancellationToken);

        if (result == RecoveredSessionResult.Exists)
        {
            var stored = await sessionsRepository.GetByIdAsync(request.SessionId, cancellationToken)
                ?? throw new BusinessLogicException(ErrorCodes.SessionNotFound, request.SessionId);
            CheckRecoveredSessionRepeat(userId, stored, request);
        }
    }

    private static void CheckRecoveredSessionRepeat(Guid userId, WorkoutSession stored, RecoveredSessionRequest request)
    {
        if (stored.UserId != userId)
        {
            throw new BusinessLogicException(ErrorCodes.SessionNotFound, request.SessionId);
        }

        var sameSets = stored.FinishedAt is not null
            && stored.Sets.Count == request.Exercises.Sum(exercise => exercise.Sets.Count)
            && request.Exercises.All(exercise => stored.Sets
                .Where(set => set.ExerciseId == exercise.ExerciseId)
                .OrderBy(set => set.SetNumber)
                .Select(set => (set.Reps, set.WeightKg, set.RepsInReserve))
                .SequenceEqual(exercise.Sets.Select(set => (set.Reps, set.WeightKg, set.RepsInReserve))));

        if (!sameSets)
        {
            throw new BusinessLogicException(ErrorCodes.SetsChanged, request.SessionId);
        }
    }

    public async Task SaveCorrectedSetsAsync(
        Guid userId, Guid id, Guid exerciseId, CorrectedSetsRequest request, CancellationToken cancellationToken)
    {
        var session = await sessionsRepository.GetByIdAsync(id, cancellationToken);
        if (session is null || session.UserId != userId)
        {
            throw new BusinessLogicException(ErrorCodes.SessionNotFound, id);
        }

        if (session.FinishedAt is null)
        {
            throw new BusinessLogicException(ErrorCodes.SessionNotFinished, id);
        }

        var exercise = await GetVisibleExerciseAsync(userId, exerciseId, cancellationToken);
        if (exercise.ArchivedAt.HasValue
            && request.Sets.Count > 0
            && session.Sets.All(set => set.ExerciseId != exerciseId)
            && (session.WorkoutId is not { } workoutId
                || await workoutsRepository.GetEntryAsync(userId, workoutId, exerciseId, cancellationToken) is null))
        {
            throw new BusinessLogicException(ErrorCodes.ExerciseNotFound, exerciseId);
        }

        var (snapshot, plannedRepsMin) = await EarlyLimitSnapshotOfAsync(userId, session, exerciseId, request.Target, cancellationToken);
        var template = new SessionSet
        {
            TargetWeightKg = RoundWeight(request.Target?.WeightKg),
            TargetReps = request.Target?.Reps,
            TargetReason = request.Target?.Reason,
            PlannedSets = snapshot?.PlannedSets,
            PlannedRepsMin = plannedRepsMin,
            PlannedRirMin = snapshot?.RirMin,
        };

        var result = await sessionsRepository.SaveCorrectedSetsAsync(
            userId,
            id,
            exerciseId,
            request.Sets,
            request.PreviousSets,
            template,
            SessionMappings.ReachedLimitEarly,
            async (wasEmpty, isEmpty, token) =>
            {
                if (wasEmpty && !isEmpty)
                {
                    await SyncDeloadWindowAsync(userId, exerciseId, session.StartedAt, true, null, token);
                }
                else if (!wasEmpty && isEmpty)
                {
                    await ReleaseDeloadStartAsync(userId, exerciseId, session.StartedAt, token);
                }
            },
            cancellationToken);

        switch (result)
        {
            case CorrectedSetsResult.SessionNotFound:
                throw new BusinessLogicException(ErrorCodes.SessionNotFound, id);
            case CorrectedSetsResult.SetsChanged:
                throw new BusinessLogicException(ErrorCodes.SetsChanged, id);
            case CorrectedSetsResult.LastSet:
                throw new BusinessLogicException(ErrorCodes.LastSetOfSession, id);
        }
    }

    private async Task<(EarlyLimitSnapshot? Snapshot, int? RepsMin)> EarlyLimitSnapshotOfAsync(
        Guid userId, WorkoutSession session, Guid exerciseId, ServedTargetRequest? target, CancellationToken cancellationToken)
    {
        if (session.WorkoutId is not { } workoutId)
        {
            return (null, null);
        }

        var entry = await workoutsRepository.GetEntryAsync(userId, workoutId, exerciseId, cancellationToken);

        if (entry is null)
        {
            return (null, null);
        }

        return ReliefReasons.Contains(target?.Reason)
            ? (null, entry.RepsMin)
            : (new EarlyLimitSnapshot(entry.TargetSets, entry.RepsMin, Math.Clamp(target?.RirMin ?? entry.RirMin, entry.RirMin, EffortZones.Maximum)), entry.RepsMin);
    }

    private async Task SyncDeloadWindowAsync(
        Guid userId, Guid exerciseId, DateTimeOffset sessionStartedAt, bool hasSets, ProgressionReason? servedReason, CancellationToken cancellationToken)
    {
        if (!hasSets)
        {
            await deloadsRepository.ClearStartAsync(userId, exerciseId, sessionStartedAt, cancellationToken);

            return;
        }

        if (servedReason == ProgressionReason.NoHistory)
        {
            await deloadsRepository.ExpirePendingAsync(userId, exerciseId, sessionStartedAt, cancellationToken);

            return;
        }

        var deload = DeloadSettings.Default;

        await deloadsRepository.StartPendingAsync(
            userId,
            exerciseId,
            sessionStartedAt,
            sessionStartedAt + deload.Duration,
            sessionStartedAt - deload.PendingLifetime,
            cancellationToken);
    }

    public async Task FinishSessionAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var session = await GetOpenSessionAsync(userId, id, cancellationToken);

        if (await CloseOpenSessionAsync(userId, session, timeProvider.GetUtcNow(), true, cancellationToken) == SessionCloseResult.NotOpen)
        {
            await ThrowSessionNotOpenAsync(userId, id, cancellationToken);
        }
    }

    public async Task<LastSessionDto> GetLastSessionAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken)
    {
        await abandonedSessions.CloseAsync(userId, cancellationToken);

        await GetOwnedWorkoutAsync(userId, workoutId, cancellationToken);

        var session = await sessionsRepository.GetLastFinishedAsync(userId, workoutId, cancellationToken);

        return session?.ToLastSessionDto() ?? new LastSessionDto(null, null, null, []);
    }

    public async Task<ExerciseProgressResponseDto> GetExerciseProgressAsync(Guid userId, Guid exerciseId, ProgressFilter filter, CancellationToken cancellationToken)
    {
        await abandonedSessions.CloseAsync(userId, cancellationToken);

        await GetVisibleExerciseAsync(userId, exerciseId, cancellationToken);

        var sets = await sessionsRepository.GetFinishedSetsAsync(userId, exerciseId, GetRangeStart(filter.Range, timeProvider.GetUtcNow()), cancellationToken);

        var timeZone = ResolveTimeZone(filter.TimeZone);

        if (AssistedExercises.Contains(exerciseId))
        {
            var assistedDays = sets
                .Select(set => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(set.Session!.StartedAt, timeZone).DateTime))
                .Distinct()
                .Count();

            return new ExerciseProgressResponseDto([], assistedDays, true);
        }

        var days = sets
            .GroupBy(set => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(set.Session!.StartedAt, timeZone).DateTime))
            .OrderBy(day => day.Key)
            .Select(day => (Date: day.Key, Estimate: ProgressEstimator.Estimate(
                day.GroupBy(set => set.SessionId)
                    .OrderBy(session => session.First().Session!.StartedAt)
                    .Select(session => (IReadOnlyList<LoggedSet>)session.OrderBy(set => set.SetNumber).Select(set => set.ToLoggedSet()).ToList())
                    .ToList(),
                StrengthStateSettings.Default)))
            .ToList();

        var points = days
            .Where(day => day.Estimate is not null)
            .Select(day => new ExerciseProgressDto(
                day.Date,
                new BestSetDto(day.Estimate!.BestSet.Reps, day.Estimate.BestSet.WeightKg),
                Math.Round(day.Estimate.ValueKg, 2),
                day.Estimate.IsLowConfidence))
            .ToList();

        return new ExerciseProgressResponseDto(points, days.Count - points.Count);
    }

    public async Task<IReadOnlyList<ExerciseTargetDto>> GetTargetsAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken) =>
        (await LoadTargetsAsync(userId, workoutId, cancellationToken)).Targets.Select(loaded => loaded.Target).ToList();

    public async Task<WorkoutInsights> GetTargetInsightsAsync(Guid userId, Guid workoutId, CancellationToken cancellationToken)
    {
        var (targets, load) = await LoadTargetsAsync(userId, workoutId, cancellationToken);

        return new WorkoutInsights(
            targets
                .Select(loaded => new TargetInsight(
                    loaded.Target,
                    AssistedExercises.Contains(loaded.Entry.ExerciseId)
                        ? new TrendSummary(StallTrend.NotEnoughData, [], 0, [])
                        : TrendSummarizer.Summarize(
                            ToProgressionSettings(loaded.Entry, loaded.Target.WeightStepKg ?? loaded.Entry.WeightStepKg),
                            loaded.State,
                            ReasonBeforeReadiness(loaded.Target),
                            CoachStateSettings.Default,
                            loaded.Rules),
                    loaded.Deloads.Current?.Trigger,
                    loaded.HasRepeatedJointAche))
                .ToList(),
            load);
    }

    private async Task<(IReadOnlyList<LoadedTarget> Targets, TrainingLoadState Load)> LoadTargetsAsync(
        Guid userId, Guid workoutId, CancellationToken cancellationToken)
    {
        await abandonedSessions.CloseAsync(userId, cancellationToken);

        var workout = await GetOwnedWorkoutAsync(userId, workoutId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var open = ActiveSessions.Current(await sessionsRepository.GetOpenAsync(userId, cancellationToken), now);
        var deloads = await LoadDeloadTimelinesAsync(userId, workout, open?.StartedAt ?? now, cancellationToken);
        var histories = await LoadExerciseSessionsAsync(userId, workout, cancellationToken);
        var states = ToStrengthStates(histories, deloads);
        var load = await trainingLoadService.GetTrainingLoadAsync(userId, cancellationToken);
        var readiness = open?.WorkoutId == workoutId ? open.Readiness : null;
        var user = await usersRepository.GetByIdAsync(userId, cancellationToken);
        var level = (user?.TrainingLevel).Effective();
        var unit = user?.WeightUnit ?? WeightUnit.Kilograms;

        var targets = workout.Exercises
            .OrderBy(entry => entry.Position)
            .Select((entry, index) =>
            {
                var timeline = deloads.GetValueOrDefault(entry.ExerciseId, DeloadTimeline.Empty);
                var fatigue = FatigueContext.From(load, entry.ExerciseId, entry.RirMin);
                var hasJointAche = JointAcheDetector.IsRepeated(histories[entry.ExerciseId], states[entry.ExerciseId].TrendRestartsAt, JointAcheSettings.Default, now);
                var rules = ProgressionRules.Default.PersonalisedFor(level, ClassOf(entry));
                var (state, isFirstInThisRange) = RepRangeScope.Scope(states[entry.ExerciseId], histories[entry.ExerciseId], entry.RepsMin, timeline.TrendRestartsAt, rules.RepRangeTolerance);
                var stepKg = EffectiveWeightStep(entry, histories[entry.ExerciseId], unit);

                return new LoadedTarget(entry, state, timeline, rules, hasJointAche, ToTargetDto(entry, stepKg, index + 1, state, isFirstInThisRange, timeline, open, readiness, fatigue, hasJointAche, rules, now));
            })
            .ToList();

        return (targets, load);
    }

    public async Task<IReadOnlyDictionary<Guid, StrengthState>> GetWorkoutStrengthStatesAsync(
        Guid userId, Guid workoutId, CancellationToken cancellationToken)
    {
        await abandonedSessions.CloseAsync(userId, cancellationToken);

        var workout = await GetOwnedWorkoutAsync(userId, workoutId, cancellationToken);

        var deloads = await LoadDeloadTimelinesAsync(userId, workout, timeProvider.GetUtcNow(), cancellationToken);

        return ToStrengthStates(await LoadExerciseSessionsAsync(userId, workout, cancellationToken), deloads);
    }

    private async Task<IReadOnlyDictionary<Guid, DeloadTimeline>> LoadDeloadTimelinesAsync(
        Guid userId, Workout workout, DateTimeOffset reference, CancellationToken cancellationToken)
    {
        var exerciseIds = workout.Exercises.Select(entry => entry.ExerciseId).Distinct().ToArray();
        if (exerciseIds.Length == 0)
        {
            return new Dictionary<Guid, DeloadTimeline>();
        }

        var deloads = await deloadsRepository.GetByExercisesAsync(userId, exerciseIds, cancellationToken);

        return deloads
            .GroupBy(deload => deload.ExerciseId)
            .ToDictionary(group => group.Key, group => DeloadTimeline.From(group.Select(deload => deload.ToRecord()).ToList(), reference));
    }

    private async Task<IReadOnlyDictionary<Guid, IReadOnlyList<ExerciseSession>>> LoadExerciseSessionsAsync(
        Guid userId, Workout workout, CancellationToken cancellationToken)
    {
        var exerciseIds = workout.Exercises.Select(entry => entry.ExerciseId).Distinct().ToArray();
        if (exerciseIds.Length == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<ExerciseSession>>();
        }

        var sets = await sessionsRepository.GetRecentSetsAsync(userId, exerciseIds, StrengthStateSettings.Default.LoadedSessions, cancellationToken);
        var aches = (await sessionsRepository.GetJointAchesAsync(userId, exerciseIds, cancellationToken))
            .Select(ache => (ache.SessionId, ache.ExerciseId))
            .ToHashSet();
        var byExercise = sets.ToLookup(set => set.ExerciseId);

        return exerciseIds.ToDictionary(
            id => id,
            id => MistypedSetFilter.Clean(
                byExercise[id]
                .GroupBy(set => set.SessionId)
                .Select(group => new ExerciseSession(
                    group.First().Session!.StartedAt,
                    group.OrderBy(set => set.SetNumber).Select(set => set.ToLoggedSet()).ToArray(),
                    group.Select(set => set.TargetReason).FirstOrDefault(reason => reason is not null),
                    aches.Contains((group.Key, id)),
                    group.Select(set => set.PlannedRepsMin).FirstOrDefault(range => range is not null)))
                .ToArray(),
                StrengthStateSettings.Default));
    }

    private static IReadOnlyDictionary<Guid, StrengthState> ToStrengthStates(
        IReadOnlyDictionary<Guid, IReadOnlyList<ExerciseSession>> histories, IReadOnlyDictionary<Guid, DeloadTimeline> deloads) =>
        histories.ToDictionary(
            history => history.Key,
            history => StrengthStateCalculator.Calculate(
                history.Value, StrengthStateSettings.Default, deloads.GetValueOrDefault(history.Key, DeloadTimeline.Empty).TrendRestartsAt));

    private static decimal EffectiveWeightStep(WorkoutExercise entry, IReadOnlyList<ExerciseSession> history, WeightUnit unit) =>
        entry.Exercise is { } exercise
            ? WeightStepLearner.Learn(
                exercise.Equipment,
                unit,
                history,
                entry.WeightStepChosenAt is { } chosenAt ? new ChosenWeightStep(entry.WeightStepKg, chosenAt) : null,
                WeightStepSettings.Default)
            : entry.WeightStepKg;

    private static ExerciseTargetDto ToTargetDto(
        WorkoutExercise entry,
        decimal weightStepKg,
        int order,
        StrengthState state,
        bool isFirstInThisRange,
        DeloadTimeline deloads,
        WorkoutSession? open,
        int? readiness,
        FatigueContext fatigue,
        bool hasJointAche,
        ProgressionRules rules,
        DateTimeOffset now)
    {
        if (AssistedExercises.Contains(entry.ExerciseId))
        {
            var assisted = AssistedProgression.Calculate(ToProgressionSettings(entry, weightStepKg), state, rules, open?.StartedAt ?? now);

            return new ExerciseTargetDto(
                order,
                entry.ExerciseId,
                entry.TargetSets,
                entry.RepsMin,
                entry.RepsMax,
                RoundWeight(assisted.WeightKg),
                assisted.Reps,
                assisted.Reason,
                assisted.LastWeightKg,
                assisted.LastReps,
                null,
                null,
                [],
                assisted.Details,
                null,
                entry.TargetSets,
                null,
                null,
                null,
                null,
                null,
                null,
                weightStepKg,
                true);
        }

        var settings = ToProgressionSettings(entry, weightStepKg);
        state = state.WithPlannedSets(entry.TargetSets);
        var asOf = open?.StartedAt ?? now;
        var isAfterBreak = ProgressionCalculator.IsAfterBreak(state, asOf, rules);
        var normal = ProgressionCalculator.AfterBreakIfAway(
            settings,
            state,
            isFirstInThisRange
                ? ProgressionCalculator.FirstInThisRange(settings, state, rules)
                : ProgressionCalculator.Calculate(settings, state, rules),
            asOf,
            rules);
        var current = deloads.Current;
        var startsNextSession = current is not null && open is not null && open.StartedAt < current.AvailableFrom;
        var deload = current is not null && !startsNextSession
            ? DeloadCalculator.Plan(settings, entry.TargetSets, state, normal, rules)
            : null;
        var relief = deload is not null
            ? new ReliefPlan(deload.Target, deload.Sets, current?.EndsAt)
            : isFirstInThisRange || isAfterBreak
                ? new ReliefPlan(normal, entry.TargetSets, null)
                : StallResponseCalculator.Apply(settings, entry.TargetSets, state, normal, asOf, rules);
        var offer = current is null && !isFirstInThisRange && !isAfterBreak
            ? ToDeloadOffer(settings, entry.TargetSets, state, normal, deloads.DeclinedAt, now, readiness, hasJointAche, rules, deloads.AcheDeclinedAt)
            : null;
        var modified = TargetModifierCalculator.Apply(
            deload?.Settings ?? settings, state, relief.Target, readiness, fatigue, offer is not null, rules, hasJointAche);
        var target = modified.Target;
        var isEffortRaised = modified.Modifiers.Contains(TargetModifier.ReadinessRaisedEffort);
        var hasHistory = target.Reason != ProgressionReason.NoHistory;
        var allowsHeavier = current is null
            && offer is null
            && !isAfterBreak
            && !modified.Modifiers.Contains(TargetModifier.JointAcheHeldWeight)
            && !ReliefReasons.Contains(target.Reason)
            && !target.Details.Contains(TargetReasonDetail.LoadReduced)
            && !target.Details.Contains(TargetReasonDetail.RepsBelowRange)
            && (!hasHistory || !rules.Readiness.IsLow(readiness));

        return new ExerciseTargetDto(
            order,
            entry.ExerciseId,
            relief.Sets,
            entry.RepsMin,
            entry.RepsMax,
            RoundWeight(target.WeightKg),
            target.Reps,
            target.Reason,
            target.LastWeightKg,
            target.LastReps,
            hasHistory ? (isAfterBreak ? StrengthConfidence.Low : state.Confidence) : null,
            state.Estimate?.Basis,
            hasHistory ? (isAfterBreak ? [StrengthConfidenceReason.LongBreak] : state.ConfidenceReasons) : [],
            target.Details,
            SetAdjustmentCalculator.Calculate(modified.Settings, deload?.Sets ?? entry.TargetSets, allowsHeavier && !isEffortRaised, target.Reps).ToDto(),
            entry.TargetSets,
            relief.EndsAt,
            current is null
                ? null
                : new DeloadTargetDto(current.Id, current.EndsAt, startsNextSession, deload?.Settings.RirMin, deload?.Settings.RirMax),
            offer,
            modified.Modifiers,
            isEffortRaised ? modified.Settings.RirMin : null,
            isEffortRaised ? modified.Settings.RirMax : null,
            weightStepKg);
    }

    private static decimal? RoundWeight(decimal? weightKg) =>
        weightKg is { } weight ? Math.Round(weight, 2, MidpointRounding.AwayFromZero) : null;

    private static ProgressionReason ReasonBeforeReadiness(ExerciseTargetDto target) =>
        target.Modifiers?.Contains(TargetModifier.ReadinessHeldWeight) == true ? ProgressionReason.IncreaseWeight : target.Reason;

    private static ExerciseClassProfile ClassOf(WorkoutExercise entry) =>
        entry.Exercise is { } exercise
            ? ExerciseClassifier.Classify(exercise.MainMuscle, exercise.MovementPattern)
            : ExerciseClassProfile.Neutral;

    private static ProgressionSettings ToProgressionSettings(WorkoutExercise entry, decimal weightStepKg) =>
        new(entry.RepsMin, entry.RepsMax, weightStepKg, entry.RirMin, entry.RirMax, entry.Exercise?.Equipment == Equipment.Bodyweight);

    private static DeloadOfferDto? ToDeloadOffer(
        ProgressionSettings settings,
        int plannedSets,
        StrengthState state,
        ProgressionTarget target,
        DateTimeOffset? declinedAt,
        DateTimeOffset now,
        int? readiness,
        bool hasJointAche,
        ProgressionRules rules,
        DateTimeOffset? acheDeclinedAt)
    {
        if (DeloadCalculator.Offer(settings, state, target, declinedAt, now, readiness, rules, hasRepeatedJointAche: hasJointAche, acheDeclinedAt: acheDeclinedAt, plannedSets: plannedSets) is not { } trigger
            || DeloadCalculator.Plan(settings, plannedSets, state, target, rules) is not { } plan)
        {
            return null;
        }

        var withoutLighterWeight = trigger == DeloadTrigger.StallAfterRelief
            && StallResponseCalculator.ReducedSets(plannedSets, rules.StallResponse) >= plannedSets;

        return new DeloadOfferDto(
            trigger,
            plan.Sets,
            RoundWeight(plan.Target.WeightKg),
            plan.Target.Reps,
            plan.Settings.RirMin,
            plan.Settings.RirMax,
            withoutLighterWeight ? true : null);
    }

    public async Task<IReadOnlyList<ExerciseHistoryDto>> GetExerciseHistoryAsync(Guid userId, Guid exerciseId, CancellationToken cancellationToken)
    {
        await abandonedSessions.CloseAsync(userId, cancellationToken);

        await GetVisibleExerciseAsync(userId, exerciseId, cancellationToken);

        var sets = await sessionsRepository.GetRecentExerciseSetsAsync(userId, exerciseId, HistorySessionCount, cancellationToken);

        return sets
            .GroupBy(set => set.SessionId)
            .Select(group => new ExerciseHistoryDto(
                group.First().Session!.StartedAt,
                group.OrderBy(set => set.SetNumber).Select(set => set.ToDto()).ToList()))
            .OrderByDescending(session => session.StartedAt)
            .ToList();
    }

    private static DateTimeOffset? GetRangeStart(ProgressRange range, DateTimeOffset now)
    {
        return range switch
        {
            ProgressRange.ThreeMonths => now.AddMonths(-3),
            ProgressRange.OneYear => now.AddYears(-1),
            _ => null,
        };
    }

    private async Task<Workout> GetOwnedWorkoutAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var workout = await workoutsRepository.GetByIdAsync(id, cancellationToken);

        return workout is not null && workout.UserId == userId
            ? workout
            : throw new BusinessLogicException(ErrorCodes.WorkoutNotFound, id);
    }

    private async Task<WorkoutSession> GetOpenSessionAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var session = await sessionsRepository.GetByIdAsync(id, cancellationToken);

        if (session is null || session.UserId != userId)
        {
            throw new BusinessLogicException(ErrorCodes.SessionNotFound, id);
        }

        return session.FinishedAt is null
            ? session
            : throw new BusinessLogicException(ErrorCodes.SessionAlreadyFinished, id);
    }

    private async Task ThrowSessionNotOpenAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var session = await sessionsRepository.GetByIdAsync(id, cancellationToken);

        throw new BusinessLogicException(
            session is not null && session.UserId == userId && session.FinishedAt is not null
                ? ErrorCodes.SessionAlreadyFinished
                : ErrorCodes.SessionNotFound,
            id);
    }

    private async Task<ExerciseCard> GetVisibleExerciseAsync(Guid userId, Guid exerciseId, CancellationToken cancellationToken) =>
        await exerciseCardsRepository.GetByIdAsync(userId, exerciseId, cancellationToken)
            ?? throw new BusinessLogicException(ErrorCodes.ExerciseNotFound, exerciseId);
}
