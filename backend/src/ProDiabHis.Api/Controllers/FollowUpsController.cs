using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProDiabHis.Api.Filters;
using ProDiabHis.Application.Encounters.FollowUps;

namespace ProDiabHis.Api.Controllers;

/// <summary>Hẹn tái khám của lượt khám</summary>
[ApiController]
[Authorize]
[Route("api/v1/encounters/{encounterId:guid}/follow-up")]
public class FollowUpsController : ControllerBase
{
    private readonly IMediator _mediator;
    public FollowUpsController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    [RequirePermission("emr.read")]
    public async Task<IActionResult> Get(Guid encounterId, CancellationToken ct)
    {
        var r = await _mediator.Send(new GetFollowUpQuery(encounterId), ct);
        return r.IsSuccess ? Ok(new { data = r.Value }) : NotFound(new { error = new { code = r.ErrorCode, message = r.ErrorMessage } });
    }

    [HttpPut]
    [RequirePermission("emr.write")]
    public async Task<IActionResult> Save(Guid encounterId, [FromBody] FollowUpRequest request, CancellationToken ct)
    {
        var r = await _mediator.Send(new SaveFollowUpCommand(encounterId, request), ct);
        if (r.IsSuccess) return Ok(new { data = r.Value });
        var status = r.ErrorCode switch { "FORBIDDEN" => 403, "ENCOUNTER_NOT_FOUND" => 404, _ => 400 };
        return StatusCode(status, new { error = new { code = r.ErrorCode, message = r.ErrorMessage } });
    }
}
