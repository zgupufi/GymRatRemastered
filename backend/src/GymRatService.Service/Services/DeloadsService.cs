using GymRatService.Common.DTOs.Deloads;
using GymRatService.Common.Enums;
using GymRatService.Common.Errors;
using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;
using GymRatService.Repository.Interfaces;
using GymRatService.Service.Exceptions;
using GymRatService.Service.Interfaces;
using GymRatService.Service.Mapping;
using GymRatService.Service.Progression;

namespace GymRatService.Service.Services;

public class DeloadsService(
    IDeloadsRepository deloadsRepository,
    ISessionsRepository sessionsRepository,
    ISessionsService sessionsService,
    TimeProvider timeProvider) : IDeloadsService
{
    public async Task<PagedResult<DeloadDto>> GetCurrentDeloadsAsync(Guid userId, DeloadFilter filter, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var open = await GetCurrentSessionAsync(userId, now, cancellationToken);
        var reference = open?.StartedAt ?? now;

        var deloads = await deloadsRepository.GetCurrentAsync(
            userId, filter, reference, reference - DeloadSettings.Default.PendingLifetime, cancellationToken);

        return new PagedResult<DeloadDto>(
            deloads.Items.Select(deload => deload.ToDto()).ToList(), deloads.Page, deloads.PageSize, deloads.TotalCount);
    }

    public async Task<CreateDeloadResponse> AcceptDeloadAsync(Guid userId, DeloadOfferRequest request, CancellationToken cancellationToken)
    {
        var trigger = await GetOfferedTriggerAsync(userId, request, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var open = await GetCurrentSessionAsync(userId, now, cancellationToken);
        var joinsOpenSession = open is not null && open.Sets.All(set => set.ExerciseId != request.ExerciseId);

        await deloadsRepository.ExpirePendingAsync(userId, request.ExerciseId, now, cancellationToken);

        var deload = new Deload
        {
            UserId = userId,
            ExerciseId = request.ExerciseId,
            Status = DeloadStatus.Accepted,
            Trigger = trigger,
            CreatedAt = now,
            AvailableFrom = open is not null && joinsOpenSession ? open.StartedAt : now,
        };

        return await deloadsRepository.TryAddAsync(deload, cancellationToken)
            ? new CreateDeloadResponse(deload.Id)
            : throw new BusinessLogicException(ErrorCodes.DeloadNotOffered);
    }

    public async Task DeclineDeloadAsync(Guid userId, DeloadOfferRequest request, CancellationToken cancellationToken)
    {
        var trigger = await GetOfferedTriggerAsync(userId, request, cancellationToken);
        var now = timeProvider.GetUtcNow();

        var deload = new Deload
        {
            UserId = userId,
            ExerciseId = request.ExerciseId,
            Status = DeloadStatus.Declined,
            Trigger = trigger,
            CreatedAt = now,
            AvailableFrom = now,
            ResolvedAt = now,
        };

        if (!await deloadsRepository.TryAddAsync(deload, cancellationToken))
        {
            throw new BusinessLogicException(ErrorCodes.DeloadNotOffered);
        }
    }

    public async Task EndDeloadAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var deload = await deloadsRepository.GetByIdAsync(id, cancellationToken);

        if (deload is null || deload.UserId != userId)
        {
            throw new BusinessLogicException(ErrorCodes.DeloadNotFound, id);
        }

        var now = timeProvider.GetUtcNow();
        var open = await GetCurrentSessionAsync(userId, now, cancellationToken);

        if (!DeloadTimeline.IsCurrent(deload.ToRecord(), open?.StartedAt ?? now, DeloadSettings.Default))
        {
            throw new BusinessLogicException(ErrorCodes.DeloadNotActive);
        }

        var ended = deload is { StartsAt: { } startsAt, EndsAt: { } endsAt }
            ? await deloadsRepository.EndRunningAsync(id, CutOff(deload.ExerciseId, startsAt, endsAt, open, now), now, cancellationToken)
            : await deloadsRepository.CancelPendingAsync(id, now, cancellationToken);

        if (!ended)
        {
            throw new BusinessLogicException(ErrorCodes.DeloadNotActive);
        }
    }

    private static DateTimeOffset CutOff(
        Guid exerciseId, DateTimeOffset startsAt, DateTimeOffset endsAt, WorkoutSession? open, DateTimeOffset now)
    {
        var cutOff = open is not null && open.StartedAt >= startsAt && open.Sets.All(set => set.ExerciseId != exerciseId)
            ? open.StartedAt
            : now;

        return cutOff < endsAt ? cutOff : endsAt;
    }

    private async Task<WorkoutSession?> GetCurrentSessionAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        ActiveSessions.Current(await sessionsRepository.GetOpenAsync(userId, cancellationToken), now);

    private async Task<DeloadTrigger> GetOfferedTriggerAsync(Guid userId, DeloadOfferRequest request, CancellationToken cancellationToken)
    {
        var targets = await sessionsService.GetTargetsAsync(userId, request.WorkoutId, cancellationToken);
        var entries = targets.Where(target => target.ExerciseId == request.ExerciseId).ToList();

        if (entries.Count == 0)
        {
            throw new BusinessLogicException(ErrorCodes.WorkoutExerciseNotFound, request.ExerciseId);
        }

        return entries.Select(target => target.DeloadOffer).FirstOrDefault(offer => offer is not null)?.Trigger
            ?? throw new BusinessLogicException(ErrorCodes.DeloadNotOffered);
    }
}
