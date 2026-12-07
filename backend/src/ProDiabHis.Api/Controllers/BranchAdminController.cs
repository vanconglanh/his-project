using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProDiabHis.Api.Filters;
using ProDiabHis.Application.BranchAdmin;

namespace ProDiabHis.Api.Controllers;

/// <summary>
/// Quan tri phan cap phap nhan / chi nhanh theo Figma 657-2: tong quan, vong doi chi nhanh,
/// nhan su va phan quyen, cau hinh phap nhan, danh muc va gia chi nhanh, nhat ky.
/// </summary>
[ApiController]
[Authorize]
[Produces("application/json")]
public class BranchAdminController : ControllerBase
{
    private readonly IMediator _mediator;
    public BranchAdminController(IMediator mediator) => _mediator = mediator;

    // ─── 01.1 Tong quan phap nhan (chi doc) ──────────────────────────────────

    /// <summary>Tổng quan pháp nhân: thẻ tổng, thẻ từng chi nhánh, việc chờ duyệt xuyên chi nhánh (chỉ đọc)</summary>
    [HttpGet("api/v1/admin/legal-entity-overview")]
    [RequirePermission("branch.read")]
    public async Task<IActionResult> Overview([FromQuery] int? branchId, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new GetLegalEntityOverviewQuery(branchId), ct));

    // ─── 01.2 / 01.7 Vong doi chi nhanh ──────────────────────────────────────

    /// <summary>Kiểm tra điều kiện đóng / tạm ngưng / mở lại chi nhánh (action = close | suspend | reopen)</summary>
    [HttpGet("api/v1/branches/{id:int}/lifecycle-check")]
    [RequirePermission("branch.update")]
    public async Task<IActionResult> LifecycleCheck(int id, [FromQuery] string action, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new GetBranchLifecycleCheckQuery(id, action), ct));

    /// <summary>Tạm ngưng chi nhánh (chỉ khi đạt đủ điều kiện)</summary>
    [HttpPost("api/v1/branches/{id:int}/suspend")]
    [RequirePermission("branch.update")]
    public async Task<IActionResult> Suspend(int id, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new ChangeBranchLifecycleCommand(id, "suspend"), ct));

    /// <summary>Đóng chi nhánh (không xoá dữ liệu; đã đóng thì không mở lại)</summary>
    [HttpPost("api/v1/branches/{id:int}/close")]
    [RequirePermission("branch.update")]
    public async Task<IActionResult> Close(int id, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new ChangeBranchLifecycleCommand(id, "close"), ct));

    /// <summary>Mở lại chi nhánh đang tạm ngưng</summary>
    [HttpPost("api/v1/branches/{id:int}/reopen")]
    [RequirePermission("branch.update")]
    public async Task<IActionResult> Reopen(int id, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new ChangeBranchLifecycleCommand(id, "reopen"), ct));

    /// <summary>3 điều kiện chuyển chi nhánh sang Đang hoạt động (kho, cấu hình danh mục, nhân sự)</summary>
    [HttpGet("api/v1/branches/{id:int}/activation-conditions")]
    [RequirePermission("branch.read")]
    public async Task<IActionResult> ActivationConditions(int id, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new GetActivationConditionsQuery(id), ct));

    // ─── 01.3 Nhan su va phan quyen ──────────────────────────────────────────

    /// <summary>Ma trận người dùng × chi nhánh × vai trò (cấp pháp nhân)</summary>
    [HttpGet("api/v1/admin/branch-staff/matrix")]
    [RequirePermission("branch.assign_user")]
    public async Task<IActionResult> StaffMatrix(CancellationToken ct = default)
        => ToResult(await _mediator.Send(new GetStaffMatrixQuery(), ct));

    /// <summary>Thêm gán quyền; từ chối tự gán / tự nâng quyền (SELF_ASSIGN_FORBIDDEN)</summary>
    [HttpPost("api/v1/admin/branch-staff/assignments")]
    [RequirePermission("branch.assign_user")]
    public async Task<IActionResult> AddAssignment([FromBody] CreateStaffAssignmentRequest request, CancellationToken ct = default)
    {
        var r = await _mediator.Send(new CreateStaffAssignmentCommand(request), ct);
        if (!r.IsSuccess)
            return StatusCode(r.ErrorCode is "SELF_ASSIGN_FORBIDDEN" or "ROLE_GRANT_FORBIDDEN" or "BRANCH_FORBIDDEN" ? 403 : 422,
                new { error = new { code = r.ErrorCode, message = r.ErrorMessage } });
        return StatusCode(201, new { data = r.Value });
    }

    /// <summary>Gán một người dùng vào nhiều chi nhánh cùng lúc (cùng vai trò, cùng hiệu lực). Lỗi ở một chi nhánh thì không gán chi nhánh nào.</summary>
    [HttpPost("api/v1/admin/branch-staff/assignments/bulk")]
    [RequirePermission("branch.assign_user")]
    public async Task<IActionResult> AddAssignmentsBulk([FromBody] CreateStaffAssignmentsBulkRequest request, CancellationToken ct = default)
    {
        var r = await _mediator.Send(new CreateStaffAssignmentsBulkCommand(request), ct);
        if (!r.IsSuccess)
            return StatusCode(r.ErrorCode is "SELF_ASSIGN_FORBIDDEN" or "ROLE_GRANT_FORBIDDEN" or "BRANCH_FORBIDDEN" ? 403 : 422,
                new { error = new { code = r.ErrorCode, message = r.ErrorMessage } });
        return StatusCode(201, new { data = r.Value });
    }

    /// <summary>Gỡ gán quyền (ghi nhật ký giá trị cũ)</summary>
    [HttpDelete("api/v1/admin/branch-staff/assignments/{id}")]
    [RequirePermission("branch.assign_user")]
    public async Task<IActionResult> RemoveAssignment(string id, CancellationToken ct = default)
    {
        var r = await _mediator.Send(new RevokeStaffAssignmentCommand(id), ct);
        if (!r.IsSuccess)
            return StatusCode(r.ErrorCode switch
                {
                    "ASSIGNMENT_NOT_FOUND" => 404,
                    "BRANCH_FORBIDDEN" or "ROLE_GRANT_FORBIDDEN" => 403,
                    _ => 422
                },
                new { error = new { code = r.ErrorCode, message = r.ErrorMessage } });
        return NoContent();
    }

    /// <summary>Nhân sự chi nhánh (chỉ xem). Chi nhánh khác chi nhánh được gán → 403 BRANCH_FORBIDDEN</summary>
    [HttpGet("api/v1/admin/branch-staff/branches/{branchId:int}")]
    [RequirePermission("branch.read")]
    public async Task<IActionResult> BranchStaff(int branchId, CancellationToken ct = default)
    {
        var r = await _mediator.Send(new GetBranchStaffQuery(branchId), ct);
        if (!r.IsSuccess)
            return StatusCode(r.ErrorCode == "BRANCH_FORBIDDEN" ? 403 : 404,
                new { error = new { code = r.ErrorCode, message = r.ErrorMessage } });
        return Ok(new { data = r.Value });
    }

    // ─── 01.4 Cau hinh phap nhan ─────────────────────────────────────────────

    /// <summary>Cấu hình pháp nhân: thông tin pháp lý, mặc định cho chi nhánh, bảng giá trị theo chi nhánh</summary>
    [HttpGet("api/v1/admin/legal-entities/{id:int}/config")]
    [RequirePermission("branch.read")]
    public async Task<IActionResult> GetConfig(int id, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new GetLegalEntityConfigQuery(id), ct));

    /// <summary>Lưu cấu hình pháp nhân (ghi nhật ký giá trị cũ → mới)</summary>
    [HttpPut("api/v1/admin/legal-entities/{id:int}/config")]
    [RequirePermission("branch.update")]
    public async Task<IActionResult> SaveConfig(int id, [FromBody] SaveLegalEntityConfigRequest request, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new SaveLegalEntityConfigCommand(id, request), ct));

    /// <summary>Ghi đè riêng theo chi nhánh: hạn công nợ, petty cash, tiền tố chứng từ (null = lấy mặc định pháp nhân)</summary>
    [HttpPut("api/v1/admin/legal-entities/{id:int}/branches/{branchId:int}/override")]
    [RequirePermission("branch.update")]
    public async Task<IActionResult> SaveOverride(int id, int branchId, [FromBody] SaveBranchOverrideRequest request, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new SaveBranchOverrideCommand(id, branchId, request), ct));

    // ─── 01.5 Danh muc va gia chi nhanh ──────────────────────────────────────

    /// <summary>Danh mục thuốc và giá của một chi nhánh (giá chuẩn, giá chi nhánh, bán/không bán)</summary>
    [HttpGet("api/v1/admin/branch-catalog")]
    [RequirePermission("branch.read")]
    public async Task<IActionResult> Catalog([FromQuery] int branchId, [FromQuery] string? q, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new GetBranchCatalogQuery(branchId, q), ct));

    /// <summary>Sao chép cấu hình danh mục từ danh mục pháp nhân hoặc chi nhánh khác sang chi nhánh đích</summary>
    [HttpPost("api/v1/admin/branch-catalog/copy")]
    [RequirePermission("drug.price_override")]
    public async Task<IActionResult> CopyCatalog([FromBody] CopyCatalogRequest request, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new CopyBranchCatalogCommand(request), ct));

    /// <summary>Lưu các dòng đã sửa trong bảng danh mục chi nhánh (giá chi nhánh, bán / không bán)</summary>
    [HttpPut("api/v1/admin/branch-catalog")]
    [RequirePermission("drug.price_override")]
    public async Task<IActionResult> SaveCatalog([FromBody] SaveBranchCatalogRequest request, CancellationToken ct = default)
        => ToResult(await _mediator.Send(new SaveBranchCatalogCommand(request), ct));

    // ─── 01.9 Nhat ky ────────────────────────────────────────────────────────

    /// <summary>Nhật ký thay đổi cấu hình, gán quyền, trạng thái chi nhánh, giá (chỉ đọc)</summary>
    [HttpGet("api/v1/admin/change-logs")]
    [RequirePermission("branch.read")]
    public async Task<IActionResult> ChangeLogs([FromQuery] string? type, [FromQuery] int? branchId,
        [FromQuery(Name = "branch_id")] int? branchIdSnake,
        [FromQuery] int page = 1, [FromQuery] int? pageSize = null,
        [FromQuery(Name = "page_size")] int? pageSizeSnake = null, CancellationToken ct = default)
        => ToPagedResult(await _mediator.Send(new ListAdminChangeLogsQuery(type, branchId ?? branchIdSnake, page, pageSize ?? pageSizeSnake ?? 50), ct));

    /// <summary>Nhật ký truy cập hồ sơ bệnh nhân liên chi nhánh (chỉ đọc)</summary>
    [HttpGet("api/v1/admin/patient-access-logs")]
    [RequirePermission("audit.review")]
    public async Task<IActionResult> PatientAccessLogs([FromQuery] int page = 1, [FromQuery] int? pageSize = null,
        [FromQuery(Name = "page_size")] int? pageSizeSnake = null, CancellationToken ct = default)
        => ToPagedResult(await _mediator.Send(new ListPatientAccessLogsQuery(page, pageSize ?? pageSizeSnake ?? 50), ct));

    // Review r1 M1: tra { data, meta } giong BranchesController.ListBranches de FE phan trang.
    private IActionResult ToPagedResult<T>(ProDiabHis.Application.Common.Result<ProDiabHis.Application.Common.PagedResult<T>> r)
    {
        if (!r.IsSuccess) return ToResult(r);
        var p = r.Value!;
        return Ok(new { data = p.Items, meta = new { page = p.Page, page_size = p.PageSize, total = p.Total, total_pages = p.TotalPages } });
    }

    private IActionResult ToResult<T>(ProDiabHis.Application.Common.Result<T> r)
    {
        if (r.IsSuccess) return Ok(new { data = r.Value });
        var body = new { error = new { code = r.ErrorCode, message = r.ErrorMessage, details = r.ErrorDetails } };
        return r.ErrorCode switch
        {
            "BRANCH_NOT_FOUND" or "LEGAL_ENTITY_NOT_FOUND" => NotFound(body),
            "BRANCH_FORBIDDEN" or "ROLE_GRANT_FORBIDDEN" => StatusCode(403, body),
            _ => UnprocessableEntity(body)
        };
    }
}
