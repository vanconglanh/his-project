using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.BranchAdmin;

// Quan tri phan cap phap nhan / chi nhanh theo Figma 657-2. Doc bang Dapper, moi truy van loc theo tenant_id.

// ─── Commands & Queries ───────────────────────────────────────────────────────

public record GetLegalEntityOverviewQuery(int? BranchId) : IRequest<Result<LegalEntityOverviewDto>>;
public record GetBranchLifecycleCheckQuery(int BranchId, string Action) : IRequest<Result<BranchLifecycleCheckDto>>;
public record ChangeBranchLifecycleCommand(int BranchId, string Action) : IRequest<Result<ProDiabHis.Application.Branches.BranchDto>>;
public record GetActivationConditionsQuery(int BranchId) : IRequest<Result<ActivationConditionsDto>>;
public record GetStaffMatrixQuery : IRequest<Result<StaffMatrixDto>>;
public record CreateStaffAssignmentCommand(CreateStaffAssignmentRequest Request) : IRequest<Result<StaffAssignmentDto>>;
public record CreateStaffAssignmentsBulkCommand(CreateStaffAssignmentsBulkRequest Request) : IRequest<Result<List<StaffAssignmentDto>>>;
public record RevokeStaffAssignmentCommand(string AssignmentId) : IRequest<Result<bool>>;
public record GetBranchStaffQuery(int BranchId) : IRequest<Result<List<BranchStaffRowDto>>>;
public record GetLegalEntityConfigQuery(int LegalEntityId) : IRequest<Result<LegalEntityConfigDto>>;
public record SaveLegalEntityConfigCommand(int LegalEntityId, SaveLegalEntityConfigRequest Request) : IRequest<Result<LegalEntityConfigDto>>;
public record SaveBranchOverrideCommand(int LegalEntityId, int BranchId, SaveBranchOverrideRequest Request) : IRequest<Result<LegalEntityConfigDto>>;
public record GetBranchCatalogQuery(int BranchId, string? Q) : IRequest<Result<BranchCatalogDto>>;
public record CopyBranchCatalogCommand(CopyCatalogRequest Request) : IRequest<Result<BranchCatalogDto>>;
public record SaveBranchCatalogCommand(SaveBranchCatalogRequest Request) : IRequest<Result<BranchCatalogDto>>;
public record ListAdminChangeLogsQuery(string? Type, int? BranchId, int Page, int PageSize) : IRequest<Result<PagedResult<AdminChangeLogDto>>>;
public record ListPatientAccessLogsQuery(int Page, int PageSize) : IRequest<Result<PagedResult<PatientAccessLogDto>>>;

// ─── Helper dung chung ────────────────────────────────────────────────────────

internal static class AdminChangeLog
{
    /// <summary>Ghi nhat ky thay doi quan tri (chi them, khong co API sua/xoa).</summary>
    public static Task WriteAsync(IDbConnection conn, int tenantId, ICurrentUser user, string type, string? label,
        int? branchId, string? oldValue, string? newValue, IDbTransaction? tx = null)
        => conn.ExecuteAsync(
            @"INSERT INTO diab_his_sys_admin_change_logs
                (id, tenant_id, changed_at, actor_user_id, actor_name, change_type, object_label, branch_id, old_value, new_value)
              VALUES (UUID(), @tenantId, NOW(), @actor,
                      COALESCE((SELECT u.full_name FROM diab_his_sec_users u WHERE u.id = @actor LIMIT 1), @email),
                      @type, @label, @branchId, @oldValue, @newValue)",
            new
            {
                tenantId,
                actor = user.UserId?.ToString(),
                email = user.Email,
                type,
                label = Trunc(label, 300),
                branchId,
                oldValue = Trunc(oldValue, 500),
                newValue = Trunc(newValue, 500)
            }, tx);

    private static string? Trunc(string? v, int max) => v is { Length: var n } && n > max ? v[..max] : v;
}

/// <summary>Pham vi chi nhanh cho man doc xuyen chi nhanh (Tong quan phap nhan).</summary>
public static class BranchAdminScope
{
    /// <summary>true = bi gioi han trong AllowedBranchIds. Co quyen branch.cross_view (hoac dang o che do Tat ca) thi thay moi chi nhanh.</summary>
    public static bool IsScoped(bool hasCrossView, bool ignoreBranchFilter) => !hasCrossView && !ignoreBranchFilter;

    /// <summary>
    /// Review r1 M2: thao tac tren 1 chi nhanh cu the (id lay tu body/route, khong qua X-Branch-Id) phai nam trong pham vi.
    /// Co branch.cross_view hoac che do Tat ca chi nhanh -> moi chi nhanh; nguoc lai chi AllowedBranchIds.
    /// </summary>
    public static bool CanAccess(bool hasCrossView, bool ignoreBranchFilter, IEnumerable<int> allowedBranchIds, int branchId)
        => !IsScoped(hasCrossView, ignoreBranchFilter) || allowedBranchIds.Contains(branchId);

    internal static bool CanAccess(IPermissionChecker perm, IBranchProvider branch, int branchId)
        => CanAccess(perm.HasPermission("branch.cross_view"), branch.IgnoreBranchFilter, branch.AllowedBranchIds, branchId);

    internal const string ForbiddenMessage = "Không có quyền thao tác trên chi nhánh này";
}

/// <summary>
/// Dong bo hieu luc vai tro (review r1 B1): diab_his_sec_user_branch_roles (start_date/end_date) -> diab_his_sec_user_roles
/// (nguon quyen thuc thi, dua vao JWT o lan dang nhap / refresh token ke tiep). Job StaffRoleEffectiveSyncJob goi dinh ky.
/// LUU Y: user_roles khong co branch_id. 35_review_r1 (doc lap) M1 - phuong an (a): BranchScopeMiddleware loai khoi quyen
/// cua request cac vai tro khong hieu luc tai chi nhanh dang lam viec (BranchRoleScopeRules). CheckGrantAsync van chan
/// nguoi gan khong phai admin gan cho user co chi nhanh ngoai pham vi (phong thu nhieu lop cho che do Tat ca chi nhanh).
/// </summary>
public static class StaffRoleSync
{
    /// <summary>Dieu kien SQL "dong gan dang co hieu luc hom nay" (khong co alias bang).</summary>
    public const string EffectivePredicate = "start_date <= CURDATE() AND (end_date IS NULL OR end_date >= CURDATE())";

