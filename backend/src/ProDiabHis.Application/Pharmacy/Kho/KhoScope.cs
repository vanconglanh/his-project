using ProDiabHis.Application.Pharmacy.Warehouse;
using System.Data;
using Dapper;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.Pharmacy.Kho;

// Class co setter (khong dung record vi tri): Dapper map theo ten cot, khong phu thuoc kieu MySQL tra ve (BIGINT/INT).
public sealed class KhoWarehouseDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsCentral { get; set; }
    public int? BranchId { get; set; }
    /// <summary>Phap nhan so huu kho (9301). NULL = phap nhan chinh.</summary>
    public int? LegalEntityId { get; set; }
}

/// <summary>Pham vi kho cua nguoi dung hien tai.</summary>
public sealed class KhoScope
{
    public bool ViewAll { get; init; }
    public IReadOnlyList<KhoWarehouseDto> Warehouses { get; init; } = Array.Empty<KhoWarehouseDto>();
    /// <summary>Kho dang loc (null = tat ca kho trong pham vi).</summary>
    public int? SelectedId { get; init; }

    public IReadOnlyList<int> Ids =>
        SelectedId is int id ? new[] { id } : Warehouses.Select(w => w.Id).DefaultIfEmpty(-1).ToList();

    /// <summary>Lo chua gan kho (du lieu cu) chi tinh khi xem toan he thong.</summary>
    public bool IncludeUnassigned => ViewAll && SelectedId is null;

    public IReadOnlyList<int> BranchIds =>
        Warehouses.Where(w => SelectedId is null || w.Id == SelectedId)
                  .Where(w => w.BranchId.HasValue).Select(w => w.BranchId!.Value).Distinct().DefaultIfEmpty(-1).ToList();

    /// <summary>Kho tong trong pham vi -> thay moi chi nhanh (cho hang dang chuyen).</summary>
    public bool AllBranches => (ViewAll && SelectedId is null)
        || Warehouses.Any(w => w.IsCentral && (SelectedId is null || w.Id == SelectedId));

    public string Label => SelectedId is int id
        ? Warehouses.FirstOrDefault(w => w.Id == id)?.Name ?? $"Kho {id}"
        : "Tất cả kho";

    /// <summary>Dieu kien SQL cho bang ton (alias s). Tham so: @whIds, @inclUnassigned.</summary>
    public static string StockCondition(string alias) =>
        $"({alias}.warehouse_id IN @whIds OR (@inclUnassigned = 1 AND {alias}.warehouse_id IS NULL))";

    public void AddParams(DynamicParameters p)
    {
        p.Add("whIds", Ids);
        p.Add("inclUnassigned", IncludeUnassigned ? 1 : 0);
        p.Add("scopeBranchIds", BranchIds);
        p.Add("allBranches", AllBranches ? 1 : 0);
    }
}

/// <summary>
/// Xac dinh pham vi kho (Figma 06.1: "Nhan su chi nhanh chi thay kho minh; kho tong thay moi kho").
///  - Co quyen warehouse.view_all (admin, ke_toan, quan ly kho): moi kho cua tenant.
///  - Duoc gan o diab_his_pha_warehouse_staff: chi cac kho duoc gan (neu gan kho tong -> them moi kho).
///  - Chua gan kho nao: cac kho thuoc chi nhanh dang lam viec + kho tong (gia dinh, giu hanh vi cu).
/// </summary>
public static class KhoScopeResolver
{
    public const string ViewAllPermission = "warehouse.view_all";

    public static async Task<Result<KhoScope>> ResolveAsync(
        IDbConnection conn, ICurrentUser user, IPermissionChecker perm, IBranchProvider branch, int? requestedWarehouseId)
    {
        var tenantId = user.TenantId!.Value;
        var all = (await conn.QueryAsync<KhoWarehouseDto>(
            @"SELECT id AS Id, code AS Code, name AS Name, COALESCE(is_central,0) = 1 AS IsCentral, branch_id AS BranchId,
                     legal_entity_id AS LegalEntityId
              FROM pha_warehouses
              WHERE tenant_id = @tenantId AND deleted_at IS NULL AND COALESCE(is_active,1) = 1
              ORDER BY is_central DESC, code", new { tenantId })).ToList();

        var primaryId = await conn.ExecuteScalarAsync<int?>(
            "SELECT id FROM diab_his_sys_clinics WHERE tenant_id = @tenantId AND is_primary = 1 AND deleted_at IS NULL ORDER BY id LIMIT 1",
            new { tenantId });
        var branchLe = branch.BranchId > 0
            ? await conn.ExecuteScalarAsync<int?>(
                "SELECT clinic_id FROM diab_his_sys_branches WHERE id = @bid AND tenant_id = @tenantId",
                new { bid = branch.BranchId, tenantId })
            : null;
        var viewAll = perm.HasPermission(ViewAllPermission);
        List<KhoWarehouseDto> allowed;
        if (viewAll) allowed = all;
        else
        {
            var assigned = (await conn.QueryAsync<int>(
                "SELECT DISTINCT warehouse_id FROM diab_his_pha_warehouse_staff WHERE tenant_id = @tenantId AND user_id = @uid",
                new { tenantId, uid = user.UserId?.ToString() ?? "" })).ToHashSet();
            if (assigned.Count > 0)
            {
                // Nhan su kho tong thay moi kho CUNG PHAP NHAN voi kho tong do (Figma 06.1 + phan cap phap nhan).
                var centralLes = all.Where(w => w.IsCentral && assigned.Contains(w.Id))
                    .Select(w => WarehouseLegalRules.Effective(w.LegalEntityId, primaryId)).ToHashSet();
                allowed = all.Where(w => assigned.Contains(w.Id)
                    || (centralLes.Count > 0 && centralLes.Contains(WarehouseLegalRules.Effective(w.LegalEntityId, primaryId)))).ToList();
            }
            else
            {
                allowed = branch.IgnoreBranchFilter
                    ? all
                    : all.Where(w => WarehouseLegalRules.VisibleFromBranch(
                        new WarehouseLegalRow { Id = w.Id, IsCentral = w.IsCentral, BranchId = w.BranchId, LegalEntityId = w.LegalEntityId },
                        branch.BranchId, branchLe, primaryId)).ToList();
            }
        }

        if (requestedWarehouseId is int wid && allowed.All(w => w.Id != wid))
            return Result<KhoScope>.Failure("WAREHOUSE_FORBIDDEN", "Bạn không có quyền xem kho này.");

        return Result<KhoScope>.Success(new KhoScope
        {
            ViewAll = viewAll || allowed.Count == all.Count,
            Warehouses = allowed,
            SelectedId = requestedWarehouseId,
        });
    }
}
