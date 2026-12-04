using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.LegalEntities;

// Phap nhan = bang diab_his_sys_clinics (9300). Them nguoi & gan vai tro van o cap phap nhan/admin (man Nguoi dung);
// cau hinh nhay cam (cong no, petty cash, gia ban) giu nguyen o cap tenant = phap nhan chinh.

public class LegalEntityDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? LegalName { get; set; }
    public string? TaxCode { get; set; }
    public string? CskcbCode { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? InvoiceEmail { get; set; }
    public bool IsPrimary { get; set; }
    public bool IsActive { get; set; }
    public int BranchCount { get; set; }
    public int CentralWarehouseCount { get; set; }
}

public record SaveLegalEntityRequest(
    string Code, string Name, string? LegalName, string? TaxCode, string? CskcbCode,
    string? Address, string? Phone, string? Email, string? InvoiceEmail, bool IsActive = true);

public record ListLegalEntitiesQuery : IRequest<Result<IReadOnlyList<LegalEntityDto>>>;
public record SaveLegalEntityCommand(int? Id, SaveLegalEntityRequest Request) : IRequest<Result<LegalEntityDto>>;
public record SetPrimaryLegalEntityCommand(int Id) : IRequest<Result<LegalEntityDto>>;

internal static class LegalEntitySql
{
    public const string Select = @"
        SELECT c.id AS Id, c.code AS Code, c.name AS Name, c.legal_name AS LegalName, c.tax_code AS TaxCode,
               c.cskcb_code AS CskcbCode, c.address AS Address, c.phone AS Phone, c.email AS Email,
               c.invoice_email AS InvoiceEmail, COALESCE(c.is_primary, 0) = 1 AS IsPrimary, COALESCE(c.is_active, 1) = 1 AS IsActive,
               (SELECT COUNT(*) FROM diab_his_sys_branches b WHERE b.tenant_id = c.tenant_id AND b.clinic_id = c.id AND b.deleted_at IS NULL) AS BranchCount,
               (SELECT COUNT(*) FROM pha_warehouses w WHERE w.tenant_id = c.tenant_id AND w.legal_entity_id = c.id
                   AND w.is_central = 1 AND w.deleted_at IS NULL) AS CentralWarehouseCount
          FROM diab_his_sys_clinics c
         WHERE c.tenant_id = @tenantId AND c.deleted_at IS NULL";

    public static async Task<LegalEntityDto?> GetAsync(IDbConnection conn, int tenantId, int id, IDbTransaction? tx = null)
        => await conn.QueryFirstOrDefaultAsync<LegalEntityDto>(Select + " AND c.id = @id", new { tenantId, id }, tx);
}

public class ListLegalEntitiesHandler : IRequestHandler<ListLegalEntitiesQuery, Result<IReadOnlyList<LegalEntityDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public ListLegalEntitiesHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<IReadOnlyList<LegalEntityDto>>> Handle(ListLegalEntitiesQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var rows = await conn.QueryAsync<LegalEntityDto>(LegalEntitySql.Select + " ORDER BY c.is_primary DESC, c.code",
            new { tenantId = _user.TenantId!.Value });
        return Result<IReadOnlyList<LegalEntityDto>>.Success(rows.ToList());
    }
}

