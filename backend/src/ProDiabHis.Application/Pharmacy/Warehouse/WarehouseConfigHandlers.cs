using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.Pharmacy.Warehouse;

// Man Cau hinh kho theo Figma "2. Kho" > 02.2 (K-101, K-504):
// moi PHAP NHAN mot kho tong (khong thuoc chi nhanh, 9301) + cac kho chi nhanh, gan nhan su theo kho.

public record WarehouseStaffDto(string UserId, string FullName, string Duty);

public record WarehouseConfigDto(
    int Id, string Code, string Name, bool IsCentral, int? BranchId, string? BranchName,
    bool IsActive, string? Address, IReadOnlyList<WarehouseStaffDto> Staff,
    int? LegalEntityId = null, string? LegalEntityName = null);

public record WarehouseConfigRequest(
    string Code, string Name, bool IsCentral, int? BranchId, bool IsActive, string? Address,
    IReadOnlyList<WarehouseStaffInput>? Staff, int? LegalEntityId = null);

public record WarehouseStaffInput(string UserId, string Duty);

public record ListWarehouseConfigQuery : IRequest<Result<IReadOnlyList<WarehouseConfigDto>>>;
public record SaveWarehouseConfigCommand(int? Id, WarehouseConfigRequest Request) : IRequest<Result<WarehouseConfigDto>>;

public class ListWarehouseConfigHandler : IRequestHandler<ListWarehouseConfigQuery, Result<IReadOnlyList<WarehouseConfigDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public ListWarehouseConfigHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<IReadOnlyList<WarehouseConfigDto>>> Handle(ListWarehouseConfigQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var tenantId = _user.TenantId!.Value;
        var items = await WarehouseConfigSql.LoadAsync(conn, tenantId, null);
        return Result<IReadOnlyList<WarehouseConfigDto>>.Success(items);
    }
}

public class SaveWarehouseConfigHandler : IRequestHandler<SaveWarehouseConfigCommand, Result<WarehouseConfigDto>>
{
    private static readonly HashSet<string> Duties = new() { "MAKER", "APPROVER", "DELEGATE" };
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public SaveWarehouseConfigHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<WarehouseConfigDto>> Handle(SaveWarehouseConfigCommand cmd, CancellationToken ct)
    {
        var r = cmd.Request;
        if (string.IsNullOrWhiteSpace(r.Code) || string.IsNullOrWhiteSpace(r.Name))
            return Result<WarehouseConfigDto>.Failure("WAREHOUSE_INVALID", "Mã kho và tên kho không được để trống.");
        if (!r.IsCentral && r.BranchId is null)
            return Result<WarehouseConfigDto>.Failure("WAREHOUSE_BRANCH_REQUIRED", "Kho chi nhánh phải chọn chi nhánh.");

        using var conn = (IDbConnection)_db.CreateConnection();
        if (conn.State != ConnectionState.Open) conn.Open();
        var tenantId = _user.TenantId!.Value;
        using var tx = conn.BeginTransaction();

        // Phap nhan: kho tong chon phap nhan (mac dinh phap nhan chinh); kho chi nhanh lay theo chi nhanh.
        var primaryId = await conn.ExecuteScalarAsync<int?>(
            "SELECT id FROM diab_his_sys_clinics WHERE tenant_id = @tenantId AND is_primary = 1 AND deleted_at IS NULL ORDER BY id LIMIT 1",
            new { tenantId }, tx);
        int? legalEntityId;
        if (r.IsCentral)
        {
            legalEntityId = r.LegalEntityId ?? primaryId;
            if (r.LegalEntityId is int le)
            {
                var leOk = await conn.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM diab_his_sys_clinics WHERE id = @le AND tenant_id = @tenantId AND deleted_at IS NULL",
                    new { le, tenantId }, tx);
                if (leOk == 0)
                    return Result<WarehouseConfigDto>.Failure("LEGAL_ENTITY_NOT_FOUND", "Không tìm thấy pháp nhân.");
            }
            var centrals = await conn.QueryAsync<WarehouseLegalRow>(
                @"SELECT id AS Id, 1 = 1 AS IsCentral, branch_id AS BranchId, legal_entity_id AS LegalEntityId
                  FROM pha_warehouses WHERE tenant_id = @tenantId AND is_central = 1 AND deleted_at IS NULL",
                new { tenantId }, tx);
            if (WarehouseLegalRules.CentralExists(centrals, cmd.Id, legalEntityId, primaryId))
                return Result<WarehouseConfigDto>.Failure("WAREHOUSE_CENTRAL_EXISTS",
                    "Mỗi pháp nhân chỉ có một kho tổng. Pháp nhân này đã có kho tổng.");
        }
        else
        {
            var branchLe = await conn.QueryFirstOrDefaultAsync<int?>(
                "SELECT COALESCE(clinic_id, 0) FROM diab_his_sys_branches WHERE id = @bid AND tenant_id = @tenantId AND deleted_at IS NULL",
                new { bid = r.BranchId, tenantId }, tx);
            if (branchLe is null)
                return Result<WarehouseConfigDto>.Failure("BRANCH_NOT_FOUND", "Không tìm thấy chi nhánh.");
            legalEntityId = branchLe > 0 ? branchLe : primaryId;
        }

