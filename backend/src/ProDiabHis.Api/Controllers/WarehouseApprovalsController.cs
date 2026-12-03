using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProDiabHis.Api.Filters;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Pharmacy.Approvals;

namespace ProDiabHis.Api.Controllers;

/// <summary>Kho dot 3 (K-201..K-208): engine duyet dung chung, PO, GRN.</summary>
[ApiController]
[Authorize]
public class WarehouseApprovalsController : ControllerBase
{
    private readonly IMediator _mediator;
    public WarehouseApprovalsController(IMediator mediator) => _mediator = mediator;

    internal static IActionResult ToResult<T>(Result<T> result, int successStatus = StatusCodes.Status200OK)
    {
        if (result.IsSuccess)
            return new ObjectResult(new { data = result.Value }) { StatusCode = successStatus };
        var code = result.ErrorCode ?? "ERROR";
        var status = code switch
        {
            _ when code.EndsWith("NOT_FOUND") => StatusCodes.Status404NotFound,
            ApprovalErrors.SelfApproval => StatusCodes.Status403Forbidden,
            ApprovalErrors.AlreadyDecided or ApprovalErrors.AlreadyPending => StatusCodes.Status409Conflict,
            "VALIDATION_ERROR" or ApprovalErrors.ReasonRequired or ApprovalErrors.ConfirmRequired => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status422UnprocessableEntity,
        };
        return new ObjectResult(new { error = new { code, message = result.ErrorMessage, details = result.ErrorDetails } }) { StatusCode = status };
    }

    internal static IActionResult ToPaged<T>(Result<PagedResult<T>> result)
    {
        if (!result.IsSuccess) return ToResult(result);
        var p = result.Value!;
        return new OkObjectResult(new { data = p.Items, meta = new { page = p.Page, page_size = p.PageSize, total = p.Total } });
    }

    // ─── Hang cho duyet (01.2, 01.3) ─────────────────────────────────────────
    /// <summary>Hàng chờ duyệt: PO, GRN, chuyển kho, điều chỉnh tồn (xếp theo thời gian chờ).</summary>
    [HttpGet("api/v1/pharmacy/approvals")]
    [RequirePermission("warehouse.read")]
    public async Task<IActionResult> ListApprovals([FromQuery] string? doc_type, [FromQuery] string? status,
        [FromQuery] int page = 1, [FromQuery] int page_size = 50, CancellationToken ct = default)
        => ToPaged(await _mediator.Send(new ListApprovalsQuery(doc_type, status, page, page_size), ct));

    /// <summary>Chi tiết yêu cầu duyệt kèm tác động tồn và nhật ký.</summary>
    [HttpGet("api/v1/pharmacy/approvals/{id}")]
    [RequirePermission("warehouse.read")]
    public async Task<IActionResult> GetApproval(string id, CancellationToken ct)
        => ToResult(await _mediator.Send(new GetApprovalDetailQuery(id), ct));

    /// <summary>Duyệt phiếu (người lập không tự duyệt; duyệt hai lần không ghi hai lần).</summary>
    [HttpPost("api/v1/pharmacy/approvals/{id}/approve")]
    [RequirePermission("warehouse.approve")]
    public async Task<IActionResult> Approve(string id, [FromBody] ApprovalDecisionRequest? body, CancellationToken ct)
        => ToResult(await _mediator.Send(new DecideApprovalCommand(id, "approve", body ?? new ApprovalDecisionRequest(null)), ct));

    /// <summary>Duyệt thay khi phiếu chờ kế toán quá 1 ngày (quản lý hệ thống).</summary>
    [HttpPost("api/v1/pharmacy/approvals/{id}/override")]
    [RequirePermission("warehouse.approve_override")]
    public async Task<IActionResult> Override(string id, [FromBody] ApprovalDecisionRequest? body, CancellationToken ct)
        => ToResult(await _mediator.Send(new DecideApprovalCommand(id, "override", body ?? new ApprovalDecisionRequest(null)), ct));

    /// <summary>Từ chối (bắt buộc lý do); phiếu về Dự thảo, tồn không đổi.</summary>
    [HttpPost("api/v1/pharmacy/approvals/{id}/reject")]
    [RequirePermission("warehouse.approve")]
    public async Task<IActionResult> Reject(string id, [FromBody] ApprovalDecisionRequest body, CancellationToken ct)
        => ToResult(await _mediator.Send(new DecideApprovalCommand(id, "reject", body), ct));

    // ─── PO (03.1, 03.2) ─────────────────────────────────────────────────────
    /// <summary>Danh sách PO (trạng thái Dự thảo → Đã nhận đủ).</summary>
    [HttpGet("api/v1/pharmacy/po")]
    [RequirePermission("warehouse.read")]
    public async Task<IActionResult> ListPo([FromQuery] string? status, [FromQuery] string? search,
        [FromQuery] int page = 1, [FromQuery] int page_size = 50, CancellationToken ct = default)
        => ToPaged(await _mediator.Send(new ListPoQuery(status, search, page, page_size), ct));

    /// <summary>Chi tiết PO kèm dòng hàng, GRN liên quan, lịch sử duyệt.</summary>
    [HttpGet("api/v1/pharmacy/purchase-orders/{id}")]
    [RequirePermission("warehouse.read")]
    public async Task<IActionResult> GetPo(string id, CancellationToken ct)
        => ToResult(await _mediator.Send(new GetPoDetailQuery(id), ct));

