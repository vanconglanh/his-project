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

// Code/Name de nullable: gui null phai ra 422 VALIDATION_ERROR voi thong bao nghiep vu (khong de model binding tra 400).
public record SaveLegalEntityRequest(
    string? Code, string? Name, string? LegalName, string? TaxCode, string? CskcbCode,
    string? Address, string? Phone, string? Email, string? InvoiceEmail, bool IsActive = true);

public class LegalEntityBranchDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsActive { get; set; }
}

public class LegalEntityWarehouseDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

/// <summary>Chi tiet phap nhan kem chi nhanh va kho tong.</summary>
public class LegalEntityDetailDto : LegalEntityDto
{
    public List<LegalEntityBranchDto> Branches { get; set; } = new();
    public List<LegalEntityWarehouseDto> CentralWarehouses { get; set; } = new();
}

/// <summary>Quy tac nghiep vu thuan (khong truy cap DB) cho phap nhan.</summary>
public static class LegalEntityRules
{
    /// <summary>MST hop le: 10 so, hoac 13 so (10 so + 3 so don vi phu thuoc, co the ngan cach bang dau gach).</summary>
    public static bool IsValidTaxCode(string? taxCode)
    {
        if (string.IsNullOrWhiteSpace(taxCode)) return true; // MST khong bat buoc
        var v = taxCode.Trim();
        if (v.Length == 14 && v[10] == '-') v = v.Remove(10, 1);
        return (v.Length == 10 || v.Length == 13) && v.All(c => c is >= '0' and <= '9');
    }

    public static bool IsValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return true;
        var v = email.Trim();
        if (v.Contains(' ')) return false;
        try { return new System.Net.Mail.MailAddress(v).Address == v; }
        catch (FormatException) { return false; }
    }

    // Do dai toi da theo cot DB (9006/9300) — vuot qua thi bao loi ro rang thay vi de MySQL nem loi 500.
    public const int MaxCode = 20, MaxName = 255, MaxLegalName = 255, MaxCskcb = 20, MaxPhone = 30, MaxEmail = 100, MaxInvoiceEmail = 255;

    /// <summary>Kiem tra du lieu tao/sua phap nhan. Tra ve thong bao loi tieng Viet hoac null neu hop le.</summary>
    public static string? ValidateSave(SaveLegalEntityRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Code) || r.Code.Trim().Length > MaxCode) return "Mã pháp nhân bắt buộc, tối đa 20 ký tự.";
        if (string.IsNullOrWhiteSpace(r.Name)) return "Tên pháp nhân không được để trống.";
        if (r.Name.Trim().Length > MaxName) return $"Tên pháp nhân tối đa {MaxName} ký tự.";
        if (TooLong(r.LegalName, MaxLegalName)) return $"Tên pháp lý tối đa {MaxLegalName} ký tự.";
        if (!IsValidTaxCode(r.TaxCode)) return "Mã số thuế phải gồm 10 hoặc 13 chữ số.";
        if (TooLong(r.CskcbCode, MaxCskcb)) return $"Mã CSKCB tối đa {MaxCskcb} ký tự.";
        if (TooLong(r.Phone, MaxPhone)) return $"Số điện thoại tối đa {MaxPhone} ký tự.";
        if (TooLong(r.Email, MaxEmail) || TooLong(r.InvoiceEmail, MaxInvoiceEmail)) return "Email quá dài.";
        if (!IsValidEmail(r.Email) || !IsValidEmail(r.InvoiceEmail)) return "Email không đúng định dạng.";
        return null;
    }

    static bool TooLong(string? v, int max) => !string.IsNullOrWhiteSpace(v) && v.Trim().Length > max;

    /// <summary>Chi nhanh tinh la "dang hoat dong" khi chan ngung phap nhan: chi theo co is_active = 1
    /// (khong tinh theo status vong doi; chi nhanh DRAFT/SUSPENDED da tat is_active khong chan).</summary>
    public const string ActiveBranchPredicate = "is_active = 1";

    /// <summary>Dieu kien ngung hoat dong: khong phai phap nhan chinh va khong con chi nhanh active. Tra ve thong bao loi hoac null.</summary>
    public static string? CheckDeactivate(bool isPrimary, int activeBranchCount)
    {
        if (isPrimary) return "Không thể ngưng pháp nhân chính. Hãy đặt pháp nhân khác làm pháp nhân chính trước.";
        if (activeBranchCount > 0) return $"Pháp nhân còn {activeBranchCount} chi nhánh đang hoạt động, không thể ngưng.";
        return null;
    }
}

public record ListLegalEntitiesQuery : IRequest<Result<IReadOnlyList<LegalEntityDto>>>;
public record SaveLegalEntityCommand(int? Id, SaveLegalEntityRequest Request) : IRequest<Result<LegalEntityDto>>;
public record SetPrimaryLegalEntityCommand(int Id) : IRequest<Result<LegalEntityDto>>;
public record GetLegalEntityQuery(int Id) : IRequest<Result<LegalEntityDetailDto>>;
public record DeactivateLegalEntityCommand(int Id) : IRequest<Result<LegalEntityDto>>;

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