        var dup = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM pha_warehouses WHERE tenant_id = @tenantId AND code = @code AND deleted_at IS NULL AND (@id IS NULL OR id <> @id)",
            new { tenantId, code = r.Code.Trim(), id = cmd.Id }, tx);
        if (dup > 0)
            return Result<WarehouseConfigDto>.Failure("WAREHOUSE_CODE_EXISTS", "Mã kho đã tồn tại.");

        // Kho tong khong thuoc chi nhanh: branch_id NULL (hien o moi chi nhanh).
        var branchId = r.IsCentral ? null : r.BranchId;
        var type = r.IsCentral ? "CENTRAL" : "BRANCH";
        int id;
        if (cmd.Id is null)
        {
            id = await conn.ExecuteScalarAsync<int>(
                @"INSERT INTO pha_warehouses (tenant_id, branch_id, legal_entity_id, code, name, type, address, is_central, is_active, created_at, updated_at)
                  VALUES (@tenantId, @branchId, @legalEntityId, @code, @name, @type, @address, @central, @active, NOW(), NOW());
                  SELECT LAST_INSERT_ID();",
                new { tenantId, branchId, legalEntityId, code = r.Code.Trim(), name = r.Name.Trim(), type, address = r.Address,
                      central = r.IsCentral ? 1 : 0, active = r.IsActive ? 1 : 0 }, tx);
        }
        else
        {
            id = cmd.Id.Value;
            var n = await conn.ExecuteAsync(
                @"UPDATE pha_warehouses SET branch_id=@branchId, legal_entity_id=@legalEntityId, code=@code, name=@name, type=@type, address=@address,
                  is_central=@central, is_active=@active, updated_at=NOW()
                  WHERE id=@id AND tenant_id=@tenantId AND deleted_at IS NULL",
                new { tenantId, branchId, legalEntityId, code = r.Code.Trim(), name = r.Name.Trim(), type, address = r.Address,
                      central = r.IsCentral ? 1 : 0, active = r.IsActive ? 1 : 0, id }, tx);
            if (n == 0) return Result<WarehouseConfigDto>.Failure("PHARMACY_WAREHOUSE_NOT_FOUND", "Không tìm thấy kho.");
        }

        if (r.Staff is not null)
        {
            await conn.ExecuteAsync("DELETE FROM diab_his_pha_warehouse_staff WHERE tenant_id=@tenantId AND warehouse_id=@id",
                new { tenantId, id }, tx);
            foreach (var s in r.Staff.Where(s => Duties.Contains(s.Duty)).DistinctBy(s => (s.UserId, s.Duty)))
            {
                await conn.ExecuteAsync(
                    @"INSERT INTO diab_his_pha_warehouse_staff (tenant_id, warehouse_id, user_id, duty, created_by)
                      SELECT @tenantId, @id, u.id, @duty, @by FROM diab_his_sec_users u
                      WHERE u.id = @uid AND u.tenant_id = @tenantId AND u.deleted_at IS NULL",
                    new { tenantId, id, uid = s.UserId, duty = s.Duty, by = _user.UserId?.ToString() }, tx);
            }
        }
        tx.Commit();

        var saved = await WarehouseConfigSql.LoadAsync(conn, tenantId, id);
        return Result<WarehouseConfigDto>.Success(saved.Single());
    }
}

internal class WarehouseConfigRow
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public long IsCentral { get; set; }
    public int? BranchId { get; set; }
    public string? BranchName { get; set; }
    public long IsActive { get; set; }
    public string? Address { get; set; }
    public int? LegalEntityId { get; set; }
    public string? LegalEntityName { get; set; }
}

internal static class WarehouseConfigSql
{
    public static async Task<IReadOnlyList<WarehouseConfigDto>> LoadAsync(IDbConnection conn, int tenantId, int? id)
    {
        var rows = (await conn.QueryAsync<WarehouseConfigRow>(
            @"SELECT w.id AS Id, w.code AS Code, w.name AS Name, COALESCE(w.is_central, 0) AS IsCentral, w.branch_id AS BranchId,
                     b.name AS BranchName, COALESCE(w.is_active, 1) AS IsActive, w.address AS Address,
                     COALESCE(w.legal_entity_id, b.clinic_id, pc.id) AS LegalEntityId, le.name AS LegalEntityName
              FROM pha_warehouses w
              LEFT JOIN diab_his_sys_branches b ON b.id = w.branch_id AND b.tenant_id = w.tenant_id
              LEFT JOIN diab_his_sys_clinics pc ON pc.tenant_id = w.tenant_id AND pc.is_primary = 1 AND pc.deleted_at IS NULL
              LEFT JOIN diab_his_sys_clinics le ON le.id = COALESCE(w.legal_entity_id, b.clinic_id, pc.id) AND le.tenant_id = w.tenant_id
              WHERE w.tenant_id = @tenantId AND w.deleted_at IS NULL AND (@id IS NULL OR w.id = @id)
              ORDER BY COALESCE(w.is_central, 0) DESC, w.code",
            new { tenantId, id })).ToList();
        var staff = (await conn.QueryAsync<(int WarehouseId, string UserId, string? FullName, string Duty)>(
            @"SELECT s.warehouse_id, s.user_id, u.full_name, s.duty
              FROM diab_his_pha_warehouse_staff s
              JOIN diab_his_sec_users u ON u.id = s.user_id AND u.tenant_id = s.tenant_id
              WHERE s.tenant_id = @tenantId AND (@id IS NULL OR s.warehouse_id = @id)
              ORDER BY u.full_name",
            new { tenantId, id })).ToList();
        return rows.Select(r => new WarehouseConfigDto(
            r.Id, r.Code, r.Name, r.IsCentral != 0, r.BranchId, r.BranchName, r.IsActive != 0, r.Address,
            staff.Where(s => s.WarehouseId == r.Id).Select(s => new WarehouseStaffDto(s.UserId, s.FullName ?? "", s.Duty)).ToList(),
            r.LegalEntityId, r.LegalEntityName))
            .ToList();
    }
}