    public static Task<int> CountOtherAdminsAsync(IDbConnection conn, int tenantId, string userId, IDbTransaction? tx = null)
        => conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(DISTINCT ur.user_id) FROM diab_his_sec_user_roles ur
                JOIN diab_his_sec_roles r ON r.id = ur.role_id
                JOIN diab_his_sec_users u ON u.id = ur.user_id AND u.deleted_at IS NULL
               WHERE ur.tenant_id = @tenantId AND r.code = 'admin' AND ur.user_id <> @userId",
            new { tenantId, userId }, tx);

    private class Row
    {
        public string Id { get; set; } = "";
        public int TenantId { get; set; }
        public string UserId { get; set; } = "";
        public string RoleId { get; set; } = "";
        public int? BranchId { get; set; }
        public string? RoleCode { get; set; }
        public bool Granted { get; set; }
        public bool OpenedBranch { get; set; }
    }

    /// <summary>
    /// Cap vai tro that cho dong gan <paramref name="assignmentId"/> (dang co hieu luc). Review r1 M2: chi dat granted_at khi
    /// INSERT IGNORE thuc su chen, hoac vai tro da do bang gan cap (dong khac cung vai tro da granted). Tra ve true neu da danh dau.
    /// </summary>
    public static async Task<bool> GrantRoleAsync(IDbConnection conn, int tenantId, string userId, string roleId, string assignmentId,
        IDbTransaction? tx = null)
    {
        var p = new { tenantId, userId, roleId, assignmentId };
        var inserted = await conn.ExecuteAsync(
            "INSERT IGNORE INTO diab_his_sec_user_roles (user_id, role_id, tenant_id) VALUES (@userId, @roleId, @tenantId)", p, tx);
        var owned = inserted > 0 || await conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(*) FROM diab_his_sec_user_branch_roles
               WHERE tenant_id = @tenantId AND user_id = @userId AND role_id = @roleId AND is_active = 1
                 AND granted_at IS NOT NULL AND id <> @assignmentId", p, tx) > 0;
        if (!StaffAssignmentRules.ShouldMarkGranted(inserted, owned)) return false;
        await conn.ExecuteAsync(
            "UPDATE diab_his_sec_user_branch_roles SET granted_at = NOW() WHERE id = @assignmentId AND tenant_id = @tenantId", p, tx);
        return true;
    }

    /// <summary>
    /// Mo quyen vao chi nhanh (user_branches) cho dong gan <paramref name="assignmentId"/> dang co hieu luc (review r1 M1).
    /// 35_review_r1 M1: chi danh dau opened_branch_at khi chinh dong gan INSERT/khoi phuc user_branches, hoac quyen vao chi
    /// nhanh da thuoc bang gan (dong khac tai chi nhanh da danh dau). Tra ve true neu da danh dau.
    /// </summary>
    public static async Task<bool> EnsureUserBranchAsync(IDbConnection conn, int tenantId, string userId, int branchId, string assignmentId,
        IDbTransaction? tx = null)
    {
        var p = new { tenantId, userId, branchId, assignmentId };
        var ubId = await conn.ExecuteScalarAsync<string?>(
            "SELECT id FROM diab_his_sec_user_branches WHERE user_id = @userId AND branch_id = @branchId AND tenant_id = @tenantId LIMIT 1", p, tx);
        int changed;
        if (ubId == null)
            changed = await conn.ExecuteAsync(
                @"INSERT INTO diab_his_sec_user_branches (id, tenant_id, user_id, branch_id, is_primary, created_at, updated_at)
                  VALUES (UUID(), @tenantId, @userId, @branchId, 0, NOW(), NOW())", p, tx);
        else
            changed = await conn.ExecuteAsync(
                "UPDATE diab_his_sec_user_branches SET deleted_at = NULL, updated_at = NOW() WHERE id = @id AND deleted_at IS NOT NULL",
                new { id = ubId }, tx);
        var owned = changed > 0 || await conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(*) FROM diab_his_sec_user_branch_roles
               WHERE tenant_id = @tenantId AND user_id = @userId AND branch_id = @branchId AND is_active = 1
                 AND opened_branch_at IS NOT NULL AND id <> @assignmentId", p, tx) > 0;
        if (!StaffAssignmentRules.ShouldMarkBranchOpened(changed > 0, owned)) return false;
        await conn.ExecuteAsync(
            "UPDATE diab_his_sec_user_branch_roles SET opened_branch_at = NOW() WHERE id = @assignmentId AND tenant_id = @tenantId", p, tx);
        return true;
    }

    /// <summary>
    /// Review r1 M1: sau khi ngung 1 dong gan tai chi nhanh, go user_branches CHI KHI dong do da mo user_branches
    /// (opened_branch_at) va user khong con dong hieu luc nao tai chi nhanh. Con dong hieu luc → chuyen "so huu" sang cac dong
    /// con lai. user_branches co san tu man Quan ly nguoi dung khong bao gio bi go. Khong go chi nhanh chinh (is_primary).
    /// </summary>
    public static async Task<bool> ReleaseUserBranchIfUnusedAsync(IDbConnection conn, int tenantId, string userId, int branchId,
        bool rowOpenedBranch, IDbTransaction? tx = null)
    {
        if (!rowOpenedBranch) return false;
        var p = new { tenantId, userId, branchId };
        var remaining = await conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(*) FROM diab_his_sec_user_branch_roles
               WHERE tenant_id = @tenantId AND user_id = @userId AND branch_id = @branchId AND is_active = 1 AND " + EffectivePredicate, p, tx);
        if (!StaffAssignmentRules.ShouldReleaseUserBranch(rowOpenedBranch, remaining))
        {
            await conn.ExecuteAsync(
                @"UPDATE diab_his_sec_user_branch_roles SET opened_branch_at = COALESCE(opened_branch_at, NOW())
                   WHERE tenant_id = @tenantId AND user_id = @userId AND branch_id = @branchId AND is_active = 1 AND " + EffectivePredicate, p, tx);
            return false;
        }
        await conn.ExecuteAsync(
            @"UPDATE diab_his_sec_user_branches SET deleted_at = NOW(), updated_at = NOW()
               WHERE user_id = @userId AND branch_id = @branchId AND tenant_id = @tenantId AND is_primary = 0 AND deleted_at IS NULL", p, tx);
        return true;
    }

    /// <summary>So dong gan khac (con hieu luc hom nay) cung vai tro cua user.</summary>
    public static Task<int> CountEffectiveSameRoleAsync(IDbConnection conn, int tenantId, string userId, string roleId, IDbTransaction? tx = null)
        => conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(*) FROM diab_his_sec_user_branch_roles
               WHERE tenant_id = @tenantId AND user_id = @userId AND role_id = @roleId AND is_active = 1 AND " + EffectivePredicate,
            new { tenantId, userId, roleId }, tx);

    /// <summary>
    /// Dong gan granted bi ngung nhung van con dong hieu luc cung vai tro → chuyen "so huu" vai tro sang cac dong con lai
    /// de lan go/het han sau van thu hoi dung (review r1 M2).
    /// </summary>
    public static Task TransferOwnershipAsync(IDbConnection conn, int tenantId, string userId, string roleId, IDbTransaction? tx = null)
        => conn.ExecuteAsync(
            @"UPDATE diab_his_sec_user_branch_roles SET granted_at = COALESCE(granted_at, NOW())
               WHERE tenant_id = @tenantId AND user_id = @userId AND role_id = @roleId AND is_active = 1 AND " + EffectivePredicate,
            new { tenantId, userId, roleId }, tx);

    /// <summary>
    /// Cap vai tro + mo chi nhanh cho dong toi ngay bat dau; ngung dong het han, go user_branches khong con dung,
    /// thu hoi user_roles neu chinh bang gan da cap va khong con dong hieu luc.
    /// </summary>
    public static async Task<(int Granted, int Revoked, int SkippedLastAdmin)> SyncAsync(IDbConnection conn)
    {
        int granted = 0, revoked = 0, skipped = 0;

        // Dong co granted_at NULL vi vai tro co san tu nguon khac se duoc xet lai moi lan chay (idempotent).
        var due = await conn.QueryAsync<Row>(
            @"SELECT id AS Id, tenant_id AS TenantId, user_id AS UserId, role_id AS RoleId, branch_id AS BranchId
                FROM diab_his_sec_user_branch_roles
               WHERE is_active = 1 AND granted_at IS NULL AND " + EffectivePredicate);
        foreach (var d in due)
        {
            if (d.BranchId.HasValue) await EnsureUserBranchAsync(conn, d.TenantId, d.UserId, d.BranchId.Value, d.Id);
            if (await GrantRoleAsync(conn, d.TenantId, d.UserId, d.RoleId, d.Id)) granted++;
        }

        var expired = (await conn.QueryAsync<Row>(
            @"SELECT a.id AS Id, a.tenant_id AS TenantId, a.user_id AS UserId, a.role_id AS RoleId, a.branch_id AS BranchId,
                     r.code AS RoleCode, a.granted_at IS NOT NULL AS Granted, a.opened_branch_at IS NOT NULL AS OpenedBranch
                FROM diab_his_sec_user_branch_roles a
                JOIN diab_his_sec_roles r ON r.id = a.role_id
               WHERE a.is_active = 1 AND a.end_date IS NOT NULL AND a.end_date < CURDATE()")).ToList();
        foreach (var e in expired)
            await conn.ExecuteAsync(
                "UPDATE diab_his_sec_user_branch_roles SET is_active = 0, updated_at = NOW() WHERE id = @Id AND tenant_id = @TenantId", e);

        // M1: het han → go quyen vao chi nhanh CHI KHI dong het han da mo user_branches (opened_branch_at)
        // va khong con dong hieu luc tai chi nhanh do (35_review_r1 M1).
        foreach (var b in expired.Where(x => x.BranchId.HasValue).GroupBy(x => (x.TenantId, x.UserId, x.BranchId)))
            await ReleaseUserBranchIfUnusedAsync(conn, b.Key.TenantId, b.Key.UserId, b.Key.BranchId!.Value, b.Any(x => x.OpenedBranch));

        // M2: chi thu hoi user_roles do chinh bang gan da cap (granted_at co gia tri) va khi khong con dong nao hieu luc.
        foreach (var g in expired.Where(x => x.Granted).GroupBy(x => (x.TenantId, x.UserId, x.RoleId)))
        {
            var first = g.First();
            var still = await CountEffectiveSameRoleAsync(conn, first.TenantId, first.UserId, first.RoleId);
            if (!StaffAssignmentRules.ShouldRemoveUserRole(true, still))
            {
                await TransferOwnershipAsync(conn, first.TenantId, first.UserId, first.RoleId);
                continue;
            }
            var others = await CountOtherAdminsAsync(conn, first.TenantId, first.UserId);
            if (StaffAssignmentRules.CheckLastAdmin(first.RoleCode, true, others) != null) { skipped++; continue; }
            await conn.ExecuteAsync(
                "DELETE FROM diab_his_sec_user_roles WHERE user_id = @UserId AND role_id = @RoleId AND tenant_id = @TenantId", first);
            revoked++;
        }
        return (granted, revoked, skipped);
    }
}

internal static class BranchAdminSql
{
    public static IDbConnection Open(IDapperConnectionFactory db) => (IDbConnection)db.CreateConnection();

    /// <summary>Kiem tra nguoi goi duoc phep cap/go vai tro va nam trong pham vi chi nhanh (B1). Tra ve loi hoac null.</summary>
    public static async Task<(string Code, string Message)?> CheckGrantAsync(IDbConnection conn, ICurrentUser user, IBranchProvider branch,
        IPermissionChecker perm, string roleId, string roleCode, int? branchId, string targetUserId, IDbTransaction? tx = null)
    {
        var actorIsAdmin = StaffAssignmentRules.IsAdmin(user.RoleCodes);
        if (branchId.HasValue && !branch.IgnoreBranchFilter && !branch.AllowedBranchIds.Contains(branchId.Value))
        {
            // Loi QC 07/12: quan tri cap phap nhan gan/go duoc o moi chi nhanh cung phap nhan (clinic_id) voi chi nhanh
            // minh duoc vao, ke ca khi user_branches cua chinh nguoi gan chi co 1 chi nhanh (vd chi MAIN → gan D1, D7).
            int? targetClinicId = null;
            var actorClinicIds = new List<int>();
            if (actorIsAdmin)
            {
                var tenantId = user.TenantId!.Value;
                targetClinicId = await conn.ExecuteScalarAsync<int?>(
                    @"SELECT clinic_id FROM diab_his_sys_branches
                       WHERE id = @branchId AND tenant_id = @tenantId AND deleted_at IS NULL",
                    new { branchId = branchId.Value, tenantId }, tx);
                var actorBranchIds = branch.AllowedBranchIds.Append(branch.BranchId).Where(b => b > 0).Distinct().ToList();
                if (actorBranchIds.Count > 0)
                    actorClinicIds = (await conn.QueryAsync<int>(
                        @"SELECT DISTINCT clinic_id FROM diab_his_sys_branches
                           WHERE tenant_id = @tenantId AND id IN @actorBranchIds AND clinic_id IS NOT NULL AND deleted_at IS NULL",
                        new { tenantId, actorBranchIds }, tx)).ToList();
            }
            if (!StaffAssignmentRules.CanGrantAtBranch(actorIsAdmin, branch.IgnoreBranchFilter, branch.AllowedBranchIds,
                    branchId.Value, targetClinicId, actorClinicIds))
                return ("BRANCH_FORBIDDEN", "Không có quyền gán quyền tại chi nhánh này.");
        }
        // Vai tro da thuc thi theo chi nhanh (BranchScopeMiddleware); rieng che do Tat ca chi nhanh van gop quyen.
        // Nguoi gan khong phai admin chi duoc gan/go cho user ma moi chi nhanh hien co deu thuoc pham vi cua minh.
        if (!actorIsAdmin)
        {
            var targetBranches = await conn.QueryAsync<int>(
                @"SELECT branch_id FROM diab_his_sec_user_branches
                   WHERE tenant_id = @tenantId AND user_id = @targetUserId AND deleted_at IS NULL",
                new { tenantId = user.TenantId!.Value, targetUserId }, tx);
            var outOfScope = StaffAssignmentRules.CheckTargetUserScope(false, branch.AllowedBranchIds, targetBranches);
            if (outOfScope != null) return outOfScope;
        }
        var codes = (await conn.QueryAsync<string>(
            @"SELECT p.code FROM diab_his_sec_role_permissions rp JOIN diab_his_sec_permissions p ON p.id = rp.permission_id
               WHERE rp.role_id = @roleId", new { roleId }, tx)).ToList();
        var lacking = codes.Where(c => !perm.HasPermission(c)).ToList();
        return StaffAssignmentRules.CheckGrantAuthority(user.RoleCodes, roleCode, user.RoleCodes.Contains("super_admin", StringComparer.OrdinalIgnoreCase), lacking);
    }

    public static async Task<dynamic> GetBranchAsync(IDbConnection conn, int tenantId, int branchId)
        => await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT id, code, name, status, is_default, clinic_id, catalog_source
                FROM diab_his_sys_branches WHERE id = @branchId AND tenant_id = @tenantId AND deleted_at IS NULL",
            new { branchId, tenantId });

    public static async Task<BranchLifecycleCounts> LoadLifecycleCountsAsync(IDbConnection conn, int tenantId, int branchId)
    {
        var c = new BranchLifecycleCounts();
        var p = new { t = tenantId, b = branchId };
        c.OpenShifts = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM diab_his_bil_cashier_shifts WHERE tenant_id = @t AND branch_id = @b AND status = 'OPEN'", p);
        c.StockLines = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM diab_his_pha_stock WHERE tenant_id = @t AND branch_id = @b AND quantity > 0", p);
        c.TransfersInTransit = await conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(*) FROM diab_his_pha_stock_transfers
               WHERE tenant_id = @t AND deleted_at IS NULL AND status = 'IN_TRANSIT' AND (from_branch_id = @b OR to_branch_id = @b)", p);
        c.DraftInvoices = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM diab_his_bil_billing WHERE tenant_id = @t AND branch_id = @b AND status = 'DRAFT' AND deleted_at IS NULL", p);
        c.UnsettledDebts = await conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(*) FROM diab_his_bil_billing
               WHERE tenant_id = @t AND branch_id = @b AND status IN ('FINALIZED','PARTIAL_PAID') AND COALESCE(balance, 0) > 0 AND deleted_at IS NULL", p);
        c.FutureAppointments = await conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(*) FROM diab_his_sch_appointments
               WHERE tenant_id = @t AND branch_id = @b AND appointment_at > NOW()
                 AND status NOT IN ('CANCELLED','COMPLETED','NO_SHOW') AND deleted_at IS NULL", p);
        var wh = await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT code, COALESCE(is_active, 1) AS is_active FROM pha_warehouses
               WHERE tenant_id = @t AND branch_id = @b AND deleted_at IS NULL AND COALESCE(is_central, 0) = 0
               ORDER BY id LIMIT 1", p);
        c.WarehouseCode = wh == null ? null : (string?)wh.code;
        c.WarehouseActive = wh != null && Convert.ToInt32((object)wh.is_active) != 0;
        c.StaffCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(DISTINCT user_id) FROM diab_his_sec_user_branches WHERE tenant_id = @t AND branch_id = @b AND deleted_at IS NULL", p);
        return c;
    }
}

// ─── 01.1 Tong quan phap nhan ─────────────────────────────────────────────────

public class GetLegalEntityOverviewHandler : IRequestHandler<GetLegalEntityOverviewQuery, Result<LegalEntityOverviewDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    private readonly IPermissionChecker _perm;
    public GetLegalEntityOverviewHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch, IPermissionChecker perm)
    { _db = db; _user = user; _branch = branch; _perm = perm; }

    public async Task<Result<LegalEntityOverviewDto>> Handle(GetLegalEntityOverviewQuery q, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        using var conn = BranchAdminSql.Open(_db);
        var dto = new LegalEntityOverviewDto
        {
            LegalEntityName = await conn.ExecuteScalarAsync<string?>(
                @"SELECT COALESCE(name, legal_name) FROM diab_his_sys_clinics
                   WHERE tenant_id = @tenantId AND deleted_at IS NULL ORDER BY is_primary DESC, id LIMIT 1", new { tenantId }) ?? ""
        };

        // Chi nhanh trong pham vi: server tu tinh, khong tin client; chon 1 chi nhanh phai nam trong pham vi.
        // UAT r3 FIG-111: pham vi theo ENTITLEMENT (quyen branch.cross_view) nhu man danh sach chi nhanh, KHONG phu thuoc
        // chi nhanh dang chon o header (X-Branch-Id) — truoc day chon MAIN o header thi tong quan chi con the MAIN.
        var scoped = BranchAdminScope.IsScoped(_perm.HasPermission("branch.cross_view"), _branch.IgnoreBranchFilter); // fail-closed
        var allowed = _branch.AllowedBranchIds.ToList();
        if (q.BranchId.HasValue && scoped && !allowed.Contains(q.BranchId.Value))
            return Result<LegalEntityOverviewDto>.Failure("BRANCH_FORBIDDEN", "Không có quyền xem dữ liệu chi nhánh này");

        var branches = (await conn.QueryAsync<dynamic>(
            @"SELECT b.id, b.code, b.name, b.status,
                     (SELECT w.code FROM pha_warehouses w WHERE w.tenant_id = b.tenant_id AND w.branch_id = b.id
                         AND w.deleted_at IS NULL AND COALESCE(w.is_central, 0) = 0 ORDER BY w.id LIMIT 1) AS warehouse_code
                FROM diab_his_sys_branches b
               WHERE b.tenant_id = @tenantId AND b.deleted_at IS NULL
                 AND (b.status IN ('ACTIVE','SUSPENDED') OR (@branchId IS NOT NULL AND b.status <> 'CLOSED'))
                 AND (@branchId IS NULL OR b.id = @branchId)
               ORDER BY b.sort_order, b.code", new { tenantId, branchId = q.BranchId }))
            .Where(b => !scoped || allowed.Contains((int)b.id)).ToList();

        // Review r1 M3: doanh thu / cong no qua han la so lieu tai chinh -> chi tra khi co quyen dashboard.finance
        // (cung quy tac BM-56 cua man Tong quan). Vai tro chi co branch.read nhan null.
        var canFinance = _perm.HasPermission("dashboard.finance");
        foreach (var b in branches)
        {
            var p = new { t = tenantId, b = (int)b.id };
            var card = new OverviewBranchCardDto
            {
                BranchId = (int)b.id, Code = (string)b.code, Name = (string)b.name,
                WarehouseCode = (string?)b.warehouse_code, Status = (string?)b.status ?? "ACTIVE",
            };
            card.OpenShifts = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM diab_his_bil_cashier_shifts WHERE tenant_id = @t AND branch_id = @b AND status = 'OPEN'", p);
            card.EncountersToday = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM diab_his_enc_encounters WHERE tenant_id = @t AND branch_id = @b AND DATE(started_at) = CURDATE() AND status != 'CANCELLED' AND deleted_at IS NULL", p);
            if (canFinance) card.RevenueToday = await conn.ExecuteScalarAsync<decimal>(
                @"SELECT COALESCE(SUM(paid_amount), 0) FROM diab_his_bil_billing
                   WHERE tenant_id = @t AND branch_id = @b AND DATE(COALESCE(finalized_at, created_at)) = CURDATE()
                     AND status IN ('PAID','PARTIAL_PAID','FINALIZED') AND deleted_at IS NULL", p);
            card.LowStock = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM diab_his_pha_stock WHERE tenant_id = @t AND branch_id = @b AND quantity <= 0", p);
            card.ExpiringSoon = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM diab_his_pha_stock WHERE tenant_id = @t AND branch_id = @b AND exp_date BETWEEN CURDATE() AND DATE_ADD(CURDATE(), INTERVAL 30 DAY)", p);
            if (canFinance) card.OverdueDebt = await conn.ExecuteScalarAsync<decimal>(
                @"SELECT COALESCE(SUM(balance), 0) FROM diab_his_bil_billing
                   WHERE tenant_id = @t AND branch_id = @b AND status IN ('FINALIZED','PARTIAL_PAID')
                     AND payment_due_date IS NOT NULL AND payment_due_date < CURDATE() AND COALESCE(balance, 0) > 0 AND deleted_at IS NULL", p);
            dto.Branches.Add(card);
        }

        dto.BranchCount = dto.Branches.Count;
        dto.EncountersToday = dto.Branches.Sum(x => x.EncountersToday);
        dto.RevenueToday = canFinance ? dto.Branches.Sum(x => x.RevenueToday ?? 0) : null;
        dto.OverdueDebt = canFinance ? dto.Branches.Sum(x => x.OverdueDebt ?? 0) : null;

        // Viec cho duyet xuyen chi nhanh: phieu chuyen kho + phieu duyet kho (hoan tien, huy hoa don, dieu chinh ton...).
        var transfers = (await conn.QueryAsync<dynamic>(
            @"SELECT 'Chuyển kho' AS kind, t.transfer_no AS doc_no, CONCAT(COALESCE(bf.code, '?'), ' → ', COALESCE(bt.code, '?')) AS branch_label,
                     NULL AS maker_name, COALESCE(t.requested_at, t.created_at) AS at_time,
                     t.from_branch_id AS from_id, t.to_branch_id AS to_id, CAST(t.id AS CHAR) AS doc_id
                FROM diab_his_pha_stock_transfers t
                LEFT JOIN diab_his_sys_branches bf ON bf.id = t.from_branch_id
                LEFT JOIN diab_his_sys_branches bt ON bt.id = t.to_branch_id
               WHERE t.tenant_id = @tenantId AND t.deleted_at IS NULL AND t.status = 'PENDING_APPROVAL'
                 AND (@branchId IS NULL OR t.from_branch_id = @branchId OR t.to_branch_id = @branchId)
               ORDER BY at_time", new { tenantId, branchId = q.BranchId }))
            .Where(r => !scoped || allowed.Contains((int)(r.from_id ?? 0)) || allowed.Contains((int)(r.to_id ?? 0))).ToList();

        // Dem phieu cho duyet theo tung the chi nhanh (phieu chuyen kho di/den chi nhanh do).
        var transferEnds = transfers.Select(r => ((int?)r.from_id, (int?)r.to_id)).ToList();
        foreach (var card in dto.Branches)
            card.PendingCount = OverviewRules.CountPendingForBranch(card.BranchId, transferEnds);

        var now = DateTime.Now;
        var pending = new List<OverviewPendingDto>();
        foreach (var r in transfers)
        {
            var at = (DateTime?)r.at_time;
            var hours = at.HasValue ? (now - at.Value).TotalHours : 0;
            pending.Add(new OverviewPendingDto
            {
                DocType = "TRANSFER", DocId = (string?)r.doc_id,
                Kind = (string)r.kind, DocNo = (string?)r.doc_no ?? "", BranchLabel = (string)r.branch_label,
                MakerName = null, SubmittedAt = at, WaitingHours = Math.Max(0, Math.Round(hours, 1)), OverOneDay = hours > 24
            });
        }

        // Phieu duyet kho khong co branch_id => chi hien cho nguoi xem toan pham vi (khong bi gioi han chi nhanh).
        if (!q.BranchId.HasValue && !scoped)
        {
            var approvals = await conn.QueryAsync<dynamic>(
                @"SELECT doc_type, doc_id, doc_no, warehouse_label, maker_name, submitted_at,
                         TIMESTAMPDIFF(MINUTE, submitted_at, UTC_TIMESTAMP()) AS waiting_min
                    FROM diab_his_pha_approval_requests
                   WHERE tenant_id = @tenantId AND status = 'PENDING' AND doc_type <> 'TRANSFER'
                   ORDER BY submitted_at", new { tenantId });
            foreach (var r in approvals)
            {
                object waitingMin = r.waiting_min;
                double mins = waitingMin == null ? 0 : Convert.ToDouble(waitingMin);
                var kind = (string?)r.doc_type switch
                {
                    "PO" => "Đơn đặt hàng", "GRN" => "Phiếu nhập kho", "ADJUSTMENT" => "Điều chỉnh tồn", _ => "Phiếu khác"
                };
                pending.Add(new OverviewPendingDto
                {
                    DocType = (string?)r.doc_type ?? "", DocId = r.doc_id == null ? null : Convert.ToString(r.doc_id),
                    Kind = kind, DocNo = (string?)r.doc_no ?? "", BranchLabel = (string?)r.warehouse_label ?? "",
                    MakerName = (string?)r.maker_name, SubmittedAt = (DateTime?)r.submitted_at,
                    WaitingHours = Math.Round(mins / 60.0, 1), OverOneDay = mins > 24 * 60
                });
            }
        }

        dto.PendingCount = pending.Count;
        dto.PendingOverOneDay = pending.Count(x => x.OverOneDay);
        dto.Pending = pending.OrderByDescending(x => x.WaitingHours).Take(4).ToList();
        return Result<LegalEntityOverviewDto>.Success(dto);
    }
}

// ─── 01.2 Vong doi chi nhanh ──────────────────────────────────────────────────

public class GetBranchLifecycleCheckHandler : IRequestHandler<GetBranchLifecycleCheckQuery, Result<BranchLifecycleCheckDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public GetBranchLifecycleCheckHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<BranchLifecycleCheckDto>> Handle(GetBranchLifecycleCheckQuery q, CancellationToken ct)
    {
        if (!BranchLifecycleRules.IsValidAction(q.Action))
            return Result<BranchLifecycleCheckDto>.Failure("VALIDATION_ERROR", "Thao tác không hợp lệ (close, suspend hoặc reopen).");
        var tenantId = _user.TenantId!.Value;
        using var conn = BranchAdminSql.Open(_db);
        var b = await BranchAdminSql.GetBranchAsync(conn, tenantId, q.BranchId);
        if (b == null) return Result<BranchLifecycleCheckDto>.Failure("BRANCH_NOT_FOUND", "Không tìm thấy chi nhánh");

        var counts = await BranchAdminSql.LoadLifecycleCountsAsync(conn, tenantId, q.BranchId);
        var items = BranchLifecycleRules.BuildItems(q.Action, counts);
        var transition = BranchLifecycleRules.CheckTransition((string?)b.status, q.Action, Convert.ToInt32((object)b.is_default) != 0);
        var can = transition == null && items.All(i => i.Passed);
        return Result<BranchLifecycleCheckDto>.Success(new BranchLifecycleCheckDto
        {
            BranchId = q.BranchId, BranchCode = (string)b.code, Action = q.Action, CurrentStatus = (string?)b.status ?? "ACTIVE",
            CanProceed = can, Title = BranchLifecycleRules.Title(q.Action, (string)b.code, can), Items = items
        });
    }
}

public class ChangeBranchLifecycleHandler : IRequestHandler<ChangeBranchLifecycleCommand, Result<ProDiabHis.Application.Branches.BranchDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    private readonly IPermissionChecker _perm;
    public ChangeBranchLifecycleHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch, IPermissionChecker perm)
    { _db = db; _user = user; _branch = branch; _perm = perm; }

    public async Task<Result<ProDiabHis.Application.Branches.BranchDto>> Handle(ChangeBranchLifecycleCommand cmd, CancellationToken ct)
    {
        if (!BranchAdminScope.CanAccess(_perm, _branch, cmd.BranchId))
            return Result<ProDiabHis.Application.Branches.BranchDto>.Failure("BRANCH_FORBIDDEN", BranchAdminScope.ForbiddenMessage);
        var tenantId = _user.TenantId!.Value;
        using var conn = BranchAdminSql.Open(_db);
        var b = await BranchAdminSql.GetBranchAsync(conn, tenantId, cmd.BranchId);
        if (b == null)
            return Result<ProDiabHis.Application.Branches.BranchDto>.Failure("BRANCH_NOT_FOUND", "Không tìm thấy chi nhánh");

        var current = (string?)b.status ?? "ACTIVE";
        var transition = BranchLifecycleRules.CheckTransition(current, cmd.Action, Convert.ToInt32((object)b.is_default) != 0);
        if (transition != null)
            return Result<ProDiabHis.Application.Branches.BranchDto>.Failure(transition.Value.Code, transition.Value.Message);

        if (cmd.Action == BranchLifecycleRules.Reopen)
        {
            var leErr = await ProDiabHis.Application.Branches.SetBranchStatusHandler.CheckLegalEntityActiveAsync(conn, tenantId, cmd.BranchId);
            if (leErr != null) return leErr;
        }

        var counts = await BranchAdminSql.LoadLifecycleCountsAsync(conn, tenantId, cmd.BranchId);
        var items = BranchLifecycleRules.BuildItems(cmd.Action, counts);
        var failed = items.Where(i => !i.Passed).ToList();
        if (failed.Count > 0)
            return Result<ProDiabHis.Application.Branches.BranchDto>.Failure("BRANCH_LIFECYCLE_BLOCKED",
                BranchLifecycleRules.Title(cmd.Action, (string)b.code, false), new { items });

        var target = BranchLifecycleRules.TargetStatus(cmd.Action);
        await conn.ExecuteAsync(
            "UPDATE diab_his_sys_branches SET status = @target, is_active = @active, updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId",
            new { target, active = target == "ACTIVE" ? 1 : 0, id = cmd.BranchId, tenantId });

        await AdminChangeLog.WriteAsync(conn, tenantId, _user, "BRANCH_STATUS", $"{b.code} · {b.name}", cmd.BranchId,
            StatusLabel(current), StatusLabel(target));

        var dto = await ProDiabHis.Application.Branches.BranchReadModel.GetAsync(conn, cmd.BranchId);
        return Result<ProDiabHis.Application.Branches.BranchDto>.Success(dto!);
    }

    public static string StatusLabel(string status) => status switch
    {
        "ACTIVE" => "Đang hoạt động", "SUSPENDED" => "Tạm ngưng", "CLOSED" => "Đã đóng", _ => "Chuẩn bị"
    };
}

public class GetActivationConditionsHandler : IRequestHandler<GetActivationConditionsQuery, Result<ActivationConditionsDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public GetActivationConditionsHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<ActivationConditionsDto>> Handle(GetActivationConditionsQuery q, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        using var conn = BranchAdminSql.Open(_db);
        var b = await BranchAdminSql.GetBranchAsync(conn, tenantId, q.BranchId);
        if (b == null) return Result<ActivationConditionsDto>.Failure("BRANCH_NOT_FOUND", "Không tìm thấy chi nhánh");
        return Result<ActivationConditionsDto>.Success(await BuildAsync(conn, tenantId, q.BranchId, (string?)b.catalog_source));
    }

    internal static async Task<ActivationConditionsDto> BuildAsync(IDbConnection conn, int tenantId, int branchId, string? catalogSource)
    {
        var counts = await BranchAdminSql.LoadLifecycleCountsAsync(conn, tenantId, branchId);
        var items = BranchLifecycleRules.BuildActivationItems(new ActivationCounts
        {
            HasWarehouse = counts.WarehouseCode != null,
            WarehouseCode = counts.WarehouseCode,
            HasCatalogConfig = !string.IsNullOrWhiteSpace(catalogSource),
            CatalogSource = catalogSource == "LEGAL_ENTITY" ? "Danh mục pháp nhân" : catalogSource,
            StaffCount = counts.StaffCount,
        });
        return new ActivationConditionsDto { BranchId = branchId, Items = items, AllPassed = items.All(i => i.Passed) };
    }
}

// ─── 01.3 Nhan su va phan quyen ───────────────────────────────────────────────

public class GetStaffMatrixHandler : IRequestHandler<GetStaffMatrixQuery, Result<StaffMatrixDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public GetStaffMatrixHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<StaffMatrixDto>> Handle(GetStaffMatrixQuery q, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        using var conn = BranchAdminSql.Open(_db);
        var dto = new StaffMatrixDto();
        dto.Branches = (await conn.QueryAsync<StaffMatrixBranchDto>(
            @"SELECT id AS Id, code AS Code, name AS Name FROM diab_his_sys_branches
               WHERE tenant_id = @tenantId AND deleted_at IS NULL AND status <> 'CLOSED' ORDER BY sort_order, code", new { tenantId })).ToList();
        dto.Users = (await conn.QueryAsync<StaffMatrixUserDto>(
            @"SELECT u.id AS UserId, u.full_name AS FullName, u.email AS Email FROM diab_his_sec_users u
               WHERE u.tenant_id = @tenantId AND u.deleted_at IS NULL ORDER BY u.full_name", new { tenantId })).ToList();
        dto.Assignments = (await conn.QueryAsync<StaffAssignmentDto>(AssignmentSql + " WHERE a.tenant_id = @tenantId AND a.is_active = 1 ORDER BY a.start_date", new { tenantId })).ToList();
        dto.Roles = (await conn.QueryAsync<AssignableRoleDto>(
            @"SELECT id AS Id, code AS Code, name AS Name FROM diab_his_sec_roles
               WHERE is_active = 1 AND deleted_at IS NULL AND (tenant_id IS NULL OR tenant_id = @tenantId) ORDER BY name", new { tenantId })).ToList();
        foreach (var r in dto.Roles) r.LegalEntityLevel = StaffAssignmentRules.IsLegalEntityLevel(r.Code);
        dto.RecentChanges = (await conn.QueryAsync<AdminChangeLogDto>(
            ChangeLogSql + " WHERE tenant_id = @tenantId AND change_type IN ('ASSIGN_ROLE','REVOKE_ROLE','SELF_ASSIGN_DENIED') ORDER BY changed_at DESC LIMIT 10",
            new { tenantId })).ToList();
        return Result<StaffMatrixDto>.Success(dto);
    }

    internal const string AssignmentSql = @"
        SELECT a.id AS Id, a.user_id AS UserId, a.branch_id AS BranchId, a.role_id AS RoleId, r.code AS RoleCode, r.name AS RoleName,
               a.start_date AS StartDate, a.end_date AS EndDate, a.is_active = 1 AS IsActive
          FROM diab_his_sec_user_branch_roles a
          JOIN diab_his_sec_roles r ON r.id = a.role_id";

    internal const string ChangeLogSql = @"
        SELECT id AS Id, changed_at AS ChangedAt, actor_name AS ActorName, change_type AS ChangeType, object_label AS ObjectLabel,
               branch_id AS BranchId, old_value AS OldValue, new_value AS NewValue
          FROM diab_his_sys_admin_change_logs";
}

public class CreateStaffAssignmentHandler : IRequestHandler<CreateStaffAssignmentCommand, Result<StaffAssignmentDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    private readonly IPermissionChecker _perm;
    public CreateStaffAssignmentHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch, IPermissionChecker perm)
    { _db = db; _user = user; _branch = branch; _perm = perm; }

    public async Task<Result<StaffAssignmentDto>> Handle(CreateStaffAssignmentCommand cmd, CancellationToken ct)
    {
        var r = cmd.Request;
        var res = await StaffAssignmentWriter.CreateAsync(_db, _user, _branch, _perm,
            r.UserId, r.RoleId, new List<int?> { r.BranchId }, r.StartDate, r.EndDate);
        return res.IsSuccess
            ? Result<StaffAssignmentDto>.Success(res.Value![0])
            : Result<StaffAssignmentDto>.Failure(res.ErrorCode!, res.ErrorMessage!);
    }
}

/// <summary>Gan 1 nguoi dung vao NHIEU chi nhanh cung luc (PO yeu cau: 1 nhan su thuoc nhieu chi nhanh). Tat ca hoac khong.</summary>
public class CreateStaffAssignmentsBulkHandler : IRequestHandler<CreateStaffAssignmentsBulkCommand, Result<List<StaffAssignmentDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    private readonly IPermissionChecker _perm;
    public CreateStaffAssignmentsBulkHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch, IPermissionChecker perm)
    { _db = db; _user = user; _branch = branch; _perm = perm; }

    public async Task<Result<List<StaffAssignmentDto>>> Handle(CreateStaffAssignmentsBulkCommand cmd, CancellationToken ct)
    {
        var r = cmd.Request;
        var (ids, error) = StaffAssignmentRules.NormalizeBranchIds(r.BranchIds);
        if (error != null) return Result<List<StaffAssignmentDto>>.Failure(error.Value.Code, error.Value.Message);
        return await StaffAssignmentWriter.CreateAsync(_db, _user, _branch, _perm,
            r.UserId, r.RoleId, ids.Select(i => (int?)i).ToList(), r.StartDate, r.EndDate);
    }
}

/// <summary>
/// Ghi dong gan (user_branch_roles) cho 1 nguoi dung + 1 vai tro tai danh sach chi nhanh (null = toan phap nhan).
/// Kiem tra het moi chi nhanh truoc, sau do ghi trong 1 transaction — loi o 1 chi nhanh thi khong ghi chi nhanh nao.
/// </summary>
internal static class StaffAssignmentWriter
{
    public static async Task<Result<List<StaffAssignmentDto>>> CreateAsync(IDapperConnectionFactory db, ICurrentUser user,
        IBranchProvider branch, IPermissionChecker perm, string userId, string roleId, IReadOnlyList<int?> branchIds,
        DateTime? startDate, DateTime? endDate)
    {
        var tenantId = user.TenantId!.Value;
        var actor = user.UserId?.ToString() ?? "";
        var start = (startDate ?? DateTime.Today).Date;
        using var conn = BranchAdminSql.Open(db);

        var role = await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT id, code, name FROM diab_his_sec_roles
               WHERE id = @roleId AND is_active = 1 AND deleted_at IS NULL AND (tenant_id IS NULL OR tenant_id = @tenantId)",
            new { roleId, tenantId });
        if (role == null) return Result<List<StaffAssignmentDto>>.Failure("ROLE_NOT_FOUND", "Không tìm thấy vai trò.");
        string roleCode = role.code;
        string roleName = role.name;

        var target = await conn.QueryFirstOrDefaultAsync<dynamic>(
            "SELECT id, full_name FROM diab_his_sec_users WHERE id = @userId AND tenant_id = @tenantId AND deleted_at IS NULL",
            new { userId, tenantId });
        if (target == null) return Result<List<StaffAssignmentDto>>.Failure("USER_NOT_FOUND", "Không tìm thấy người dùng.");
        string targetName = target.full_name;

        // Ma chi nhanh theo thu tu yeu cau (null = Toan phap nhan)
        var codes = new Dictionary<int, string>();
        foreach (var bid in branchIds.Where(b => b.HasValue).Select(b => b!.Value))
        {
            var b = await BranchAdminSql.GetBranchAsync(conn, tenantId, bid);
            if (b == null) return Result<List<StaffAssignmentDto>>.Failure("BRANCH_NOT_FOUND", "Không tìm thấy chi nhánh");
            codes[bid] = (string)b.code;
        }
        string Label(int? bid) => bid.HasValue ? codes[bid.Value] : "Toàn pháp nhân";

        foreach (var bid in branchIds)
        {
            var invalid = StaffAssignmentRules.Validate(actor, userId, bid, roleCode, start, endDate);
            if (invalid == null) continue;
            // Tu gan / tu nang quyen bi tu choi van de lai dong nhat ky (nghiem thu bo sung dac ta dev).
            if (invalid.Value.Code == "SELF_ASSIGN_FORBIDDEN")
                await AdminChangeLog.WriteAsync(conn, tenantId, user, "SELF_ASSIGN_DENIED",
                    $"{targetName} · {string.Join(", ", branchIds.Select(Label))}", branchIds.Count == 1 ? branchIds[0] : null,
                    "Chưa có", roleName);
            return Result<List<StaffAssignmentDto>>.Failure(invalid.Value.Code, invalid.Value.Message);
        }

        foreach (var bid in branchIds)
        {
            var denied = await BranchAdminSql.CheckGrantAsync(conn, user, branch, perm, roleId, roleCode, bid, userId);
            if (denied != null) return Result<List<StaffAssignmentDto>>.Failure(denied.Value.Code, denied.Value.Message);
        }

        var existing = new List<int?>();
        foreach (var bid in branchIds)
        {
            var dup = await conn.ExecuteScalarAsync<int>(
                @"SELECT COUNT(*) FROM diab_his_sec_user_branch_roles
                   WHERE tenant_id = @tenantId AND user_id = @userId AND branch_id <=> @branchId AND role_id = @roleId AND is_active = 1",
                new { tenantId, userId, branchId = bid, roleId });
            if (dup > 0) existing.Add(bid);
        }
        if (existing.Count > 0)
            return Result<List<StaffAssignmentDto>>.Failure("ASSIGNMENT_EXISTS",
                StaffAssignmentRules.DuplicateMessage(branchIds.Count, existing.Select(Label).ToList()));

        // B1 review r1: chi cap quyen that (user_roles) khi dong gan co hieu luc hom nay. Ngay bat dau o tuong lai
        // -> granted_at NULL, job StaffRoleEffectiveSyncJob cap khi toi ngay; het han -> job thu hoi.
        var effectiveNow = StaffAssignmentRules.IsEffective(start, endDate, DateTime.Today);

        if (conn.State != ConnectionState.Open) conn.Open();
        using var tx = conn.BeginTransaction();
        var ids = new List<string>();
        foreach (var bid in branchIds)
        {
            var id = Guid.NewGuid().ToString();
            ids.Add(id);
            await conn.ExecuteAsync(
                @"INSERT INTO diab_his_sec_user_branch_roles (id, tenant_id, user_id, branch_id, role_id, start_date, end_date, is_active, granted_at, created_by)
                  VALUES (@id, @tenantId, @userId, @branchId, @roleId, @start, @end, 1, NULL, @actor)",
                new { id, tenantId, userId, branchId = bid, roleId, start, end = endDate?.Date, actor }, tx);

            // Dong bo nguon quyen dang duoc middleware/handler dung (user_branches + user_roles) — CHI khi dong gan co hieu luc
            // hom nay (review r1 M1). Ngay bat dau tuong lai: job StaffRoleEffectiveSyncJob mo chi nhanh + cap vai tro khi toi ngay.
            if (effectiveNow)
            {
                if (bid.HasValue)
                    await StaffRoleSync.EnsureUserBranchAsync(conn, tenantId, userId, bid.Value, id, tx);
                // M2: granted_at chi dat khi bang gan thuc su cap vai tro (khong danh dau vai tro co san tu man Quan ly nguoi dung).
                await StaffRoleSync.GrantRoleAsync(conn, tenantId, userId, roleId, id, tx);
            }

            await AdminChangeLog.WriteAsync(conn, tenantId, user, "ASSIGN_ROLE",
                $"{targetName} · {Label(bid)}", bid, "Chưa có", $"{roleName}, từ {start:dd/MM/yyyy}", tx);
        }
        tx.Commit();

        var created = (await conn.QueryAsync<StaffAssignmentDto>(
            GetStaffMatrixHandler.AssignmentSql + " WHERE a.tenant_id = @tenantId AND a.id IN @ids", new { tenantId, ids })).ToList();
        return Result<List<StaffAssignmentDto>>.Success(ids.Select(i => created.First(c => c.Id == i)).ToList());
    }
}

public class RevokeStaffAssignmentHandler : IRequestHandler<RevokeStaffAssignmentCommand, Result<bool>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    private readonly IPermissionChecker _perm;
    public RevokeStaffAssignmentHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch, IPermissionChecker perm)
    { _db = db; _user = user; _branch = branch; _perm = perm; }

    private class AssignmentState
    {
        public bool Granted { get; set; }
        public bool OpenedBranch { get; set; }
    }

    public async Task<Result<bool>> Handle(RevokeStaffAssignmentCommand cmd, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        using var conn = BranchAdminSql.Open(_db);
        var a = await conn.QueryFirstOrDefaultAsync<StaffAssignmentDto>(
            GetStaffMatrixHandler.AssignmentSql + " WHERE a.id = @id AND a.tenant_id = @tenantId AND a.is_active = 1",
            new { id = cmd.AssignmentId, tenantId });
        if (a == null) return Result<bool>.Failure("ASSIGNMENT_NOT_FOUND", "Không tìm thấy dòng gán quyền.");

        var denied = await BranchAdminSql.CheckGrantAsync(conn, _user, _branch, _perm, a.RoleId, a.RoleCode, a.BranchId, a.UserId);
        if (denied != null) return Result<bool>.Failure(denied.Value.Code, denied.Value.Message);

        // Trang thai thuc thi cua dong dang go: da cap vai tro that (granted_at) / da mo quyen vao chi nhanh (opened_branch_at).
        var state = await conn.QueryFirstAsync<AssignmentState>(
            @"SELECT granted_at IS NOT NULL AS Granted, opened_branch_at IS NOT NULL AS OpenedBranch
                FROM diab_his_sec_user_branch_roles WHERE id = @id AND tenant_id = @tenantId",
            new { id = cmd.AssignmentId, tenantId });

        if (conn.State != ConnectionState.Open) conn.Open();
        using var tx = conn.BeginTransaction();
        await conn.ExecuteAsync(
            "UPDATE diab_his_sec_user_branch_roles SET is_active = 0, updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId",
            new { id = cmd.AssignmentId, tenantId }, tx);

        string? branchCode = null;
        if (a.BranchId.HasValue)
        {
            branchCode = await conn.ExecuteScalarAsync<string?>(
                "SELECT code FROM diab_his_sys_branches WHERE id = @id AND tenant_id = @tenantId", new { id = a.BranchId, tenantId }, tx);
            // M1: chi go user_branches khi chinh dong nay da mo quyen vao chi nhanh (opened_branch_at) va khong con dong
            // hieu luc nao tai do. user_branches tu man Quan ly nguoi dung khong bi go (35_review_r1 M1).
            await StaffRoleSync.ReleaseUserBranchIfUnusedAsync(conn, tenantId, a.UserId, a.BranchId.Value, state.OpenedBranch, tx);
        }
        // Thu hoi quyen that: user_roles la nguon quyen thuc thi (khong co branch_id) nen chi xoa khi chinh dong nay da cap
        // vai tro (M2 — khong dung vai tro co tu man Quan ly nguoi dung) va khong con dong hieu luc nao cung vai tro.
        var roleStillUsed = await StaffRoleSync.CountEffectiveSameRoleAsync(conn, tenantId, a.UserId, a.RoleId, tx);
        if (state.Granted && roleStillUsed > 0)
            await StaffRoleSync.TransferOwnershipAsync(conn, tenantId, a.UserId, a.RoleId, tx);
        if (StaffAssignmentRules.ShouldRemoveUserRole(state.Granted, roleStillUsed))
        {
            // M5 review r1: khong de tenant mat quan tri vien cuoi cung (vd go dong suy dien cua backfill cu).
            var otherAdmins = await StaffRoleSync.CountOtherAdminsAsync(conn, tenantId, a.UserId, tx);
            var lastAdmin = StaffAssignmentRules.CheckLastAdmin(a.RoleCode, true, otherAdmins);
            if (lastAdmin != null)
            {
                tx.Rollback();
                return Result<bool>.Failure(lastAdmin.Value.Code, lastAdmin.Value.Message);
            }
            await conn.ExecuteAsync(
                "DELETE FROM diab_his_sec_user_roles WHERE user_id = @userId AND role_id = @roleId AND tenant_id = @tenantId",
                new { userId = a.UserId, roleId = a.RoleId, tenantId }, tx);
        }
        var userName = await conn.ExecuteScalarAsync<string?>(
            "SELECT full_name FROM diab_his_sec_users WHERE id = @id AND tenant_id = @tenantId", new { id = a.UserId, tenantId }, tx);
        await AdminChangeLog.WriteAsync(conn, tenantId, _user, "REVOKE_ROLE",
            $"{userName} · {branchCode ?? "Toàn pháp nhân"}", a.BranchId, a.RoleName, "—", tx);
        tx.Commit();
        return Result<bool>.Success(true);
    }
}

public class GetBranchStaffHandler : IRequestHandler<GetBranchStaffQuery, Result<List<BranchStaffRowDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    private readonly IPermissionChecker _perm;
    public GetBranchStaffHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch, IPermissionChecker perm)
    { _db = db; _user = user; _branch = branch; _perm = perm; }

    public async Task<Result<List<BranchStaffRowDto>>> Handle(GetBranchStaffQuery q, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        // Nhan su chi nhanh chi xem chi nhanh minh duoc gan (khong suy quyen tu client).
        var allowed = _perm.HasPermission("branch.assign_user") || _perm.HasPermission("user.write")
            || _perm.HasPermission("branch.cross_view") || _branch.IgnoreBranchFilter
            || _branch.BranchId == q.BranchId || _branch.AllowedBranchIds.Contains(q.BranchId);
        if (!allowed)
            return Result<List<BranchStaffRowDto>>.Failure("BRANCH_FORBIDDEN", "Không có quyền xem dữ liệu chi nhánh này");

        using var conn = BranchAdminSql.Open(_db);
        var b = await BranchAdminSql.GetBranchAsync(conn, tenantId, q.BranchId);
        if (b == null) return Result<List<BranchStaffRowDto>>.Failure("BRANCH_NOT_FOUND", "Không tìm thấy chi nhánh");

        var rows = await conn.QueryAsync<BranchStaffRowDto>(
            @"SELECT u.id AS UserId, u.full_name AS FullName, u.email AS Email,
                     COALESCE((SELECT GROUP_CONCAT(DISTINCT r.name ORDER BY r.name SEPARATOR ', ')
                                 FROM diab_his_sec_user_branch_roles a
                                 JOIN diab_his_sec_roles r ON r.id = a.role_id
                                WHERE a.tenant_id = ub.tenant_id AND a.user_id = u.id AND a.branch_id = ub.branch_id AND a.is_active = 1
                                  AND (a.end_date IS NULL OR a.end_date >= CURDATE())), '') AS Roles,
                     CASE WHEN COALESCE(u.is_active, 1) = 1 THEN 'Đang hoạt động' ELSE 'Ngưng' END AS Status
                FROM diab_his_sec_user_branches ub
                JOIN diab_his_sec_users u ON u.id = ub.user_id
               WHERE ub.tenant_id = @tenantId AND ub.branch_id = @branchId AND ub.deleted_at IS NULL AND u.deleted_at IS NULL
               ORDER BY u.full_name", new { tenantId, branchId = q.BranchId });
        return Result<List<BranchStaffRowDto>>.Success(rows.ToList());
    }
}

// ─── 01.4 Cau hinh phap nhan ──────────────────────────────────────────────────

internal static class LegalEntityConfigData
{
    public static async Task<LegalEntityConfigDto?> LoadAsync(IDbConnection conn, int tenantId, int id)
    {
        var cfg = await conn.QueryFirstOrDefaultAsync<LegalEntityConfigDto>(
            @"SELECT c.id AS Id, c.name AS Name, c.print_name AS PrintName, c.tax_code AS TaxCode, c.license_no AS LicenseNo,
                     c.dtqg_link_code AS DtqgLinkCode, COALESCE(c.default_debt_days, 14) AS DefaultDebtDays,
                     COALESCE(c.default_petty_cash, 2000000) AS DefaultPettyCash,
                     (SELECT w.code FROM pha_warehouses w WHERE w.tenant_id = c.tenant_id AND w.legal_entity_id = c.id
                         AND w.is_central = 1 AND w.deleted_at IS NULL ORDER BY w.id LIMIT 1) AS CentralWarehouseCode
                FROM diab_his_sys_clinics c WHERE c.tenant_id = @tenantId AND c.id = @id AND c.deleted_at IS NULL",
            new { tenantId, id });
        if (cfg == null) return null;
        cfg.Branches = (await conn.QueryAsync<BranchOverrideDto>(
            @"SELECT id AS BranchId, code AS Code, name AS Name, debt_days AS DebtDays, petty_cash_limit AS PettyCashLimit, invoice_prefix AS InvoicePrefix
                FROM diab_his_sys_branches WHERE tenant_id = @tenantId AND clinic_id = @id AND deleted_at IS NULL ORDER BY sort_order, code",
            new { tenantId, id })).ToList();
        return cfg;
    }
}

public class GetLegalEntityConfigHandler : IRequestHandler<GetLegalEntityConfigQuery, Result<LegalEntityConfigDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public GetLegalEntityConfigHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<LegalEntityConfigDto>> Handle(GetLegalEntityConfigQuery q, CancellationToken ct)
    {
        using var conn = BranchAdminSql.Open(_db);
        var cfg = await LegalEntityConfigData.LoadAsync(conn, _user.TenantId!.Value, q.LegalEntityId);
        return cfg == null
            ? Result<LegalEntityConfigDto>.Failure("LEGAL_ENTITY_NOT_FOUND", "Không tìm thấy pháp nhân.")
            : Result<LegalEntityConfigDto>.Success(cfg);
    }
}

public class SaveLegalEntityConfigHandler : IRequestHandler<SaveLegalEntityConfigCommand, Result<LegalEntityConfigDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public SaveLegalEntityConfigHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<LegalEntityConfigDto>> Handle(SaveLegalEntityConfigCommand cmd, CancellationToken ct)
    {
        var r = cmd.Request;
        var err = LegalEntityConfigRules.CheckUnknownFields(r.UnknownFields)
                  ?? LegalEntityConfigRules.ValidateConfig(r.TaxCode, r.DefaultDebtDays, r.DefaultPettyCash, r.PrintName);
        if (err != null) return Result<LegalEntityConfigDto>.Failure("VALIDATION_ERROR", err);

        var tenantId = _user.TenantId!.Value;
        using var conn = BranchAdminSql.Open(_db);
        var cur = await LegalEntityConfigData.LoadAsync(conn, tenantId, cmd.LegalEntityId);
        if (cur == null) return Result<LegalEntityConfigDto>.Failure("LEGAL_ENTITY_NOT_FOUND", "Không tìm thấy pháp nhân.");

        // Review r1 M3: ngu nghia PATCH — truong khong gui (null) = giu nguyen, chuoi rong = xoa. Tranh form nay
        // ghi de MST/ten in vua sua o form Thong tin phap nhan, va client chi gui default_debt_days khong xoa trang MST.
        var printName = LegalEntityConfigRules.Patch(r.PrintName, cur.PrintName);
        var taxCode = LegalEntityConfigRules.Patch(r.TaxCode, cur.TaxCode);
        var license = LegalEntityConfigRules.Patch(r.LicenseNo, cur.LicenseNo);
        var link = LegalEntityConfigRules.Patch(r.DtqgLinkCode, cur.DtqgLinkCode);
        var debt = r.DefaultDebtDays ?? cur.DefaultDebtDays;
        var petty = r.DefaultPettyCash ?? cur.DefaultPettyCash;

        await conn.ExecuteAsync(
            @"UPDATE diab_his_sys_clinics SET print_name = @printName, tax_code = @taxCode, license_no = @license,
                     dtqg_link_code = @link, default_debt_days = @debt, default_petty_cash = @petty,
                     updated_by = @by, updated_at = NOW()
               WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
            new { printName, taxCode, license, link, debt, petty, by = _user.UserId?.ToString(), id = cmd.LegalEntityId, tenantId });

        var label = cur.Name;
        await LogChange(conn, tenantId, label, "Tên in trên phiếu", cur.PrintName, printName);
        await LogChange(conn, tenantId, label, "MST người bán", cur.TaxCode, taxCode);
        await LogChange(conn, tenantId, label, "Giấy phép hoạt động", cur.LicenseNo, license);
        await LogChange(conn, tenantId, label, "Mã liên thông đơn thuốc quốc gia", cur.DtqgLinkCode, link);
        await LogChange(conn, tenantId, label, "Hạn công nợ mặc định", $"{cur.DefaultDebtDays} ngày", $"{debt} ngày");
        await LogChange(conn, tenantId, label, "Mức petty cash mặc định", cur.DefaultPettyCash.ToString("N0"), petty.ToString("N0"));

        return Result<LegalEntityConfigDto>.Success((await LegalEntityConfigData.LoadAsync(conn, tenantId, cmd.LegalEntityId))!);
    }

    private async Task LogChange(IDbConnection conn, int tenantId, string label, string field, string? oldV, string? newV)
    {
        if ((oldV ?? "") == (newV ?? "")) return;
        await AdminChangeLog.WriteAsync(conn, tenantId, _user, "LEGAL_CONFIG", $"{field} · {label}", null, oldV ?? "—", newV ?? "—");
    }

}

public class SaveBranchOverrideHandler : IRequestHandler<SaveBranchOverrideCommand, Result<LegalEntityConfigDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    private readonly IPermissionChecker _perm;
    public SaveBranchOverrideHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch, IPermissionChecker perm)
    { _db = db; _user = user; _branch = branch; _perm = perm; }

    public async Task<Result<LegalEntityConfigDto>> Handle(SaveBranchOverrideCommand cmd, CancellationToken ct)
    {
        if (!BranchAdminScope.CanAccess(_perm, _branch, cmd.BranchId))
            return Result<LegalEntityConfigDto>.Failure("BRANCH_FORBIDDEN", BranchAdminScope.ForbiddenMessage);
        var r = cmd.Request;
        var err = LegalEntityConfigRules.CheckUnknownFields(r.UnknownFields)
                  ?? LegalEntityConfigRules.ValidateConfig(null, r.DebtDays, r.PettyCashLimit, null);
        if (err != null) return Result<LegalEntityConfigDto>.Failure("VALIDATION_ERROR", err);
        var prefix = string.IsNullOrWhiteSpace(r.InvoicePrefix) ? null : r.InvoicePrefix.Trim().ToUpperInvariant();
        if (prefix != null && !LegalEntityConfigRules.IsValidInvoicePrefix(prefix))
            return Result<LegalEntityConfigDto>.Failure("VALIDATION_ERROR", "Tiền tố chứng từ gồm 2-30 ký tự chữ in hoa, số, dấu gạch.");

        var tenantId = _user.TenantId!.Value;
        using var conn = BranchAdminSql.Open(_db);
        var cfg = await LegalEntityConfigData.LoadAsync(conn, tenantId, cmd.LegalEntityId);
        if (cfg == null) return Result<LegalEntityConfigDto>.Failure("LEGAL_ENTITY_NOT_FOUND", "Không tìm thấy pháp nhân.");
        var cur = cfg.Branches.FirstOrDefault(b => b.BranchId == cmd.BranchId);
        if (cur == null) return Result<LegalEntityConfigDto>.Failure("BRANCH_NOT_FOUND", "Chi nhánh không thuộc pháp nhân này.");

        if (prefix != null)
        {
            var dup = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM diab_his_sys_branches WHERE tenant_id = @tenantId AND invoice_prefix = @prefix AND id <> @id AND deleted_at IS NULL",
                new { tenantId, prefix, id = cmd.BranchId });
            if (dup > 0) return Result<LegalEntityConfigDto>.Failure("INVOICE_PREFIX_DUPLICATED", "Tiền tố chứng từ đã được chi nhánh khác sử dụng.");
        }

        await conn.ExecuteAsync(
            @"UPDATE diab_his_sys_branches SET debt_days = @debt, petty_cash_limit = @petty, invoice_prefix = COALESCE(@prefix, invoice_prefix), updated_at = NOW()
               WHERE id = @id AND tenant_id = @tenantId",
            new { debt = r.DebtDays, petty = r.PettyCashLimit, prefix, id = cmd.BranchId, tenantId });

        var label = cur.Code;
        await Log(conn, tenantId, $"Hạn công nợ · {label}", cmd.BranchId, Days(cur.DebtDays), Days(r.DebtDays));
        await Log(conn, tenantId, $"Mức petty cash · {label}", cmd.BranchId, Money(cur.PettyCashLimit), Money(r.PettyCashLimit));
        if (prefix != null) await Log(conn, tenantId, $"Tiền tố chứng từ · {label}", cmd.BranchId, cur.InvoicePrefix, prefix);

        return Result<LegalEntityConfigDto>.Success((await LegalEntityConfigData.LoadAsync(conn, tenantId, cmd.LegalEntityId))!);
    }

    private static string Days(int? v) => v.HasValue ? $"{v} ngày" : "Mặc định pháp nhân";
    private static string Money(decimal? v) => v.HasValue ? v.Value.ToString("N0") : "Mặc định pháp nhân";

    private async Task Log(IDbConnection conn, int tenantId, string label, int branchId, string? oldV, string? newV)
    {
        if ((oldV ?? "") == (newV ?? "")) return;
        await AdminChangeLog.WriteAsync(conn, tenantId, _user, "LEGAL_CONFIG", label, branchId, oldV ?? "—", newV ?? "—");
    }
}

