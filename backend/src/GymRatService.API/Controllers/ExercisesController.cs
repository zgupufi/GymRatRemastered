using GymRatService.API.Extensions;
using GymRatService.Common.DTOs.Exercises;
using GymRatService.Common.DTOs.Sessions;
using GymRatService.Common.Filtering;
using GymRatService.Service.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GymRatService.API.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class ExercisesController(IExercisesService exercisesService, ISessionsService sessionsService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<ExerciseDto>>> GetExercisesAsync([FromQuery] ExerciseFilter filter, CancellationToken cancellationToken)
    {
        var response = await exercisesService.GetExercisesAsync(User.GetUserId(), filter, cancellationToken);

        return Ok(response);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<ExerciseDto>> GetExerciseAsync(Guid id, CancellationToken cancellationToken)
    {
        var response = await exercisesService.GetExerciseAsync(User.GetUserId(), id, cancellationToken);

        return Ok(response);
    }

    [HttpPost]
    public async Task<ActionResult<ExerciseDto>> CreateCustomAsync(SaveCustomExerciseRequest request, CancellationToken cancellationToken)
    {
        var response = await exercisesService.CreateCustomAsync(User.GetUserId(), request, cancellationToken);

        return Created($"{Request.Path}/{response.Id}", response);
    }

    [HttpPatch("{id}")]
    public async Task<ActionResult<ExerciseDto>> UpdateCustomAsync(Guid id, SaveCustomExerciseRequest request, CancellationToken cancellationToken)
    {
        var response = await exercisesService.UpdateCustomAsync(User.GetUserId(), id, request, cancellationToken);

        return Ok(response);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> ArchiveCustomAsync(Guid id, CancellationToken cancellationToken)
    {
        await exercisesService.ArchiveCustomAsync(User.GetUserId(), id, cancellationToken);

        return NoContent();
    }

    [HttpPost("{id}/restore")]
    public async Task<IActionResult> RestoreCustomAsync(Guid id, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        await exercisesService.RestoreCustomAsync(userId, id, cancellationToken);

        return NoContent();
    }

    [HttpGet("{id}/progress")]
    public async Task<ActionResult<ExerciseProgressResponseDto>> GetExerciseProgressAsync(Guid id, [FromQuery] ProgressFilter filter, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        var response = await sessionsService.GetExerciseProgressAsync(userId, id, filter, cancellationToken);

        return Ok(response);
    }
}
