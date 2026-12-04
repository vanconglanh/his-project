using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProDiabHis.Api.Filters;
using ProDiabHis.Application.LegalEntities;

namespace ProDiabHis.Api.Controllers;

/// <summary>Quản lý pháp nhân (Hệ thống → Pháp nhân → Chi nhánh → Kho). Dùng chung quyền cấu hình chi nhánh.</summary>
[ApiController]
[Route("api/v1/admin/legal-entities")]
[Authorize]
[Produces("application/json")]
public class LegalEntitiesController : ControllerBase
{
    private readonly IMediator _mediator;
    public LegalEntitiesController(IMediator mediator) => _mediator = mediator;

    /// <summary>Danh sách pháp nhân của tenant (pháp nhân chính đứng đầu)</summary>
    [HttpGet]
    [RequirePermission("branch.read")]
    public async Task<IActionResult> List(CancellationToken ct = default)
    {
        var r = await _mediator.Send(new ListLegalEntitiesQuery(), ct);
        return Ok(new { data = r.Value });
    }

    /// <summary>Tạo pháp nhân</summary>
    [HttpPost]
    [RequirePermission("branch.update")]
    public async Task<IActionResult> Create([FromBody] SaveLegalEntityRequest request, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new SaveLegalEntityCommand(null, request), ct), created: true);

    /// <summary>Sửa pháp nhân (tên, MST, địa chỉ, mã CSKCB...)</summary>
    [HttpPut("{id:int}")]
    [RequirePermission("branch.update")]
    public async Task<IActionResult> Update(int id, [FromBody] SaveLegalEntityRequest request, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new SaveLegalEntityCommand(id, request), ct));

    /// <summary>Đặt làm pháp nhân chính (dùng cho hoá đơn/BHYT khi chi nhánh chưa gán pháp nhân)</summary>
    [HttpPost("{id:int}/set-primary")]
    [RequirePermission("branch.update")]
    public async Task<IActionResult> SetPrimary(int id, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new SetPrimaryLegalEntityCommand(id), ct));

    private IActionResult ToResult(ProDiabHis.Application.Common.Result<LegalEntityDto> r, bool created = false)
    {
        if (!r.IsSuccess)
        {
            var body = new { error = new { code = r.ErrorCode, message = r.ErrorMessage } };
            return r.ErrorCode == "LEGAL_ENTITY_NOT_FOUND" ? NotFound(body) : UnprocessableEntity(body);
        }
        return created ? StatusCode(201, new { data = r.Value }) : Ok(new { data = r.Value });
    }
}