// ─── 01.5 Danh muc va gia chi nhanh ───────────────────────────────────────────

internal static class BranchCatalogData
{
    private class CatalogRow
    {
        public string DrugId { get; set; } = "";
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string? Strength { get; set; }
        public string? Unit { get; set; }
        public string? PackUnit { get; set; }
        public string? PackDesc { get; set; }
        public decimal? PackFactor { get; set; }
        public decimal StandardPrice { get; set; }
        public decimal? StandardPackPrice { get; set; }
        public decimal? BranchPrice { get; set; }
        public bool? OverrideActive { get; set; }
        public DateTime? EffectiveFrom { get; set; }
    }

    public static async Task<BranchCatalogDto> LoadAsync(IDbConnection conn, int tenantId, int branchId, string? q, string? catalogSource)
    {
        var like = string.IsNullOrWhiteSpace(q) ? null : $"%{q.Trim()}%";
        var rows = await conn.QueryAsync<CatalogRow>(
            @"SELECT CAST(d.ID AS CHAR) AS DrugId, d.code AS Code, d.name AS Name, d.strength AS Strength, d.unit AS Unit,
                     d.pack_unit AS PackUnit, d.pack_desc AS PackDesc, d.pack_factor AS PackFactor,
                     COALESCE(d.price, 0) AS StandardPrice, d.pack_price AS StandardPackPrice,
                     p.price AS BranchPrice, p.is_active = 1 AS OverrideActive, p.effective_from AS EffectiveFrom
                FROM diab_his_pha_drugs d
                LEFT JOIN diab_his_pha_drug_branch_prices p
                       ON p.tenant_id = d.tenant_id AND p.drug_id = d.ID AND p.scope = 'BRANCH' AND p.branch_id = @branchId
                      AND p.deleted_at IS NULL AND p.effective_from <= CURDATE() AND (p.effective_to IS NULL OR p.effective_to >= CURDATE())
               WHERE d.tenant_id = @tenantId AND d.deleted_at IS NULL AND d.status = 'ACTIVE'
                 AND (@like IS NULL OR d.name LIKE @like OR d.code LIKE @like)
               ORDER BY d.code, p.effective_from DESC LIMIT 1000",
            new { tenantId, branchId, like });

        var dto = new BranchCatalogDto { BranchId = branchId, CatalogSource = catalogSource };
        foreach (var g in rows.GroupBy(r => r.DrugId))
        {
            var r = g.First(); // dong override moi nhat (effective_from giam dan)
            var hasOverride = r.OverrideActive.HasValue;
            var sold = !hasOverride || r.OverrideActive == true;
            decimal? branchPack = r.BranchPrice.HasValue && r.PackFactor.HasValue ? r.BranchPrice.Value * r.PackFactor.Value : null;
            dto.Rows.Add(new BranchCatalogRowDto
            {
                DrugId = r.DrugId, Code = r.Code, Name = r.Name, Strength = r.Strength, Unit = r.Unit, PackUnit = r.PackUnit, PackDesc = r.PackDesc,
                StandardPrice = r.StandardPrice, StandardPackPrice = r.StandardPackPrice,
                BranchPrice = hasOverride ? r.BranchPrice : null, BranchPackPrice = hasOverride ? branchPack : null,
                SoldAtBranch = sold, Status = !hasOverride ? "STANDARD" : (sold ? "OVERRIDE" : "HIDDEN")
            });
        }
        return dto;
    }

