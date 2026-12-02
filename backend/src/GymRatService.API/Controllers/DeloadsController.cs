using GymRatService.API.Extensions;
using GymRatService.Common.DTOs.Deloads;
using GymRatService.Common.Filtering;
using GymRatService.Service.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GymRatService.API.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class DeloadsController(IDeloadsService deloadsService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<DeloadDto>>> GetCurrentDeloadsAsync([FromQuery] DeloadFilter filter, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        var response = await deloadsService.GetCurrentDeloadsAsync(userId, filter, cancellationToken);

        return Ok(response);
    }

    [HttpPost]
    public async Task<ActionResult<CreateDeloadResponse>> AcceptDeloadAsync(DeloadOfferRequest request, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        var response = await deloadsService.AcceptDeloadAsync(userId, request, cancellationToken);

        return Created($"{Request.Path}/{response.Id}", response);
    }

    [HttpPost("decline")]
    public async Task<IActionResult> DeclineDeloadAsync(DeloadOfferRequest request, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        await deloadsService.DeclineDeloadAsync(userId, request, cancellationToken);

        return Created();
    }

    [HttpPost("{id}/end")]
    public async Task<IActionResult> EndDeloadAsync(Guid id, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        await deloadsService.EndDeloadAsync(userId, id, cancellationToken);

        return NoContent();
    }
}
