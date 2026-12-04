using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProDiabHis.Api.Filters;
using ProDiabHis.Application.Pharmacy.Approvals;

namespace ProDiabHis.Api.Controllers;

/// <summary>Kho dot 5 (K-501): kiem ke theo kho, phieu dieu chinh ton duyet qua engine (/pharmacy/approvals).</summary>
[ApiController]
[Authorize]
public class WarehouseStocktakesController : ControllerBase
{
    private readonly IMediator _mediator;
    public WarehouseStocktakesController(IMediator mediator) => _mediator = mediator;

    /// <summary>Danh sách phiên kiểm kê / lịch sử điều chỉnh (lọc status=APPROVED).</summary>
    [HttpGet("api/v1/pharmacy/stocktakes")]
    [RequirePermission("stocktake.read")]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] int? warehouse_id,
        [FromQuery] int page = 1, [FromQuery] int page_size = 50, CancellationToken ct = default)
        => WarehouseApprovalsController.ToPaged(await _mediator.Send(new ListStocktakesQuery(status, warehouse_id, page, page_size), ct));

    /// <summary>Chi tiết phiên kiểm kê: tồn hệ thống, SL đếm, chênh lệch, lý do.</summary>
    [HttpGet("api/v1/pharmacy/stocktakes/{id}")]
    [RequirePermission("stocktake.read")]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new GetStocktakeQuery(id), ct));

    /// <summary>Mở phiên kiểm kê cho kho: chụp tồn hệ thống theo lô.</summary>
    [HttpPost("api/v1/pharmacy/stocktakes")]
    [RequirePermission("stocktake.write")]
    public async Task<IActionResult> Create([FromBody] StocktakeCreateRequest body, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new CreateStocktakeCommand(body), ct), StatusCodes.Status201Created);

    /// <summary>Nhập SL đếm và lý do lệch (phiên Dự thảo). Tồn chưa đổi.</summary>
    [HttpPut("api/v1/pharmacy/stocktakes/{id}")]
    [RequirePermission("stocktake.write")]
    public async Task<IActionResult> Update(string id, [FromBody] StocktakeUpdateRequest body, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new UpdateStocktakeCommand(id, body), ct));

    /// <summary>Gửi duyệt phiếu điều chỉnh / thu hồi / hủy phiên. Tồn chỉ đổi khi kế toán duyệt.</summary>
    [HttpPost("api/v1/pharmacy/stocktakes/{id}/{op:regex(^(submit|recall|cancel)$)}")]
    [RequirePermission("stocktake.write")]
    public async Task<IActionResult> Action(string id, string op, CancellationToken ct)
        => WarehouseApprovalsController.ToResult(await _mediator.Send(new StocktakeActionCommand(id, op), ct));

    /// <summary>In phieu kiem ke / dieu chinh ton (PDF)</summary>
    [HttpGet("api/v1/pharmacy/stocktakes/{id}/pdf")]
    [RequirePermission("stocktake.read")]
    public Task<IActionResult> Print(string id, CancellationToken ct) => WarehouseApprovalsController.PrintAsync(_mediator, "stocktake", id, ct);
}
