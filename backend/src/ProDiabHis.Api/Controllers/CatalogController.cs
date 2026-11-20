using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProDiabHis.Application.Catalog;

namespace ProDiabHis.Api.Controllers;

/// <summary>Danh mục đơn vị hành chính dùng chung (GLOBAL, không lọc tenant). Chỉ cần đăng nhập.</summary>
[ApiController]
[Route("api/v1/catalog")]
[Authorize]
public class CatalogController : ControllerBase
{
    private readonly IMediator _mediator;

    public CatalogController(IMediator mediator) => _mediator = mediator;

    /// <summary>Danh sách tỉnh/thành phố</summary>
    [HttpGet("provinces")]
    public async Task<IActionResult> Provinces(CancellationToken ct)
    {
        var result = await _mediator.Send(new GetProvincesQuery(), ct);
        return Ok(new { data = result.Value });
    }

    /// <summary>Danh sách quận/huyện thuộc một tỉnh/thành (bắt buộc provinceCode)</summary>
    [HttpGet("districts")]
    public async Task<IActionResult> Districts([FromQuery] string? provinceCode, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(provinceCode))
            return BadRequest(Error("Thiếu tham số provinceCode"));
        var result = await _mediator.Send(new GetDistrictsQuery(provinceCode.Trim()), ct);
        return Ok(new { data = result.Value });
    }

    /// <summary>
    /// Danh sách phường/xã: theo quận/huyện (districtCode) hoặc trực tiếp theo tỉnh/thành (provinceCode,
    /// bỏ qua cấp huyện — HIS-018). Kết quả theo tỉnh kèm district_code/district_name để phân biệt tên trùng.
    /// </summary>
    [HttpGet("wards")]
    public async Task<IActionResult> Wards([FromQuery] string? districtCode, [FromQuery] string? provinceCode, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(districtCode) && !string.IsNullOrWhiteSpace(provinceCode))
        {
            var byProvince = await _mediator.Send(new GetWardsByProvinceQuery(provinceCode.Trim()), ct);
            return Ok(new { data = byProvince.Value });
        }
        if (string.IsNullOrWhiteSpace(districtCode))
            return BadRequest(Error("Thiếu tham số districtCode hoặc provinceCode"));
        var result = await _mediator.Send(new GetWardsQuery(districtCode.Trim()), ct);
        return Ok(new { data = result.Value });
    }

    private static object Error(string message) =>
        new { error = new { code = "VALIDATION_ERROR", message, details = new { } } };
}