    /// <summary>
    /// Sao chep cau hinh danh muc THUOC sang chi nhanh dich: xoa mem gia thuoc rieng hien co cua dich, sau do copy tu nguon
    /// (neu co nguon va includeOverrides). Nguon null = Danh muc phap nhan (gia chuan, moi hang ban).
    /// Review r1 M1: CHI xu ly gia thuoc (quyen drug.price_override). Gia dich vu theo chi nhanh do man
    /// "Gia dich vu theo chi nhanh" quan ly (quyen service.price_override) — khong dong vao o day.
    /// </summary>
    public static async Task CopyAsync(IDbConnection conn, IDbTransaction? tx, int tenantId, int targetBranchId, int? sourceBranchId, bool includeOverrides)
    {
        var p = new { tenantId, target = targetBranchId, source = sourceBranchId };
        await conn.ExecuteAsync(
            "UPDATE diab_his_pha_drug_branch_prices SET deleted_at = NOW() WHERE tenant_id = @tenantId AND scope = 'BRANCH' AND branch_id = @target AND deleted_at IS NULL", p, tx);
        if (sourceBranchId == null || !includeOverrides) return;

        await conn.ExecuteAsync(
            @"INSERT INTO diab_his_pha_drug_branch_prices
                (id, tenant_id, drug_id, scope, branch_id, group_id, price, is_active, effective_from, effective_to, note, created_at, updated_at)
              SELECT UUID(), tenant_id, drug_id, 'BRANCH', @target, NULL, price, is_active, effective_from, effective_to, note, NOW(), NOW()
                FROM diab_his_pha_drug_branch_prices
               WHERE tenant_id = @tenantId AND scope = 'BRANCH' AND branch_id = @source AND deleted_at IS NULL", p, tx);
    }
}

public class GetBranchCatalogHandler : IRequestHandler<GetBranchCatalogQuery, Result<BranchCatalogDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    private readonly IPermissionChecker _perm;
    public GetBranchCatalogHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch, IPermissionChecker perm)
    { _db = db; _user = user; _branch = branch; _perm = perm; }

    public async Task<Result<BranchCatalogDto>> Handle(GetBranchCatalogQuery q, CancellationToken ct)
    {
        if (!BranchAdminScope.CanAccess(_perm, _branch, q.BranchId))
            return Result<BranchCatalogDto>.Failure("BRANCH_FORBIDDEN", "Không có quyền xem dữ liệu chi nhánh này");
        var tenantId = _user.TenantId!.Value;
        using var conn = BranchAdminSql.Open(_db);
        var b = await BranchAdminSql.GetBranchAsync(conn, tenantId, q.BranchId);
        if (b == null) return Result<BranchCatalogDto>.Failure("BRANCH_NOT_FOUND", "Không tìm thấy chi nhánh");
        return Result<BranchCatalogDto>.Success(await BranchCatalogData.LoadAsync(conn, tenantId, q.BranchId, q.Q, (string?)b.catalog_source));
    }
}

