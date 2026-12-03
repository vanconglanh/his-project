using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProDiabHis.Api.Filters;
using ProDiabHis.Application.Pharmacy.Approvals;

namespace ProDiabHis.Api.Controllers;

/// <summary>Kho dot 4 (K-301..K-304): chuyen kho theo kho (duyet qua engine) va yeu cau xin hang.</summary>
[ApiController]
[Authorize]
public class WarehouseTransfersController : ControllerBase
{
    private readonly IMediator _mediator;
    public WarehouseTransfersController(IMediator mediator) => _mediator = mediator;

    private bool HasPermission(string code) =>
        User.FindFirst("is_super_admin")?.Value == "true" || User.FindAll("permissions").Any(c => c.Value == code);

    // ─── Chuyen kho (05.1, 05.2) ─────────────────────────────────────────────
    /// <summary>Danh sách phiếu chuyển kho (gồm phiếu điều chuyển chi nhánh cũ).</summary>
    [HttpGet("api/v1/pharmacy/warehouse-transfers")]
    [RequirePermission("stock_transfer.read")]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] int? warehouse_id,
        [FromQuery] int page = 1, [FromQuery] int page_size = 50, CancellationToken ct = default)
        => WarehouseApprovalsController.ToPaged(await _mediator.Send(new ListWhTransfersQuery(status, warehouse_id, page, page_size), ct));

    /// <summary>Chi tiết phiếu chuyển kho.</summary>
    [HttpGet("api/v1/pharmacy/warehouse-transfers/{id}")]
    [RequirePermission("stock_transfer.read")]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new GetWhTransferQuery(id), ct));

    /// <summary>Lập phiếu chuyển Dự thảo (kho đi khác kho đến; chặn lô quá hạn, vượt tồn lô).</summary>
    [HttpPost("api/v1/pharmacy/warehouse-transfers")]
    [RequirePermission("stock_transfer.create")]
    public async Task<IActionResult> Create([FromBody] WhTransferSaveRequest body, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new SaveWhTransferCommand(null, body), ct), StatusCodes.Status201Created);

    /// <summary>Sửa phiếu chuyển Dự thảo.</summary>
    [HttpPut("api/v1/pharmacy/warehouse-transfers/{id}")]
    [RequirePermission("stock_transfer.create")]
    public async Task<IActionResult> Update(string id, [FromBody] WhTransferSaveRequest body, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new SaveWhTransferCommand(id, body), ct));

    /// <summary>Gửi duyệt / thu hồi / hủy phiếu chuyển. Duyệt qua /pharmacy/approvals.</summary>
    [HttpPost("api/v1/pharmacy/warehouse-transfers/{id}/{op:regex(^(submit|recall|cancel)$)}")]
    [RequirePermission("stock_transfer.create")]
    public async Task<IActionResult> Action(string id, string op, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new WhTransferActionCommand(id, op), ct));

    /// <summary>Kho đến xác nhận SL thực nhận (lệch bắt buộc lý do) → tăng tồn kho đến.</summary>
    [HttpPost("api/v1/pharmacy/warehouse-transfers/{id}/receive")]
    [RequirePermission("stock_transfer.receive")]
    public async Task<IActionResult> Receive(string id, [FromBody] WhReceiveRequest body, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new ReceiveWhTransferCommand(id, body), ct));

    /// <summary>Lô còn tồn của hàng trong kho, hạn dùng gần nhất trước (đánh dấu lô quá hạn).</summary>
    /// <summary>In phieu chuyen kho (PDF)</summary>
    [HttpGet("api/v1/pharmacy/warehouse-transfers/{id}/pdf")]
    [RequirePermission("stock_transfer.read")]
    public Task<IActionResult> Print(string id, CancellationToken ct) => WarehouseApprovalsController.PrintAsync(_mediator, "transfer", id, ct);

    [HttpGet("api/v1/pharmacy/warehouse-lots")]
    [RequirePermission("stock.read")]
    public async Task<IActionResult> Lots([FromQuery] int warehouse_id, [FromQuery] string drug_id, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new ListWarehouseLotsQuery(warehouse_id, drug_id), ct));

    // ─── Yeu cau xin hang (05.3, 05.4) ───────────────────────────────────────
    /// <summary>Danh sách yêu cầu xin hàng (chi nhánh chỉ thấy kho mình).</summary>
    [HttpGet("api/v1/pharmacy/stock-requests")]
    [RequirePermission("stock_request.read")]
    public async Task<IActionResult> ListRequests([FromQuery] string? status, [FromQuery] int? warehouse_id,
        [FromQuery] int page = 1, [FromQuery] int page_size = 50, CancellationToken ct = default)
        => WarehouseApprovalsController.ToPaged(await _mediator.Send(
            new ListStockRequestsQuery(status, warehouse_id, HasPermission("stock_request.process"), page, page_size), ct));

    /// <summary>Chi tiết yêu cầu (tồn kho yêu cầu / kho tổng, phiếu chuyển liên quan).</summary>
    [HttpGet("api/v1/pharmacy/stock-requests/{id}")]
    [RequirePermission("stock_request.read")]
    public async Task<IActionResult> GetRequest(string id, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new GetStockRequestQuery(id), ct));

    /// <summary>Lập yêu cầu xin hàng Dự thảo.</summary>
    [HttpPost("api/v1/pharmacy/stock-requests")]
    [RequirePermission("stock_request.create")]
    public async Task<IActionResult> CreateRequest([FromBody] StockRequestSaveRequest body, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new SaveStockRequestCommand(null, body), ct), StatusCodes.Status201Created);

    /// <summary>Sửa yêu cầu Dự thảo.</summary>
    [HttpPut("api/v1/pharmacy/stock-requests/{id}")]
    [RequirePermission("stock_request.create")]
    public async Task<IActionResult> UpdateRequest(string id, [FromBody] StockRequestSaveRequest body, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new SaveStockRequestCommand(id, body), ct));

    /// <summary>Gửi yêu cầu tới kho tổng.</summary>
    [HttpPost("api/v1/pharmacy/stock-requests/{id}/submit")]
    [RequirePermission("stock_request.create")]
    public async Task<IActionResult> SubmitRequest(string id, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new StockRequestActionCommand(id, "submit", null), ct));

    /// <summary>Kho tổng từ chối yêu cầu (bắt buộc lý do).</summary>
    [HttpPost("api/v1/pharmacy/stock-requests/{id}/reject")]
    [RequirePermission("stock_request.process")]
    public async Task<IActionResult> RejectRequest(string id, [FromBody] ApprovalDecisionRequest body, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new StockRequestActionCommand(id, "reject", body.Reason), ct));

    /// <summary>Kho tổng lập phiếu chuyển Dự thảo từ yêu cầu (điền sẵn SL còn thiếu, lô FEFO).</summary>
    [HttpPost("api/v1/pharmacy/stock-requests/{id}/create-transfer")]
    [RequirePermission("stock_request.process")]
    public async Task<IActionResult> CreateTransfer(string id, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new CreateTransferFromRequestCommand(id), ct), StatusCodes.Status201Created);
}
