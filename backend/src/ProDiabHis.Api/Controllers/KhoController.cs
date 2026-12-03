using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProDiabHis.Api.Filters;
using ProDiabHis.Application.Pharmacy.Kho;

namespace ProDiabHis.Api.Controllers;

/// <summary>
/// Module Kho theo Figma "2. Kho", dot 2A: Ton kho (06.1, K-401 doc), Bao cao kho (06.4, K-502), Tong quan kho (01.1, K-503).
/// Pham vi kho: nhan su duoc gan kho chi thay kho minh; quyen warehouse.view_all thay moi kho (kiem o handler).
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/pharmacy/kho")]
public class KhoController : ControllerBase
{
    private readonly IMediator _mediator;
    public KhoController(IMediator mediator) => _mediator = mediator;

    /// <summary>Danh sách kho người dùng được xem (bộ chọn kho).</summary>
    [HttpGet("warehouses")]
    [RequirePermission("warehouse.read")]
    public async Task<IActionResult> Warehouses(CancellationToken ct)
    {
        var r = await _mediator.Send(new ListKhoWarehousesQuery(), ct);
        return Ok(new { data = r.Value });
    }

    /// <summary>Tồn kho theo lô: lọc kho, tìm tên/mã/hoạt chất, loại hàng, số lô, tình trạng, SL nhập/xuất trong khoảng ngày.</summary>
    [HttpGet("stock")]
    [RequirePermission("warehouse.read")]
    public async Task<IActionResult> Stock(
        [FromQuery] int? warehouse_id, [FromQuery] string? q, [FromQuery] string? item_type, [FromQuery] string? lot,
        [FromQuery] string? status, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        var r = await _mediator.Send(new KhoStockQuery(warehouse_id, q, item_type, lot, status, from, to), ct);
        return r.IsSuccess ? Ok(new { data = r.Value }) : Error(r.ErrorCode, r.ErrorMessage);
    }

    /// <summary>Tổng quan kho: thẻ việc cần làm kèm danh sách tương ứng.</summary>
    [HttpGet("dashboard")]
    [RequirePermission("warehouse.read")]
    public async Task<IActionResult> Dashboard([FromQuery] int? warehouse_id, CancellationToken ct)
    {
        var r = await _mediator.Send(new KhoDashboardQuery(warehouse_id), ct);
        return r.IsSuccess ? Ok(new { data = r.Value }) : Error(r.ErrorCode, r.ErrorMessage);
    }

    /// <summary>Báo cáo kho: stock-card | inout | below-min | controlled | in-transit.</summary>
    [HttpGet("reports/{type}")]
    [RequirePermission("warehouse.read")]
    public async Task<IActionResult> Report(string type,
        [FromQuery] int? warehouse_id, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] string? item_type, [FromQuery] bool by_lot, [FromQuery] string? drug, [FromQuery] string? lot,
        CancellationToken ct)
    {
        var r = await _mediator.Send(new KhoReportQuery(type, warehouse_id, from, to, item_type, by_lot, drug, lot), ct);
        return r.IsSuccess ? Ok(new { data = r.Value }) : Error(r.ErrorCode, r.ErrorMessage);
    }

    /// <summary>Xuất báo cáo kho ra Excel (format=xlsx) hoặc PDF (format=pdf).</summary>
    [HttpGet("reports/{type}/export")]
    [RequirePermission("warehouse.read")]
    public async Task<IActionResult> Export(string type, [FromQuery] string format,
        [FromQuery] int? warehouse_id, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] string? item_type, [FromQuery] bool by_lot, [FromQuery] string? drug, [FromQuery] string? lot,
        CancellationToken ct)
    {
        var q = new KhoReportQuery(type, warehouse_id, from, to, item_type, by_lot, drug, lot);
        var r = await _mediator.Send(new KhoReportExportQuery(q, format), ct);
        if (!r.IsSuccess) return Error(r.ErrorCode, r.ErrorMessage);
        return File(r.Value!.Content, r.Value.ContentType, r.Value.FileName);
    }

    private IActionResult Error(string? code, string? message)
    {
        var err = new { error = new { code, message } };
        return code switch
        {
            "WAREHOUSE_FORBIDDEN" => StatusCode(403, err),
            "KHO_DRUG_NOT_FOUND" => NotFound(err),
            _ => BadRequest(err),
        };
    }
}
