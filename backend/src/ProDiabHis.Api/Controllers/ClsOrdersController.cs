using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProDiabHis.Api.Filters;
using ProDiabHis.Application.CLS;

namespace ProDiabHis.Api.Controllers;

[ApiController]
[Authorize]
public class ClsOrdersController : ControllerBase
{
    private readonly IMediator _mediator;

    public ClsOrdersController(IMediator mediator) => _mediator = mediator;

    // GET /api/v1/cls-orders/pending
    // BM-40 (Lark Bug-Feedback): man hinh "hang cho" cho KTV, gop chi dinh XN+CDHA cua moi
    // luot kham chua hoan tat (khac done/cancelled) de cap nhat trang thai xu ly.
    [HttpGet("api/v1/cls-orders/pending")]
    [RequirePermission("lab_order.read")]
    public async Task<IActionResult> ListPending([FromQuery] string? kind, CancellationToken ct)
    {
        var result = await _mediator.Send(new ListPendingClsOrdersQuery(kind), ct);
        return Ok(new { data = result.Value });
    }

    // POST /api/v1/encounters/{encounterId}/lab-orders
    [HttpPost("api/v1/encounters/{encounterId:guid}/lab-orders")]
    [RequirePermission("lab_order.create")]
    public async Task<IActionResult> CreateLab(Guid encounterId, [FromBody] CreateLabOrdersBody body, CancellationToken ct)
    {
        var result = await _mediator.Send(new CreateLabOrdersCommand(encounterId, body.Tests, body.RoundId), ct);
        if (!result.IsSuccess)
        {
            // G01: dot chi dinh khong hop le / da chot
            var httpStatus = result.ErrorCode switch
            {
                "CLS_ROUND_NOT_FOUND" => 404,
                "CLS_ROUND_LOCKED" => 409,
                _ => 400
            };
            return StatusCode(httpStatus, new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        }
        return StatusCode(201, new { data = result.Value });
    }

    // GET /api/v1/encounters/{encounterId}/lab-orders
    [HttpGet("api/v1/encounters/{encounterId:guid}/lab-orders")]
    [RequirePermission("lab_order.read")]
    public async Task<IActionResult> ListLab(Guid encounterId, CancellationToken ct)
    {
        var result = await _mediator.Send(new ListLabOrdersQuery(encounterId), ct);
        return Ok(new { data = result.Value });
    }

    // PUT /api/v1/lab-orders/{id}
    [HttpPut("api/v1/lab-orders/{id:guid}")]
    [RequirePermission("lab_order.update")]
    public async Task<IActionResult> UpdateLab(Guid id, [FromBody] UpdateOrderStatusBody body, CancellationToken ct)
    {
        var result = await _mediator.Send(new UpdateLabOrderStatusCommand(id, body.Status, body.Note), ct);
        if (!result.IsSuccess)
        {
            // G02: dot chi dinh chua thanh toan -> 402 Payment Required
            var httpStatus = result.ErrorCode == "CLS_ORDER_UNPAID" ? 402 : 400;
            return StatusCode(httpStatus, new
            {
                error = new { code = result.ErrorCode, message = result.ErrorMessage, details = result.ErrorDetails }
            });
        }
        return Ok();
    }

    // DELETE /api/v1/lab-orders/{id}
    [HttpDelete("api/v1/lab-orders/{id:guid}")]
    [RequirePermission("lab_order.delete")]
    public async Task<IActionResult> DeleteLab(Guid id, CancellationToken ct)
    {
        var result = await _mediator.Send(new DeleteLabOrderCommand(id), ct);
        if (!result.IsSuccess)
        {
            var code = result.ErrorCode == "LAB_ORDER_CANNOT_DELETE" ? 409 : 404;
            return StatusCode(code, new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        }
        return NoContent();
    }

    // POST /api/v1/encounters/{encounterId}/rad-orders
    [HttpPost("api/v1/encounters/{encounterId:guid}/rad-orders")]
    [RequirePermission("rad_order.create")]
    public async Task<IActionResult> CreateRad(Guid encounterId, [FromBody] CreateRadOrdersBody body, CancellationToken ct)
    {
        var result = await _mediator.Send(new CreateRadOrdersCommand(encounterId, body.Orders, body.RoundId), ct);
        if (!result.IsSuccess)
        {
            // G01: dot chi dinh khong hop le / da chot
            var httpStatus = result.ErrorCode switch
            {
                "CLS_ROUND_NOT_FOUND" => 404,
                "CLS_ROUND_LOCKED" => 409,
                _ => 400
            };
            return StatusCode(httpStatus, new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        }
        return StatusCode(201, new { data = result.Value });
    }

    // GET /api/v1/encounters/{encounterId}/rad-orders
    [HttpGet("api/v1/encounters/{encounterId:guid}/rad-orders")]
    [RequirePermission("rad_order.read")]
    public async Task<IActionResult> ListRad(Guid encounterId, CancellationToken ct)
    {
        var result = await _mediator.Send(new ListRadOrdersQuery(encounterId), ct);
        return Ok(new { data = result.Value });
    }

    // PUT /api/v1/rad-orders/{id}
    [HttpPut("api/v1/rad-orders/{id:guid}")]
    [RequirePermission("rad_order.update")]
    public async Task<IActionResult> UpdateRad(Guid id, [FromBody] UpdateOrderStatusBody body, CancellationToken ct)
    {
        var result = await _mediator.Send(new UpdateRadOrderStatusCommand(id, body.Status, body.Note), ct);
        if (!result.IsSuccess)
        {
            // G02: dot chi dinh chua thanh toan -> 402 Payment Required
            var httpStatus = result.ErrorCode == "CLS_ORDER_UNPAID" ? 402 : 400;
            return StatusCode(httpStatus, new
            {
                error = new { code = result.ErrorCode, message = result.ErrorMessage, details = result.ErrorDetails }
            });
        }
        return Ok();
    }

    // DELETE /api/v1/rad-orders/{id}
    [HttpDelete("api/v1/rad-orders/{id:guid}")]
    [RequirePermission("rad_order.delete")]
    public async Task<IActionResult> DeleteRad(Guid id, CancellationToken ct)
    {
        var result = await _mediator.Send(new DeleteRadOrderCommand(id), ct);
        if (!result.IsSuccess) return BadRequest(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        return NoContent();
    }

    // GET /api/v1/encounters/{encounterId}/lab-orders/pdf?roundId=...
    // BM-17: co truyen roundId thi CHI in dung dot do (khong gop tat ca cac dot cua luot kham).
    [HttpGet("api/v1/encounters/{encounterId:guid}/lab-orders/pdf")]
    [RequirePermission("lab_order.read")]
    public async Task<IActionResult> LabOrdersPdf(Guid encounterId, [FromQuery] Guid? roundId, CancellationToken ct)
    {
        var result = await _mediator.Send(new GetLabOrdersPdfQuery(encounterId, roundId), ct);
        if (!result.IsSuccess)
        {
            var code = result.ErrorCode == "ENCOUNTER_NOT_FOUND" || result.ErrorCode == "LAB_ORDER_EMPTY" ? 404 : 400;
            return StatusCode(code, new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        }
        return File(result.Value!, "application/pdf", $"phieu-chi-dinh-xn-{encounterId:N}.pdf");
    }

    // GET /api/v1/encounters/{encounterId}/rad-orders/pdf?roundId=...
    // BM-17: co truyen roundId thi CHI in dung dot do (khong gop tat ca cac dot cua luot kham).
    [HttpGet("api/v1/encounters/{encounterId:guid}/rad-orders/pdf")]
    [RequirePermission("rad_order.read")]
    public async Task<IActionResult> RadOrdersPdf(Guid encounterId, [FromQuery] Guid? roundId, CancellationToken ct)
    {
        var result = await _mediator.Send(new GetRadOrdersPdfQuery(encounterId, roundId), ct);
        if (!result.IsSuccess)
        {
            var code = result.ErrorCode == "ENCOUNTER_NOT_FOUND" || result.ErrorCode == "RAD_ORDER_EMPTY" ? 404 : 400;
            return StatusCode(code, new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        }
        return File(result.Value!, "application/pdf", $"phieu-chi-dinh-cdha-{encounterId:N}.pdf");
    }

    // HIS-008#6: danh sach chi dinh co the in (theo loai) cho hop thoai "In phiếu chỉ định".
    // GET /api/v1/encounters/{encounterId}/cls-slip/items?roundIds=a,b
    [HttpGet("api/v1/encounters/{encounterId:guid}/cls-slip/items")]
    [RequirePermission("lab_order.read")]
    public async Task<IActionResult> ClsSlipItems(Guid encounterId, [FromQuery] string? roundIds, CancellationToken ct)
    {
        var result = await _mediator.Send(new GetClsSlipItemsQuery(encounterId, ParseGuids(roundIds)), ct);
        return Ok(new { data = result.Value });
    }

    // HIS-008#6: 1 PDF gop moi loai chi dinh da chon (XN, sieu am, X-quang, dien tim...).
    // GET /api/v1/encounters/{encounterId}/cls-slip/pdf?roundIds=a,b&groups=LAB,US,ECG
    [HttpGet("api/v1/encounters/{encounterId:guid}/cls-slip/pdf")]
    [RequirePermission("lab_order.read")]
    public async Task<IActionResult> ClsSlipPdf(Guid encounterId, [FromQuery] string? roundIds, [FromQuery] string? groups,
        CancellationToken ct)
    {
        var groupList = string.IsNullOrWhiteSpace(groups)
            ? null
            : groups.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var result = await _mediator.Send(new GetCombinedClsSlipPdfQuery(encounterId, ParseGuids(roundIds), groupList), ct);
        if (!result.IsSuccess)
        {
            var code = result.ErrorCode is "ENCOUNTER_NOT_FOUND" or "CLS_SLIP_EMPTY" ? 404 : 400;
            return StatusCode(code, new { error = new { code = result.ErrorCode, message = result.ErrorMessage } });
        }
        return File(result.Value!, "application/pdf", $"phieu-chi-dinh-cls-{encounterId:N}.pdf");
    }

    private static IReadOnlyList<Guid>? ParseGuids(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv)) return null;
        var list = csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Guid.TryParse(s, out var g) ? g : (Guid?)null)
            .Where(g => g.HasValue).Select(g => g!.Value).ToList();
        return list.Count == 0 ? null : list;
    }

    // GET /api/v1/lab-orders/overdue
    // FR-511 [P1]: canh bao cac chi dinh XN qua han SLA cam ket voi doi tac ma chua co ket qua
    [HttpGet("api/v1/lab-orders/overdue")]
    [RequirePermission("lab_order.read")]
    public async Task<IActionResult> ListOverdue(CancellationToken ct)
    {
        var result = await _mediator.Send(new ListOverdueLabOrdersQuery(), ct);
        return Ok(new { data = result.Value, meta = new { total = result.Value?.Count ?? 0 } });
    }

    // GET /api/v1/cls-catalog/tests
    [HttpGet("api/v1/cls-catalog/tests")]
    [RequirePermission("lab_order.read")]
    public async Task<IActionResult> Catalog(
        [FromQuery] string? q,
        [FromQuery] string? kind,
        [FromQuery] int limit = 20,
        CancellationToken ct = default)
    {
        var result = await _mediator.Send(new SearchClsCatalogQuery(q, kind, limit), ct);
        return Ok(new { data = result.Value });
    }
}

public record CreateLabOrdersBody(IReadOnlyList<LabOrderRequest> Tests, Guid? RoundId = null);
public record CreateRadOrdersBody(IReadOnlyList<RadOrderRequest> Orders, Guid? RoundId = null);
public record UpdateOrderStatusBody(string Status, string? Note);