public class CopyBranchCatalogHandler : IRequestHandler<CopyBranchCatalogCommand, Result<BranchCatalogDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    private readonly IPermissionChecker _perm;
    public CopyBranchCatalogHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch, IPermissionChecker perm)
    { _db = db; _user = user; _branch = branch; _perm = perm; }

    public async Task<Result<BranchCatalogDto>> Handle(CopyBranchCatalogCommand cmd, CancellationToken ct)
    {
        var r = cmd.Request;
        // Review r1 M2: dich (bi xoa mem gia rieng) va nguon (bi doc gia) deu phai trong pham vi chi nhanh cua nguoi goi.
        if (!BranchAdminScope.CanAccess(_perm, _branch, r.TargetBranchId)
            || (r.SourceBranchId.HasValue && !BranchAdminScope.CanAccess(_perm, _branch, r.SourceBranchId.Value)))
            return Result<BranchCatalogDto>.Failure("BRANCH_FORBIDDEN", BranchAdminScope.ForbiddenMessage);
        var tenantId = _user.TenantId!.Value;
        using var conn = BranchAdminSql.Open(_db);
        var target = await BranchAdminSql.GetBranchAsync(conn, tenantId, r.TargetBranchId);
        if (target == null) return Result<BranchCatalogDto>.Failure("BRANCH_NOT_FOUND", "Không tìm thấy chi nhánh đích");
        // Khong sao chep khi chi nhanh dich da dong (Figma 660-378)
        if ((string?)target.status == "CLOSED")
            return Result<BranchCatalogDto>.Failure("BRANCH_CLOSED", "Không sao chép cấu hình danh mục cho chi nhánh đã đóng.");

        dynamic? source = null;
        if (r.SourceBranchId.HasValue)
        {
            if (r.SourceBranchId.Value == r.TargetBranchId)
                return Result<BranchCatalogDto>.Failure("VALIDATION_ERROR", "Chi nhánh nguồn phải khác chi nhánh đích.");
            source = await BranchAdminSql.GetBranchAsync(conn, tenantId, r.SourceBranchId.Value);
            if (source == null) return Result<BranchCatalogDto>.Failure("BRANCH_NOT_FOUND", "Không tìm thấy chi nhánh nguồn");
        }

        bool hasSource = source != null;
        var sourceLabel = !hasSource ? "LEGAL_ENTITY" : (string)source!.code;
        if (conn.State != ConnectionState.Open) conn.Open();
        using var tx = conn.BeginTransaction();
        await BranchCatalogData.CopyAsync(conn, tx, tenantId, r.TargetBranchId, r.SourceBranchId, r.IncludeOverrides);
        await conn.ExecuteAsync(
            "UPDATE diab_his_sys_branches SET catalog_source = @src, updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId",
            new { src = sourceLabel, id = r.TargetBranchId, tenantId }, tx);
        await AdminChangeLog.WriteAsync(conn, tenantId, _user, "BRANCH_CATALOG", $"Danh mục thuốc · {target.code}", r.TargetBranchId,
            (string?)target.catalog_source ?? "Chưa có",
            !hasSource ? "Danh mục pháp nhân" : $"Sao chép từ {source!.code}" + (r.IncludeOverrides ? " (gồm giá riêng)" : ""), tx);
        tx.Commit();

        return Result<BranchCatalogDto>.Success(await BranchCatalogData.LoadAsync(conn, tenantId, r.TargetBranchId, null, sourceLabel));
    }
}

