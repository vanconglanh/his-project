using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProDiabHis.Api.Filters;
using ProDiabHis.Application.CLS;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Api.Controllers;

/// <summary>Tab Chỉ định: bảng dịch vụ của lượt khám và chỉ định trước</summary>
[ApiController]
[Authorize]
[Route("api/v1")]
public class ClsOrderSheetController : ControllerBase
{
    private readonly IMediator _mediator;

    public ClsOrderSheetController(IMediator mediator) => _mediator = mediator;

    private IActionResult Respond<T>(Result<T> result)
    {
        if (result.IsSuccess) return Ok(new { data = result.Value });
        var status = result.ErrorCode switch
        {
            "ENCOUNTER_NOT_FOUND" => 404,
            "VALIDATION_ERROR" => 400,
            "CLS_ORDER_NOT_FOUND" or "PLANNED_SERVICE_NOT_FOUND" or "CLS_ORDER_LOCKED" => 409,
            _ => 422
        };
        return StatusCode(status, new { error = new { code = result.ErrorCode, message = result.ErrorMessage, details = result.ErrorDetails } });
    }

    /// <summary>Danh mục dịch vụ cận lâm sàng theo nhóm, kèm gói dịch vụ</summary>
    [HttpGet("cls-catalog")]
    [RequirePermission("lab_order.read")]
    public async Task<IActionResult> Catalog(CancellationToken ct) => Respond(await _mediator.Send(new GetClsCatalogQuery(), ct));

    /// <summary>Bảng chỉ định của lượt khám</summary>
    [HttpGet("encounters/{encounterId:guid}/cls-order-sheet")]
    [RequirePermission("cls_round.read")]
    public async Task<IActionResult> Get(Guid encounterId, CancellationToken ct)
        => Respond(await _mediator.Send(new GetClsOrderSheetQuery(encounterId), ct));

    /// <summary>Lưu bảng chỉ định (thêm, sửa, xoá, chỉ định trước) trong một lần</summary>
    [HttpPut("encounters/{encounterId:guid}/cls-order-sheet")]
    [RequirePermission("cls_round.create")]
    public async Task<IActionResult> Save(Guid encounterId, [FromBody] SaveClsOrderSheetRequest request, CancellationToken ct)
        => Respond(await _mediator.Send(new SaveClsOrderSheetCommand(encounterId, request), ct));

    /// <summary>Dịch vụ chỉ định trước của lượt khám</summary>
    [HttpGet("encounters/{encounterId:guid}/planned-services")]
    [RequirePermission("cls_round.read")]
    public async Task<IActionResult> Planned(Guid encounterId, CancellationToken ct)
        => Respond(await _mediator.Send(new ListPlannedServicesQuery(encounterId), ct));

    /// <summary>Đưa các dịch vụ gắn lịch tái khám về thực hiện hôm nay</summary>
    [HttpPost("encounters/{encounterId:guid}/planned-services/release-follow-up")]
    [RequirePermission("cls_round.create")]
    public async Task<IActionResult> ReleaseFollowUp(Guid encounterId, CancellationToken ct)
    {
        var r = await _mediator.Send(new ReleaseFollowUpPlannedCommand(encounterId), ct);
        return r.IsSuccess ? Ok(new { data = new { released = r.Value } }) : Respond(r);
    }

    /// <summary>Dịch vụ chỉ định trước theo ngày riêng đã đến hẹn của bệnh nhân (lễ tân)</summary>
    [HttpGet("reception/patients/{patientId:guid}/planned-services")]
    [RequirePermission("reception.checkin")]
    public async Task<IActionResult> DueOfPatient(Guid patientId, CancellationToken ct)
        => Respond(await _mediator.Send(new ListDuePlannedServicesQuery(patientId), ct));
}