public class GetLegalEntityHandler : IRequestHandler<GetLegalEntityQuery, Result<LegalEntityDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public GetLegalEntityHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<LegalEntityDetailDto>> Handle(GetLegalEntityQuery q, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        using var conn = (IDbConnection)_db.CreateConnection();
        var head = await LegalEntitySql.GetAsync(conn, tenantId, q.Id);
        if (head is null) return Result<LegalEntityDetailDto>.Failure("LEGAL_ENTITY_NOT_FOUND", "Không tìm thấy pháp nhân.");
        var detail = new LegalEntityDetailDto
        {
            Id = head.Id, Code = head.Code, Name = head.Name, LegalName = head.LegalName, TaxCode = head.TaxCode,
            CskcbCode = head.CskcbCode, Address = head.Address, Phone = head.Phone, Email = head.Email,
            InvoiceEmail = head.InvoiceEmail, IsPrimary = head.IsPrimary, IsActive = head.IsActive,
            BranchCount = head.BranchCount, CentralWarehouseCount = head.CentralWarehouseCount,
        };
        detail.Branches = (await conn.QueryAsync<LegalEntityBranchDto>(
            @"SELECT id AS Id, code AS Code, name AS Name, COALESCE(is_active, 1) = 1 AS IsActive
                FROM diab_his_sys_branches
               WHERE tenant_id = @tenantId AND clinic_id = @id AND deleted_at IS NULL ORDER BY sort_order, code",
            new { tenantId, id = q.Id })).ToList();
        detail.CentralWarehouses = (await conn.QueryAsync<LegalEntityWarehouseDto>(
            @"SELECT id AS Id, code AS Code, name AS Name FROM pha_warehouses
               WHERE tenant_id = @tenantId AND legal_entity_id = @id AND is_central = 1 AND deleted_at IS NULL ORDER BY code",
            new { tenantId, id = q.Id })).ToList();
        return Result<LegalEntityDetailDto>.Success(detail);
    }
}

public class DeactivateLegalEntityHandler : IRequestHandler<DeactivateLegalEntityCommand, Result<LegalEntityDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public DeactivateLegalEntityHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<LegalEntityDto>> Handle(DeactivateLegalEntityCommand cmd, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        using var conn = (IDbConnection)_db.CreateConnection();
        var le = await LegalEntitySql.GetAsync(conn, tenantId, cmd.Id);
        if (le is null) return Result<LegalEntityDto>.Failure("LEGAL_ENTITY_NOT_FOUND", "Không tìm thấy pháp nhân.");
        var active = await ActiveBranchCountAsync(conn, tenantId, cmd.Id);
        var err = LegalEntityRules.CheckDeactivate(le.IsPrimary, active);
        if (err != null) return Result<LegalEntityDto>.Failure("LEGAL_ENTITY_IN_USE", err);
        await conn.ExecuteAsync(
            "UPDATE diab_his_sys_clinics SET is_active = 0, updated_by = @by, updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
            new { id = cmd.Id, tenantId, by = _user.UserId?.ToString() });
        return Result<LegalEntityDto>.Success((await LegalEntitySql.GetAsync(conn, tenantId, cmd.Id))!);
    }

    internal static async Task<int> ActiveBranchCountAsync(IDbConnection conn, int tenantId, int id)
        => await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM diab_his_sys_branches WHERE tenant_id = @tenantId AND clinic_id = @id AND deleted_at IS NULL AND " + LegalEntityRules.ActiveBranchPredicate,
            new { tenantId, id });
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
        var invalid = LegalEntityRules.ValidateSave(r);
        if (invalid != null) return Result<LegalEntityDto>.Failure("VALIDATION_ERROR", invalid);

        var tenantId = _user.TenantId!.Value;
        using var conn = (IDbConnection)_db.CreateConnection();
        var dup = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM diab_his_sys_clinics WHERE tenant_id = @tenantId AND code = @code AND deleted_at IS NULL AND (@id IS NULL OR id <> @id)",
            new { tenantId, code = r.Code!.Trim(), id = cmd.Id });
        if (dup > 0) return Result<LegalEntityDto>.Failure("LEGAL_ENTITY_CODE_EXISTS", "Mã pháp nhân đã tồn tại.");

        // Tat hoat dong qua form sua cung phai theo quy tac ngung hoat dong.
        if (cmd.Id is not null && !r.IsActive)
        {
            var cur = await LegalEntitySql.GetAsync(conn, tenantId, cmd.Id.Value);
            if (cur is null) return Result<LegalEntityDto>.Failure("LEGAL_ENTITY_NOT_FOUND", "Không tìm thấy pháp nhân.");
            if (cur.IsActive && !cur.IsPrimary)
            {
                var err = LegalEntityRules.CheckDeactivate(false, await DeactivateLegalEntityHandler.ActiveBranchCountAsync(conn, tenantId, cmd.Id.Value));
                if (err != null) return Result<LegalEntityDto>.Failure("LEGAL_ENTITY_IN_USE", err);
            }
        }

        var prm = new
        {
            tenantId, id = cmd.Id, code = r.Code!.Trim(), name = r.Name!.Trim(), legalName = Clean(r.LegalName),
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
