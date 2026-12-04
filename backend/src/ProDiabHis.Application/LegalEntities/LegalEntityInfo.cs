using System.Data;
using Dapper;
using ProDiabHis.Application.Reports;

namespace ProDiabHis.Application.LegalEntities;

/// <summary>
/// Phan cap He thong (tenant) -> Phap nhan (diab_his_sys_clinics) -> Chi nhanh -> Kho.
/// Hoa don / letterhead / XML BHYT dung thong tin PHAP NHAN cua chi nhanh (ten, MST, dia chi);
/// ma CSKCB uu tien chi nhanh -> phap nhan -> tenant. Thieu phap nhan -> fallback tenant (hanh vi cu).
/// </summary>
public class LegalEntityRow
{
    public int Id { get; set; }
    public string? Name { get; set; }
    public string? LegalName { get; set; }
    public string? TaxCode { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? CskcbCode { get; set; }
}

public class TenantOrgRow
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? CompanyName { get; set; }
    public string? TaxCode { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? EmailSupport { get; set; }
    public string? CskcbCode { get; set; }
    public string? LogoUrl { get; set; }
    public string? Slogan { get; set; }
    public string? Website { get; set; }
}

public class BranchOrgRow
{
    public int Id { get; set; }
    public int? ClinicId { get; set; }
    public string? CskcbCode { get; set; }
}

/// <summary>Thong tin dung de in hoa don / xuat BHYT sau khi da chon nguon.</summary>
public record InvoiceIssuerInfo(string? LegalName, string? TaxCode, string? Address, string? Phone, string? Email, string? CskcbCode);

public static class LegalEntityPicker
{
    static string? First(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();

    /// <summary>Quy tac chon (thuan, co unit test): phap nhan truoc, tenant sau; CSKCB: chi nhanh -> phap nhan -> tenant.</summary>
    public static InvoiceIssuerInfo Pick(BranchOrgRow? branch, LegalEntityRow? legal, TenantOrgRow? tenant) => new(
        LegalName: First(legal?.LegalName, legal?.Name, tenant?.CompanyName, tenant?.Name),
        TaxCode: First(legal?.TaxCode, tenant?.TaxCode),
        Address: First(legal?.Address, tenant?.Address),
        Phone: First(legal?.Phone, tenant?.Phone),
        Email: First(legal?.Email, tenant?.Email),
        CskcbCode: First(branch?.CskcbCode, legal?.CskcbCode, tenant?.CskcbCode));

    /// <summary>Phap nhan ap dung cho chi nhanh: phap nhan cua chi nhanh, khong co thi phap nhan chinh.</summary>
    public static LegalEntityRow? ForBranch(BranchOrgRow? branch, IReadOnlyList<LegalEntityRow> all, int? primaryId)
        => all.FirstOrDefault(l => branch?.ClinicId is int c && l.Id == c)
           ?? all.FirstOrDefault(l => primaryId is int p && l.Id == p)
           ?? (all.Count == 1 ? all[0] : null);
}

public static class LegalEntityResolver
{
    const string LegalCols = @"id AS Id, name AS Name, legal_name AS LegalName, tax_code AS TaxCode, address AS Address,
        phone AS Phone, email AS Email, cskcb_code AS CskcbCode";

    public static async Task<(BranchOrgRow? Branch, LegalEntityRow? Legal, TenantOrgRow? Tenant)> LoadAsync(
        IDbConnection conn, int tenantId, int? branchId, IDbTransaction? tx = null)
    {
        var tenant = await conn.QueryFirstOrDefaultAsync<TenantOrgRow>(
            @"SELECT code AS Code, name AS Name, company_name AS CompanyName, tax_code AS TaxCode, address AS Address,
                     phone AS Phone, email AS Email, email_support AS EmailSupport, cskcb_code AS CskcbCode,
                     logo_url AS LogoUrl, slogan AS Slogan, website AS Website
              FROM diab_his_sys_tenants WHERE id = @tenantId", new { tenantId }, tx);
        BranchOrgRow? branch = null;
        if (branchId is int bid && bid > 0)
            branch = await conn.QueryFirstOrDefaultAsync<BranchOrgRow>(
                @"SELECT id AS Id, clinic_id AS ClinicId, cskcb_code AS CskcbCode FROM diab_his_sys_branches
                  WHERE id = @bid AND tenant_id = @tenantId AND deleted_at IS NULL", new { bid, tenantId }, tx);
        LegalEntityRow? legal = null;
        try
        {
            legal = await conn.QueryFirstOrDefaultAsync<LegalEntityRow>(
                $@"SELECT {LegalCols} FROM diab_his_sys_clinics
                   WHERE tenant_id = @tenantId AND deleted_at IS NULL AND COALESCE(is_active, 1) = 1
                     AND (id = @clinicId OR (@clinicId IS NULL AND is_primary = 1))
                   ORDER BY (id = @clinicId) DESC, is_primary DESC, id LIMIT 1",
                new { tenantId, clinicId = branch?.ClinicId }, tx);
        }
        catch (Exception)
        {
            // Chua chay migration 9300 (thieu cot legal_name/tax_code/is_primary) -> fallback tenant.
            legal = null;
        }
        return (branch, legal, tenant);
    }

    public static async Task<InvoiceIssuerInfo> ResolveIssuerAsync(IDbConnection conn, int tenantId, int? branchId, IDbTransaction? tx = null)
    {
        var (b, l, t) = await LoadAsync(conn, tenantId, branchId, tx);
        return LegalEntityPicker.Pick(b, l, t);
    }

    /// <summary>Letterhead in: ten hien thi giu theo tenant; ten cong ty, MST, dia chi, CSKCB theo phap nhan/chi nhanh.</summary>
    public static async Task<LetterheadDto?> LoadLetterheadAsync(IDbConnection conn, int tenantId, int? branchId, IDbTransaction? tx = null)
    {
        var (b, l, t) = await LoadAsync(conn, tenantId, branchId, tx);
        if (t is null) return null;
        var p = LegalEntityPicker.Pick(b, l, t);
        return new LetterheadDto(t.Name ?? "", p.CskcbCode, p.LegalName, p.Address,
            t.Phone, t.Email, t.EmailSupport, t.LogoUrl, t.Slogan, t.Website) { TaxCode = p.TaxCode };
    }

    /// <summary>Letterhead theo chi nhanh cua hoa don (diab_his_bil_billing.branch_id).</summary>
    public static async Task<LetterheadDto?> LoadLetterheadForBillingAsync(IDbConnection conn, int tenantId, string billingId)
    {
        var branchId = await conn.ExecuteScalarAsync<int?>(
            "SELECT branch_id FROM diab_his_bil_billing WHERE id = @billingId AND tenant_id = @tenantId",
            new { billingId, tenantId });
        return await LoadLetterheadAsync(conn, tenantId, branchId);
    }
}