    /// <summary>Tạo PO Dự thảo (kho nhận luôn là kho tổng).</summary>
    [HttpPost("api/v1/pharmacy/po")]
    [RequirePermission("warehouse.write")]
    public async Task<IActionResult> CreatePo([FromBody] PoSaveRequest body, CancellationToken ct)
        => ToResult(await _mediator.Send(new SavePoCommand(null, body), ct), StatusCodes.Status201Created);

    /// <summary>Sửa PO Dự thảo.</summary>
    [HttpPut("api/v1/pharmacy/purchase-orders/{id}")]
    [RequirePermission("warehouse.write")]
    public async Task<IActionResult> UpdatePo(string id, [FromBody] PoSaveRequest body, CancellationToken ct)
        => ToResult(await _mediator.Send(new SavePoCommand(id, body), ct));

    /// <summary>Thao tác PO: submit | recall | mark-sent | cancel.</summary>
    [HttpPost("api/v1/pharmacy/purchase-orders/{id}/{op:regex(^(submit|recall|mark-sent|cancel)$)}")]
    [RequirePermission("warehouse.write")]
    public async Task<IActionResult> PoAction(string id, string op, CancellationToken ct)
        => ToResult(await _mediator.Send(new PoActionCommand(id, op), ct));

    // ─── GRN (04.1 - 04.4, Lark HIS-039) ─────────────────────────────────────
    /// <summary>Danh sách phiếu nhập kho.</summary>
    [HttpGet("api/v1/pharmacy/grns")]
    [RequirePermission("warehouse.read")]
    public async Task<IActionResult> ListGrn([FromQuery] string? status, [FromQuery] string? search, [FromQuery] string? purchase_order_id,
        [FromQuery] int page = 1, [FromQuery] int page_size = 50, CancellationToken ct = default)
        => ToPaged(await _mediator.Send(new ListGrnQuery(status, search, purchase_order_id, page, page_size), ct));

    /// <summary>Chi tiết phiếu nhập (dòng, chênh lệch, lỗi chặn gửi duyệt, lịch sử).</summary>
    [HttpGet("api/v1/pharmacy/grns/{id}")]
    [RequirePermission("warehouse.read")]
    public async Task<IActionResult> GetGrn(string id, CancellationToken ct)
        => ToResult(await _mediator.Send(new GetGrnDetailQuery(id), ct));

    /// <summary>Tạo phiếu nhập Dự thảo (từ PO hoặc ngoài PO kèm lý do). Tồn chưa đổi.</summary>
    [HttpPost("api/v1/pharmacy/grns")]
    [RequirePermission("warehouse.write")]
    public async Task<IActionResult> CreateGrn([FromBody] GrnSaveRequest body, CancellationToken ct)
        => ToResult(await _mediator.Send(new SaveGrnCommand(null, body), ct), StatusCodes.Status201Created);

    /// <summary>Sửa phiếu nhập Dự thảo (phiếu đã duyệt không sửa được).</summary>
    [HttpPut("api/v1/pharmacy/grns/{id}")]
    [RequirePermission("warehouse.write")]
    public async Task<IActionResult> UpdateGrn(string id, [FromBody] GrnSaveRequest body, CancellationToken ct)
        => ToResult(await _mediator.Send(new SaveGrnCommand(id, body), ct));

    /// <summary>Thao tác phiếu nhập: submit | recall | mark-printed | delete.</summary>
    [HttpPost("api/v1/pharmacy/grns/{id}/{op:regex(^(submit|recall|mark-printed|delete)$)}")]
    [RequirePermission("warehouse.write")]
    public async Task<IActionResult> GrnAction(string id, string op, CancellationToken ct)
        => ToResult(await _mediator.Send(new GrnActionCommand(id, op), ct));

    /// <summary>Gợi ý lô đã có của hàng (chọn lô tự điền HSD).</summary>

    internal static async Task<IActionResult> PrintAsync(IMediator mediator, string docType, string id, CancellationToken ct)
    {
        var r = await mediator.Send(new ProDiabHis.Application.Pharmacy.Kho.PrintKhoDocQuery(docType, id), ct);
        if (!r.IsSuccess) return ToResult(r);
        return new FileContentResult(r.Value!.Content, r.Value.ContentType) { FileDownloadName = r.Value.FileName };
    }

    /// <summary>In don dat hang (PDF, co tieu de phong kham)</summary>
    [HttpGet("api/v1/pharmacy/purchase-orders/{id}/pdf")]
    [RequirePermission("warehouse.read")]
    public Task<IActionResult> PrintPo(string id, CancellationToken ct) => PrintAsync(_mediator, "po", id, ct);

    /// <summary>In phieu nhap kho (PDF). FE goi them mark-printed sau khi in.</summary>
    [HttpGet("api/v1/pharmacy/grns/{id}/pdf")]
    [RequirePermission("warehouse.read")]
    public Task<IActionResult> PrintGrn(string id, CancellationToken ct) => PrintAsync(_mediator, "grn", id, ct);

    [HttpGet("api/v1/pharmacy/lot-suggestions")]
    [RequirePermission("stock.read")]
    public async Task<IActionResult> LotSuggestions([FromQuery] string drug_id, [FromQuery] int? warehouse_id, CancellationToken ct)
        => ToResult(await _mediator.Send(new GetLotSuggestionsQuery(drug_id, warehouse_id), ct));
}