/// <summary>
/// Nut "Luu" man Danh muc va gia chi nhanh (UAT R4 BUG-4): moi dong sua -> xoa mem gia rieng hien hanh cua (thuoc, chi nhanh)
/// roi ghi dong moi neu khong phai gia chuan. Mot transaction, ghi nhat ky BRANCH_CATALOG.
/// </summary>
public class SaveBranchCatalogHandler : IRequestHandler<SaveBranchCatalogCommand, Result<BranchCatalogDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    private readonly IPermissionChecker _perm;
    public SaveBranchCatalogHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch, IPermissionChecker perm)
    { _db = db; _user = user; _branch = branch; _perm = perm; }

    public async Task<Result<BranchCatalogDto>> Handle(SaveBranchCatalogCommand cmd, CancellationToken ct)
    {
        var r = cmd.Request;
        if (!BranchAdminScope.CanAccess(_perm, _branch, r.BranchId))
            return Result<BranchCatalogDto>.Failure("BRANCH_FORBIDDEN", BranchAdminScope.ForbiddenMessage);
        var items = r.Items ?? new List<SaveCatalogItem>();
        var err = BranchCatalogRules.Validate(items);
        if (err != null) return Result<BranchCatalogDto>.Failure("VALIDATION_ERROR", err);

        var tenantId = _user.TenantId!.Value;
        using var conn = BranchAdminSql.Open(_db);
        var b = await BranchAdminSql.GetBranchAsync(conn, tenantId, r.BranchId);
        if (b == null) return Result<BranchCatalogDto>.Failure("BRANCH_NOT_FOUND", "Không tìm thấy chi nhánh");
        if ((string?)b.status == "CLOSED")
            return Result<BranchCatalogDto>.Failure("BRANCH_CLOSED", "Không sửa danh mục và giá của chi nhánh đã đóng.");

        if (conn.State != ConnectionState.Open) conn.Open();
        using var tx = conn.BeginTransaction();
        foreach (var it in items)
        {
            var std = await conn.ExecuteScalarAsync<decimal?>(
                "SELECT COALESCE(price, 0) FROM diab_his_pha_drugs WHERE tenant_id = @tenantId AND ID = @drugId AND deleted_at IS NULL",
                new { tenantId, drugId = it.DrugId }, tx);
            if (std == null)
                return Result<BranchCatalogDto>.Failure("DRUG_NOT_FOUND", $"Không tìm thấy hàng hoá {it.DrugId}");

            await conn.ExecuteAsync(
                @"UPDATE diab_his_pha_drug_branch_prices SET deleted_at = NOW()
                   WHERE tenant_id = @tenantId AND scope = 'BRANCH' AND branch_id = @branchId AND drug_id = @drugId AND deleted_at IS NULL",
                new { tenantId, branchId = r.BranchId, drugId = it.DrugId }, tx);

            var ov = BranchCatalogRules.ToOverride(it.BranchPrice, it.Sold, std.Value);
            if (ov == null) continue;
            await conn.ExecuteAsync(
                @"INSERT INTO diab_his_pha_drug_branch_prices
                    (id, tenant_id, drug_id, scope, branch_id, group_id, price, is_active, effective_from, effective_to, note, created_at, updated_at)
                  VALUES (UUID(), @tenantId, @drugId, 'BRANCH', @branchId, NULL, @price, @active, CURDATE(), NULL, NULL, NOW(), NOW())",
                new { tenantId, drugId = it.DrugId, branchId = r.BranchId, price = ov.Value.Price, active = ov.Value.IsActive }, tx);
        }
        if (items.Count > 0)
            await AdminChangeLog.WriteAsync(conn, tenantId, _user, "BRANCH_CATALOG", $"Danh mục · {b.code}", r.BranchId,
                "—", $"Sửa giá / bán tại chi nhánh: {items.Count} hàng", tx);
        tx.Commit();

        return Result<BranchCatalogDto>.Success(await BranchCatalogData.LoadAsync(conn, tenantId, r.BranchId, null, (string?)b.catalog_source));
    }
}

