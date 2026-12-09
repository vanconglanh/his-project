using System.Security.Claims;
using Dapper;
using ProDiabHis.Application.BranchAdmin;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Api.Middlewares;

/// <summary>
/// Middleware doc claim branch_id/branch_ids/branch_cross_view (+ is_super_admin) tu JWT,
/// ket hop header X-Branch-Id / query ?branchId= de xac dinh branch context cho request.
/// Dang ky NGAY SAU TenantScopeMiddleware (can ITenantProvider.TenantId da duoc set).
/// </summary>
public class BranchScopeMiddleware
{
    private readonly RequestDelegate _next;

    public BranchScopeMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext ctx, IBranchProvider branchProvider, ITenantProvider tenantProvider,
        IDapperConnectionFactory dapper)
    {
        var user = ctx.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            await _next(ctx);
            return;
        }

        var isSuperAdmin = user.FindFirst("is_super_admin")?.Value == "true";
        var hasCrossView = isSuperAdmin || user.FindAll("permissions").Any(c => c.Value == "branch.cross_view");
        // BR-33 (S2 - pham vi nhom/khu vuc): "branch.group_view" mo rong AllowedBranchIds sang cac chi
        // nhanh cung nhom (diab_his_sys_branch_groups.group_id) voi branch mac dinh cua user, KHONG bat
        // IgnoreBranchFilter (van la S2, khac S3 = cross_view/super admin).
        var hasGroupView = !hasCrossView && user.FindAll("permissions").Any(c => c.Value == "branch.group_view");

        var branchIdClaim = user.FindFirst("branch_id")?.Value;
        int.TryParse(branchIdClaim, out var defaultBranchId);

        var branchIdsClaim = user.FindFirst("branch_ids")?.Value ?? string.Empty;
        var allowedBranchIds = branchIdsClaim
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var v) ? v : (int?)null)
            .Where(v => v.HasValue)
            .Select(v => v!.Value)
            .ToList();

        // R5: JWT cu khong co claim branch_id -> tra ve DB branch mac dinh cua tenant
        if (defaultBranchId == 0 && tenantProvider.TenantId > 0)
        {
            var conn0 = dapper.CreateConnection();
            defaultBranchId = await conn0.ExecuteScalarAsync<int?>(
                "SELECT id FROM diab_his_sys_branches WHERE tenant_id = @tid AND is_default = 1 AND deleted_at IS NULL LIMIT 1",
                new { tid = tenantProvider.TenantId }) ?? 0;
        }

        // BR-33 (S2): mo rong allowedBranchIds sang toan bo chi nhanh cung nhom (group_id) voi
        // defaultBranchId, neu user co quyen branch.group_view.
        if (hasGroupView && defaultBranchId > 0 && tenantProvider.TenantId > 0)
        {
            var connGroup = dapper.CreateConnection();
            var siblingIds = (await connGroup.QueryAsync<int>(@"
                SELECT b2.id FROM diab_his_sys_branches b1
                JOIN diab_his_sys_branches b2 ON b2.group_id = b1.group_id AND b2.tenant_id = b1.tenant_id
                WHERE b1.id = @branchId AND b1.tenant_id = @tid AND b1.group_id IS NOT NULL AND b2.deleted_at IS NULL",
                new { branchId = defaultBranchId, tid = tenantProvider.TenantId })).ToList();
            allowedBranchIds = allowedBranchIds.Union(siblingIds).Distinct().ToList();
        }

        // Doc branch dich tu header hoac query string
        var requestedRaw = ctx.Request.Headers["X-Branch-Id"].FirstOrDefault()
            ?? ctx.Request.Query["branchId"].FirstOrDefault();

        int? requestedBranchId = null;
        var requestedAll = false;
        if (!string.IsNullOrWhiteSpace(requestedRaw))
        {
            if (requestedRaw.Equals("all", StringComparison.OrdinalIgnoreCase))
                requestedAll = true;
            else if (int.TryParse(requestedRaw, out var rb))
                requestedBranchId = rb;
        }

        if (requestedAll)
        {
            if (!hasCrossView)
            {
                await WriteForbidden(ctx, defaultBranchId);
                return;
            }
            // "Tat ca chi nhanh" chi xem va duyet: server chan moi thao tac ghi van hanh khi chua chon chi nhanh cu the
            // (Figma 741-596 "Chon chi nhanh de tiep tuc"). Khong tin client — kiem tra o day, truoc controller.
            if (ProDiabHis.Application.BranchAdmin.AllBranchWriteGuard.IsBlocked(ctx.Request.Method, ctx.Request.Path.Value))
            {
                ctx.Response.StatusCode = StatusCodes.Status409Conflict;
                ctx.Response.ContentType = "application/json";
                await ctx.Response.WriteAsJsonAsync(new
                {
                    error = new
                    {
                        code = "BRANCH_REQUIRED",
                        message = "Chọn chi nhánh để tiếp tục. Chế độ Tất cả chi nhánh chỉ xem và duyệt."
                    }
                });
                return;
            }

            branchProvider.SetContext(0, true, allowedBranchIds);
            await _next(ctx);
            return;
        }

        if (requestedBranchId.HasValue)
        {
            if (!hasCrossView && !allowedBranchIds.Contains(requestedBranchId.Value))
            {
                await WriteForbidden(ctx, requestedBranchId.Value);
                return;
            }

            if (hasCrossView)
            {
                // Van phai verify branch thuoc dung tenant hien tai (chan cross-tenant qua X-Branch-Id)
                var conn = dapper.CreateConnection();
                var belongsToTenant = await conn.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM diab_his_sys_branches WHERE id = @id AND tenant_id = @tid AND deleted_at IS NULL",
                    new { id = requestedBranchId.Value, tid = tenantProvider.TenantId });
                if (belongsToTenant == 0)
                {
                    await WriteForbidden(ctx, requestedBranchId.Value);
                    return;
                }
            }

            branchProvider.SetContext(requestedBranchId.Value, false, allowedBranchIds);
            if (!isSuperAdmin)
                await ApplyBranchRoleScopeAsync(ctx, dapper, tenantProvider.TenantId, requestedBranchId.Value);
            await _next(ctx);
            return;
        }

        // Khong truyen branch nao
        if (hasCrossView)
        {
            branchProvider.SetContext(defaultBranchId, true, allowedBranchIds);
        }
        else
        {
            branchProvider.SetContext(defaultBranchId, false, allowedBranchIds);
            if (!isSuperAdmin && defaultBranchId > 0)
                await ApplyBranchRoleScopeAsync(ctx, dapper, tenantProvider.TenantId, defaultBranchId);
        }

        await _next(ctx);
    }

    /// <summary>
    /// 35_review_r1 (doc lap) M1: thuc thi vai tro theo chi nhanh. Permission trong JWT lay tu user_roles (khong co branch_id)
    /// nen vai tro gan "chi o D1" tren ma tran Nhan su va phan quyen truoc day co hieu luc ca khi lam viec tai MAIN.
    /// Khi request lam viec tai 1 chi nhanh cu the, loai cac vai tro khong hieu luc tai chi nhanh do
    /// (chi xet vai tro do chinh ma tran cap — source MATRIX + granted_at, con dong is_active; xem migration 9306)
    /// (<see cref="ProDiabHis.Application.BranchAdmin.BranchRoleScopeRules"/>) khoi claim permissions / role_code / role.
    /// RequirePermissionAttribute, PermissionChecker va ICurrentUser.RoleCodes doc HttpContext.User nen deu nhan ket qua moi.
    /// Che do Tat ca chi nhanh (chi xem va duyet, can branch.cross_view) van tinh hop quyen cac chi nhanh.
    /// </summary>
    private static async Task ApplyBranchRoleScopeAsync(HttpContext ctx, IDapperConnectionFactory dapper, int tenantId, int branchId)
    {
        var userId = ctx.User.FindFirst("user_id")?.Value;
        if (string.IsNullOrEmpty(userId) || tenantId <= 0 || branchId <= 0) return;

        using var conn = dapper.CreateConnection();
        var rows = (await conn.QueryAsync<RoleAssignmentRow>(@"
            SELECT ur.role_id AS RoleId, r.code AS RoleCode, r.name AS RoleName,
                   a.role_id AS AssignmentRoleId, a.branch_id AS BranchId,
                   COALESCE(a.is_active, 0) = 1 AS IsActive,
                   (a.id IS NOT NULL AND a.start_date <= CURDATE() AND (a.end_date IS NULL OR a.end_date >= CURDATE())) AS IsEffectiveToday,
                   (a.granted_at IS NOT NULL AND a.source = 'MATRIX') AS OwnsRole
              FROM diab_his_sec_user_roles ur
              JOIN diab_his_sec_roles r ON r.id = ur.role_id
              LEFT JOIN diab_his_sec_user_branch_roles a
                     ON a.tenant_id = ur.tenant_id AND a.user_id = @userId AND a.role_id = ur.role_id
             WHERE ur.tenant_id = @tenantId AND ur.user_id = @userId",
            new { tenantId, userId })).ToList();
        if (rows.Count == 0) return;

        var userRoleIds = rows.Select(r => r.RoleId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var assignments = rows.Where(r => r.AssignmentRoleId != null)
            .Select(r => new BranchRoleScopeRules.AssignmentRow(r.RoleId, r.BranchId, r.IsActive, r.IsEffectiveToday, r.OwnsRole));
        var denied = BranchRoleScopeRules.RolesNotEffectiveAtBranch(userRoleIds, assignments, branchId);
        if (denied.Count == 0) return;

        var allowedRoleIds = userRoleIds.Where(id => !denied.Contains(id)).ToList();
        var allowedRolePermissions = allowedRoleIds.Count == 0
            ? new List<string>()
            : (await conn.QueryAsync<string>(@"
                SELECT DISTINCT p.code FROM diab_his_sec_role_permissions rp
                  JOIN diab_his_sec_permissions p ON p.id = rp.permission_id
                 WHERE rp.role_id IN @allowedRoleIds",
                new { allowedRoleIds })).ToList();

        var identity = ctx.User.Identity as ClaimsIdentity;
        if (identity is null) return;
        var deniedCodes = rows.Where(r => denied.Contains(r.RoleId) && r.RoleCode != null).Select(r => r.RoleCode!)
            .Except(rows.Where(r => !denied.Contains(r.RoleId) && r.RoleCode != null).Select(r => r.RoleCode!))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var deniedNames = rows.Where(r => denied.Contains(r.RoleId) && r.RoleName != null).Select(r => r.RoleName!)
            .Except(rows.Where(r => !denied.Contains(r.RoleId) && r.RoleName != null).Select(r => r.RoleName!))
            .ToHashSet(StringComparer.Ordinal);
        var tokenPermissions = identity.FindAll("permissions").Select(c => c.Value).ToList();
        var effectivePermissions = BranchRoleScopeRules.EffectivePermissions(tokenPermissions, allowedRolePermissions);

        var claims = identity.Claims.Where(c =>
                c.Type != "permissions"
                && !(c.Type == "role_code" && deniedCodes.Contains(c.Value))
                && !(c.Type == identity.RoleClaimType && deniedNames.Contains(c.Value)))
            .Select(c => new Claim(c.Type, c.Value, c.ValueType, c.Issuer, c.OriginalIssuer))
            .ToList();
        claims.AddRange(effectivePermissions.Select(p => new Claim("permissions", p)));
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, identity.AuthenticationType, identity.NameClaimType, identity.RoleClaimType));
    }

    private sealed class RoleAssignmentRow
    {
        public string RoleId { get; set; } = "";
        public string? RoleCode { get; set; }
        public string? RoleName { get; set; }
        public string? AssignmentRoleId { get; set; }
        public int? BranchId { get; set; }
        public bool IsActive { get; set; }
        public bool IsEffectiveToday { get; set; }
        public bool OwnsRole { get; set; }
    }

    private static async Task WriteForbidden(HttpContext ctx, int targetBranchId)
    {
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        ctx.Response.ContentType = "application/json";
        await ctx.Response.WriteAsJsonAsync(new
        {
            error = new
            {
                code = "BRANCH_ACCESS_DENIED",
                message = "Bạn không có quyền truy cập chi nhánh này",
                details = new { branch_id = targetBranchId }
            }
        });
    }
}