public class SaveLegalEntityHandler : IRequestHandler<SaveLegalEntityCommand, Result<LegalEntityDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public SaveLegalEntityHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<LegalEntityDto>> Handle(SaveLegalEntityCommand cmd, CancellationToken ct)
    {
        var r = cmd.Request;
        if (string.IsNullOrWhiteSpace(r.Code) || r.Code.Trim().Length > 20)
            return Result<LegalEntityDto>.Failure("VALIDATION_ERROR", "Mã pháp nhân bắt buộc, tối đa 20 ký tự.");
        if (string.IsNullOrWhiteSpace(r.Name))
            return Result<LegalEntityDto>.Failure("VALIDATION_ERROR", "Tên pháp nhân không được để trống.");
        if (!string.IsNullOrWhiteSpace(r.TaxCode) && r.TaxCode.Trim().Length > 20)
            return Result<LegalEntityDto>.Failure("VALIDATION_ERROR", "Mã số thuế tối đa 20 ký tự.");

        var tenantId = _user.TenantId!.Value;
        using var conn = (IDbConnection)_db.CreateConnection();
        var dup = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM diab_his_sys_clinics WHERE tenant_id = @tenantId AND code = @code AND deleted_at IS NULL AND (@id IS NULL OR id <> @id)",
            new { tenantId, code = r.Code.Trim(), id = cmd.Id });
        if (dup > 0) return Result<LegalEntityDto>.Failure("LEGAL_ENTITY_CODE_EXISTS", "Mã pháp nhân đã tồn tại.");

        var prm = new
        {
            tenantId, id = cmd.Id, code = r.Code.Trim(), name = r.Name.Trim(), legalName = Clean(r.LegalName),
            taxCode = Clean(r.TaxCode), cskcb = Clean(r.CskcbCode), address = Clean(r.Address), phone = Clean(r.Phone),
            email = Clean(r.Email), invoiceEmail = Clean(r.InvoiceEmail), active = r.IsActive ? 1 : 0,
            by = _user.UserId?.ToString()
        };
        int id;
        if (cmd.Id is null)
        {
            // Phap nhan dau tien cua tenant tu dong la phap nhan chinh.
            id = await conn.ExecuteScalarAsync<int>(
                @"INSERT INTO diab_his_sys_clinics (tenant_id, code, name, legal_name, tax_code, cskcb_code, address, phone, email,
                      invoice_email, is_primary, is_active, created_at, created_by, updated_at)
                  SELECT @tenantId, @code, @name, @legalName, @taxCode, @cskcb, @address, @phone, @email, @invoiceEmail,
                         NOT EXISTS (SELECT 1 FROM diab_his_sys_clinics x WHERE x.tenant_id = @tenantId AND x.deleted_at IS NULL),
                         @active, NOW(), @by, NOW();
                  SELECT LAST_INSERT_ID();", prm);
        }
        else
        {
            id = cmd.Id.Value;
            var n = await conn.ExecuteAsync(
                @"UPDATE diab_his_sys_clinics SET code=@code, name=@name, legal_name=@legalName, tax_code=@taxCode,
                      cskcb_code=@cskcb, address=@address, phone=@phone, email=@email, invoice_email=@invoiceEmail,
                      is_active = CASE WHEN is_primary = 1 THEN 1 ELSE @active END, updated_by=@by, updated_at=NOW()
                  WHERE id=@id AND tenant_id=@tenantId AND deleted_at IS NULL", prm);
            if (n == 0) return Result<LegalEntityDto>.Failure("LEGAL_ENTITY_NOT_FOUND", "Không tìm thấy pháp nhân.");
        }
        return Result<LegalEntityDto>.Success((await LegalEntitySql.GetAsync(conn, tenantId, id))!);
    }

    static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}

public class SetPrimaryLegalEntityHandler : IRequestHandler<SetPrimaryLegalEntityCommand, Result<LegalEntityDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public SetPrimaryLegalEntityHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<LegalEntityDto>> Handle(SetPrimaryLegalEntityCommand cmd, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        using var conn = (IDbConnection)_db.CreateConnection();
        if (conn.State != ConnectionState.Open) conn.Open();
        using var tx = conn.BeginTransaction();
        var exists = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM diab_his_sys_clinics WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
            new { id = cmd.Id, tenantId }, tx);
        if (exists == 0) return Result<LegalEntityDto>.Failure("LEGAL_ENTITY_NOT_FOUND", "Không tìm thấy pháp nhân.");
        await conn.ExecuteAsync(
            @"UPDATE diab_his_sys_clinics SET is_primary = CASE WHEN id = @id THEN 1 ELSE 0 END,
                  is_active = CASE WHEN id = @id THEN 1 ELSE is_active END, updated_at = NOW()
              WHERE tenant_id = @tenantId AND deleted_at IS NULL", new { id = cmd.Id, tenantId }, tx);
        tx.Commit();
        return Result<LegalEntityDto>.Success((await LegalEntitySql.GetAsync(conn, tenantId, cmd.Id))!);
    }
}