// ─── 01.9 Nhat ky ─────────────────────────────────────────────────────────────

public class ListAdminChangeLogsHandler : IRequestHandler<ListAdminChangeLogsQuery, Result<PagedResult<AdminChangeLogDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    private readonly IPermissionChecker _perm;
    public ListAdminChangeLogsHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch, IPermissionChecker perm)
    { _db = db; _user = user; _branch = branch; _perm = perm; }

    public async Task<Result<PagedResult<AdminChangeLogDto>>> Handle(ListAdminChangeLogsQuery q, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        var (page, size) = AdminLogPaging.Normalize(q.Page, q.PageSize);

        // Quan ly cap phap nhan thay moi chi nhanh; quan tri chi nhanh chi thay dong cua chi nhanh minh.
        var entityLevel = _perm.HasPermission("branch.assign_user") || _perm.HasPermission("branch.cross_view") || _branch.IgnoreBranchFilter;
        var scopeIds = _branch.AllowedBranchIds.ToList();
        if (_branch.BranchId > 0 && !scopeIds.Contains(_branch.BranchId)) scopeIds.Add(_branch.BranchId);
        if (!entityLevel && scopeIds.Count == 0) scopeIds.Add(-1);

        // Review r1 M1: dem tong cung dieu kien WHERE de FE phan trang (meta.total_pages).
        const string whereSql = @"
              WHERE tenant_id = @tenantId
                AND (@type IS NULL OR change_type = @type)
                AND (@branchId IS NULL OR branch_id = @branchId)
                AND (@entityLevel = 1 OR branch_id IN @scopeIds)";
        var args = new { tenantId, type = string.IsNullOrWhiteSpace(q.Type) ? null : q.Type, branchId = q.BranchId,
                         entityLevel = entityLevel ? 1 : 0, scopeIds, size, offset = AdminLogPaging.Offset(page, size) };
        using var conn = BranchAdminSql.Open(_db);
        var total = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM diab_his_sys_admin_change_logs" + whereSql, args);
        var rows = await conn.QueryAsync<AdminChangeLogDto>(
            GetStaffMatrixHandler.ChangeLogSql + whereSql + " ORDER BY changed_at DESC LIMIT @size OFFSET @offset", args);
        return Result<PagedResult<AdminChangeLogDto>>.Success(PagedResult<AdminChangeLogDto>.Create(rows.ToList(), page, size, total));
    }
}

