using GymRatService.API.Extensions;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Service.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GymRatService.API.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class SessionsController(ISessionsService sessionsService, ISessionRatingsService sessionRatingsService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<SessionHistoryDto>> GetHistoryAsync([FromQuery] SessionHistoryFilter filter, CancellationToken cancellationToken)
    {
        return Ok(await sessionsService.GetHistoryAsync(User.GetUserId(), filter, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SessionDetailDto>> GetFinishedSessionAsync(Guid id, CancellationToken cancellationToken)
    {
        return Ok(await sessionsService.GetFinishedSessionAsync(User.GetUserId(), id, cancellationToken));
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> CorrectSessionAsync(Guid id, CorrectSessionRequest request, CancellationToken cancellationToken)
    {
        await sessionsService.CorrectSessionAsync(User.GetUserId(), id, request, cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteFinishedSessionAsync(Guid id, CancellationToken cancellationToken)
    {
        await sessionsService.DeleteFinishedSessionAsync(User.GetUserId(), id, cancellationToken);
        return NoContent();
    }

    [HttpPost]
    public async Task<ActionResult<StartSessionResponse>> StartSessionAsync(StartSessionRequest request, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        var response = await sessionsService.StartSessionAsync(userId, request, cancellationToken);

        return Created($"{Request.Path}/{response.Id}", response);
    }

    [HttpGet("active")]
    public async Task<ActionResult<ActiveSessionDto>> GetActiveSessionAsync(CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        var response = await sessionsService.GetActiveSessionAsync(userId, cancellationToken);

        return Ok(response);
    }

    [HttpGet("pending-rating")]
    public async Task<ActionResult<PendingRatingDto>> GetPendingRatingAsync([FromQuery] PendingRatingRequest request, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        var response = await sessionRatingsService.GetPendingRatingAsync(userId, request, cancellationToken);

        return Ok(response);
    }

    [HttpPut("{id}/rating")]
    public async Task<IActionResult> SaveRatingAsync(Guid id, SaveSessionRatingRequest request, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        await sessionRatingsService.SaveRatingAsync(userId, id, request, cancellationToken);

        return NoContent();
    }

    [HttpPut("{id}/joint-aches")]
    public async Task<IActionResult> SaveJointAchesAsync(Guid id, SaveJointAchesRequest request, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        await sessionRatingsService.SaveJointAchesAsync(userId, id, request, cancellationToken);

        return NoContent();
    }

    [HttpPut("{id}/readiness")]
    public async Task<IActionResult> SaveReadinessAsync(Guid id, SaveReadinessRequest request, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        await sessionsService.SaveReadinessAsync(userId, id, request, cancellationToken);

        return NoContent();
    }

    [HttpPut("{id}/exercises/{exerciseId}/sets")]
    public async Task<IActionResult> SaveExerciseSetsAsync(Guid id, Guid exerciseId, SaveExerciseSetsRequest request, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        await sessionsService.SaveExerciseSetsAsync(userId, id, exerciseId, request, cancellationToken);

        return NoContent();
    }

    [HttpPost("recovered")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RecoverSessionAsync(RecoveredSessionRequest request, CancellationToken cancellationToken)
    {
        await sessionsService.RecoverSessionAsync(User.GetUserId(), request, cancellationToken);

        return NoContent();
    }

    [HttpPut("{id}/exercises/{exerciseId}/corrected-sets")]
    public async Task<IActionResult> SaveCorrectedSetsAsync(Guid id, Guid exerciseId, CorrectedSetsRequest request, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        await sessionsService.SaveCorrectedSetsAsync(userId, id, exerciseId, request, cancellationToken);

        return NoContent();
    }

    [HttpPost("{id}/finish")]
    public async Task<IActionResult> FinishSessionAsync(Guid id, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        await sessionsService.FinishSessionAsync(userId, id, cancellationToken);

        return NoContent();
    }
}