public class ListPatientAccessLogsHandler : IRequestHandler<ListPatientAccessLogsQuery, Result<PagedResult<PatientAccessLogDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public ListPatientAccessLogsHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<PagedResult<PatientAccessLogDto>>> Handle(ListPatientAccessLogsQuery q, CancellationToken ct)
    {
        var (page, size) = AdminLogPaging.Normalize(q.Page, q.PageSize);
        var tenantId = _user.TenantId!.Value;
        using var conn = BranchAdminSql.Open(_db);
        var total = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM diab_his_sec_patient_access_logs WHERE tenant_id = @tenantId", new { tenantId });
        var rows = await conn.QueryAsync<PatientAccessLogDto>(
            @"SELECT id AS Id, accessed_at AS AccessedAt, viewer_name AS ViewerName, viewer_branch_id AS ViewerBranchId, action AS Action,
                     patient_label AS PatientLabel, target_branch_id AS TargetBranchId, scope_note AS ScopeNote
                FROM diab_his_sec_patient_access_logs WHERE tenant_id = @tenantId
               ORDER BY accessed_at DESC LIMIT @size OFFSET @offset",
            new { tenantId, size, offset = AdminLogPaging.Offset(page, size) });
        return Result<PagedResult<PatientAccessLogDto>>.Success(PagedResult<PatientAccessLogDto>.Create(rows.ToList(), page, size, total));
    }
}

// ─── Nhat ky truy cap ho so lien chi nhanh ────────────────────────────────────

/// <summary>Ghi 1 dong nhat ky khi nhan su xem luot kham cua chi nhanh KHAC chi nhanh dang chon, hoac (che do Tat ca chi nhanh)
/// ngoai cac chi nhanh duoc gan (chi ghi ai xem gi, luc nao).</summary>
public record LogCrossBranchEncounterViewCommand(Guid EncounterId, string? PatientId) : IRequest<Result<bool>>;

public class LogCrossBranchEncounterViewHandler : IRequestHandler<LogCrossBranchEncounterViewCommand, Result<bool>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    public LogCrossBranchEncounterViewHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch)
    { _db = db; _user = user; _branch = branch; }

    public async Task<Result<bool>> Handle(LogCrossBranchEncounterViewCommand cmd, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        using var conn = BranchAdminSql.Open(_db);
        var enc = await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT e.branch_id, DATE(e.started_at) AS started_on, b.code AS branch_code
                FROM diab_his_enc_encounters e
                LEFT JOIN diab_his_sys_branches b ON b.id = e.branch_id
               WHERE e.id = @id AND e.tenant_id = @tenantId",
            new { id = cmd.EncounterId.ToString(), tenantId });
        if (enc == null || enc.branch_id == null) return Result<bool>.Success(false);
        var targetBranch = Convert.ToInt32((object)enc.branch_id);
        // Review r1 M2: che do "Tat ca chi nhanh" (BranchId = 0) van phai ghi khi luot kham nam ngoai chi nhanh duoc gan.
        var decision = CrossBranchAccessRules.Decide(_branch.BranchId, _branch.AllowedBranchIds, targetBranch);
        if (!decision.ShouldLog) return Result<bool>.Success(false);

        var startedOn = enc.started_on == null ? "" : ((DateTime)enc.started_on).ToString("dd/MM/yyyy");
        await conn.ExecuteAsync(
            @"INSERT INTO diab_his_sec_patient_access_logs
                (id, tenant_id, accessed_at, viewer_user_id, viewer_name, viewer_branch_id, action, patient_id, patient_label, target_branch_id, scope_note)
              VALUES (UUID(), @tenantId, NOW(), @viewer,
                      COALESCE((SELECT u.full_name FROM diab_his_sec_users u WHERE u.id = @viewer LIMIT 1), @email),
                      @viewerBranch, 'Xem lượt khám cũ', @patientId, @label, @targetBranch, @scopeNote)",
            new
            {
                tenantId, viewer = _user.UserId?.ToString(), email = _user.Email, viewerBranch = decision.ViewerBranchId, scopeNote = decision.ScopeNote,
                patientId = cmd.PatientId, label = $"Lượt khám {startedOn} tại {(string?)enc.branch_code}", targetBranch
            });
        return Result<bool>.Success(true);
    }
}

// ─── Ghi nhat ky tu cac module khac (vd gia override thuoc theo chi nhanh) ────

public record WriteAdminChangeLogCommand(string ChangeType, string? ObjectLabel, int? BranchId, string? OldValue, string? NewValue) : IRequest<Result<bool>>;

public class WriteAdminChangeLogHandler : IRequestHandler<WriteAdminChangeLogCommand, Result<bool>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public WriteAdminChangeLogHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<bool>> Handle(WriteAdminChangeLogCommand cmd, CancellationToken ct)
    {
        using var conn = BranchAdminSql.Open(_db);
        await AdminChangeLog.WriteAsync(conn, _user.TenantId!.Value, _user, cmd.ChangeType, cmd.ObjectLabel, cmd.BranchId, cmd.OldValue, cmd.NewValue);
        return Result<bool>.Success(true);
    }
}
