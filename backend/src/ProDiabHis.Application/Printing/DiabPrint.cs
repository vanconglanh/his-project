using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.EntityFrameworkCore;
using ProDiabHis.Application.Auth;
using ProDiabHis.Application.EMR;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.Printing;

// HIS-041 / HIS-042: phieu chi dinh CLS va don thuoc A4 theo Figma "DiaB | HIS - Prints" (10:785, 11:785).

/// <summary>Khoi benh nhan dung chung cua cac ban in. Truong rong thi ban in an ca nhan.</summary>
public record DiabPrintPatient(
    string Code, string Name, string? Gender, DateOnly? DateOfBirth, bool DobYearOnly,
    string? Ethnicity, string? Nationality, string? Occupation, string? Phone, string? Email, string? Address);

public record DiabOrderLine(string Category, string Name, int Quantity, string? Remark = null);

public record DiabOrderPrint(
    OutpatientPrintHeader Header, DiabPrintPatient Patient, DateTime IssuedAtLocal, string? Diagnosis,
    IReadOnlyList<DiabOrderLine> Lines, string? DoctorName);

public record DiabRxLine(
    string Name, string? Generic, string? Strength, decimal Quantity, string? Unit, string? DoseUnit, int? Days,
    decimal Morning, decimal Noon, decimal Afternoon, decimal Evening, string? Usage, bool IsSupply)
{
    public bool HasDose => Morning + Noon + Afternoon + Evening > 0;
}

public record DiabRxFollowUp(int Days, DateOnly Date);

public record DiabRxPrint(
    OutpatientPrintHeader Header, DiabPrintPatient Patient, DateTime IssuedAtLocal,
    string? BloodPressure, string? Pulse, string? Temperature, string? Weight,
    string? Diagnosis, string? Allergy, IReadOnlyList<DiabRxLine> Lines,
    DiabRxFollowUp? FollowUp, string? Advice, string? DoctorName, string? PrescriptionNo = null);

public interface IDiabPrintPdfBuilder
{
    Task<byte[]> BuildOrdersAsync(DiabOrderPrint data, CancellationToken ct = default);
    Task<byte[]> BuildPrescriptionAsync(DiabRxPrint data, CancellationToken ct = default);
}

/// <summary>Ham thuan cho ban in (co unit test).</summary>
public static class DiabPrintRules
{
    public const string Lab = "XÉT NGHIỆM";
    public const string Imaging = "CHẨN ĐOÁN HÌNH ẢNH";
    public const string Functional = "THĂM DÒ CHỨC NĂNG";
    public static readonly string[] CategoryOrder = { Lab, Imaging, Functional };
    public const string NoAllergy = "Chưa ghi nhận tiền căn dị ứng.";

    private static readonly HashSet<string> ImagingModalities = new(StringComparer.OrdinalIgnoreCase)
        { "US", "XRAY", "XQ", "CT", "MRI", "MAMMO", "DEXA" };

    /// <summary>group: LAB hoac modality cua chi dinh.</summary>
    public static string Category(string group) =>
        group == "LAB" ? Lab : ImagingModalities.Contains(group.Trim()) ? Imaging : Functional;

    /// <summary>"Ten (ma ICD)"; nhieu chan doan noi bang "; ".</summary>
    public static string? JoinDiagnoses(IEnumerable<OutpatientIcdLine> lines)
    {
        var parts = lines.Where(d => !string.IsNullOrWhiteSpace(d.Name))
            .Select(d => string.IsNullOrWhiteSpace(d.IcdCode) || d.Name.Contains($"({d.IcdCode.Trim()})", StringComparison.OrdinalIgnoreCase)
                ? d.Name.Trim() : $"{d.Name.Trim()} ({d.IcdCode.Trim()})")
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    /// <summary>Hoat chat + ham luong; khong lap ham luong da co trong ten hoat chat.</summary>
    public static string? GenericText(string? generic, string? strength)
    {
        static string Norm(string s) => Regex.Replace(s, @"\s", "").ToLowerInvariant();
        var g = generic?.Trim() ?? "";
        var s = strength?.Trim() ?? "";
        if (g.Length == 0) return s.Length == 0 ? null : s;
        return s.Length == 0 || Norm(g).Contains(Norm(s)) ? g : $"{g} {s}";
    }

    /// <summary>Don vi thuong: "Viên" -> "viên"; giu nguyen don vi viet hoa nhu "IU".</summary>
    public static string Unit(string? unit)
    {
        var u = unit?.Trim() ?? "";
        return u.Length > 1 && u.All(c => !char.IsLetter(c) || char.IsUpper(c)) ? u : u.ToLowerInvariant();
    }

    public static string DoseText(decimal dose, string? unit) =>
        dose <= 0 ? "—" : $"{OutpatientPrintRules.Num(dose, 2)} {Unit(unit)}".Trim();

    private static readonly Regex SupplyCategory = new(@"^\s*(vật tư|vtyt|dụng cụ)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Vat tu khong lieu: the thap, khong in so ngay va 4 cot lieu. Chi nhan theo NHOM THUOC (Cam chot 26/11/2026);
    /// khong chac la vat tu thi in nhu thuoc thuong de khong mat dong lieu.
    /// </summary>
    public static bool IsSupply(string? category, bool hasDose) => !hasDose && SupplyCategory.IsMatch(category ?? "");

    /// <summary>Goi xet nghiem co thanh phan trong danh muc: "Lipid máu (CHOL, TG, HDL-C, LDL-C)".</summary>
    public static string WithComponents(string name, string? components) =>
        string.IsNullOrWhiteSpace(components) || name.Contains('(') ? name : $"{name.Trim()} ({components.Trim()})";

    public static string FollowUpLead(int days) => days % 7 == 0 ? $"{days / 7} tuần" : $"{days} ngày";

    /// <summary>Chuoi "x; y" khong trung.</summary>
    public static string? JoinDistinct(IEnumerable<string?> parts)
    {
        var xs = parts.Select(p => p?.Trim() ?? "").Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return xs.Count == 0 ? null : string.Join("; ", xs);
    }
}

/// <summary>Nap du lieu chung cua ban in (dau trang, benh nhan, chan doan, sinh hieu). Loc tenant tuong minh.</summary>
public class DiabPrintLoader
{
    private readonly IApplicationDbContext _db;
    public DiabPrintLoader(IApplicationDbContext db) => _db = db;

    private sealed class OrgRow
    {
        public string? Name { get; set; }
        public string? Address { get; set; }
        public string? LogoUrl { get; set; }
    }

    private static string? First(params string?[] xs) => xs.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim();

    public static async Task<OutpatientPrintHeader> HeaderAsync(IDbConnection conn, int tenantId, int? branchId)
    {
        var tenant = await conn.QueryFirstOrDefaultAsync<OrgRow>(
            "SELECT name AS Name, address AS Address, logo_url AS LogoUrl FROM diab_his_sys_tenants WHERE id = @tenantId",
            new { tenantId }) ?? new OrgRow();
        var branch = branchId is null ? new OrgRow() : await conn.QueryFirstOrDefaultAsync<OrgRow>(
            @"SELECT name AS Name, address AS Address, logo_url AS LogoUrl FROM diab_his_sys_branches
              WHERE id = @branchId AND tenant_id = @tenantId AND deleted_at IS NULL", new { branchId, tenantId }) ?? new OrgRow();
        return new OutpatientPrintHeader(OutpatientPrintRules.Line1, First(branch.Name, tenant.Name) ?? "Phòng khám",
            OutpatientPrintRules.Line3, First(branch.Address, tenant.Address), First(branch.LogoUrl, tenant.LogoUrl));
    }

    /// <summary>So nha/duong + ten phuong/quan/tinh (ho so cu luu ten thay vi ma thi in nguyen gia tri).</summary>
    public static async Task<string?> AddressAsync(IDbConnection conn, Patient p)
    {
        var units = new List<string>();
        try
        {
            foreach (var (table, code) in new[] {
                ("diab_his_cat_wards", p.WardCode), ("diab_his_cat_districts", p.DistrictCode), ("diab_his_cat_provinces", p.ProvinceCode) })
            {
                if (string.IsNullOrWhiteSpace(code)) continue;
                var n = await conn.QueryFirstOrDefaultAsync<string?>($"SELECT name_with_type FROM {table} WHERE code = @code", new { code });
                if (!string.IsNullOrWhiteSpace(n)) units.Add(n!);
                else if (code.Any(char.IsLetter)) units.Add(code.Trim());
            }
        }
        catch (Exception) { /* danh muc chua co tren moi truong cu -> chi in phan so nha */ }
        return OutpatientPrintRules.AddressLine(p.Street, units);
    }

    public async Task<DiabPrintPatient?> PatientAsync(IDbConnection conn, string patientId, int tenantId, CancellationToken ct)
    {
        var p = await _db.Patients.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id.ToString() == patientId && x.TenantId == tenantId, ct);
        if (p is null) return null;
        return new DiabPrintPatient(p.Code, p.FullName.Trim(), p.Gender?.Trim().ToUpperInvariant(), p.DateOfBirth, p.DobYearOnly,
            p.Ethnicity, OutpatientPrintRules.Nationality(p.Nationality), p.Occupation,
            First(OutpatientPrintRules.Phone(p.Phone)), First(p.Email), await AddressAsync(conn, p));
    }

    /// <summary>Chan doan tren benh an (ra vien &gt; ban dau), khong co thi lay chan doan cua luot kham.</summary>
    public async Task<string?> DiagnosisAsync(string encounterId, int tenantId, CancellationToken ct)
    {
        var json = await _db.EmrContents.IgnoreQueryFilters()
            .Where(e => e.EncounterId == encounterId && e.TenantId == tenantId && e.DeletedAt == null)
            .Select(e => e.StructuredValuesJson).FirstOrDefaultAsync(ct);
        var lines = new List<OutpatientIcdLine>();
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                string? V(string k) => doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(k, out var e)
                    && e.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(e.GetString()) ? e.GetString()!.Trim() : null;
                IEnumerable<OutpatientIcdLine> Lines(string? t) => t is null ? Array.Empty<OutpatientIcdLine>()
                    : t.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => new OutpatientIcdLine(x, null));
                if (V(Bv01Fields.DischargeName) is { } main) lines.Add(new OutpatientIcdLine(main, V(Bv01Fields.DischargeIcd)));
                lines.AddRange(Lines(V(Bv01Fields.DischargeSecondary)));
                if (lines.Count == 0) lines.AddRange(Lines(V("chan_doan_ban_dau")));
            }
            catch (JsonException) { /* gia tri cu khong phai JSON: dung chan doan luot kham */ }
        }
        if (lines.Count == 0)
        {
            var dx = await _db.EncounterDiagnoses.IgnoreQueryFilters()
                .Where(d => d.EncounterId == encounterId && d.TenantId == tenantId && d.DeletedAt == null)
                .OrderBy(d => d.CreatedAt).ToListAsync(ct);
            lines.AddRange(dx.OrderBy(d => d.Type == DiagnosisType.Primary ? 0 : 1).Select(d => new OutpatientIcdLine(d.Name, d.Icd10Code)));
        }
        return DiabPrintRules.JoinDiagnoses(lines);
    }

    /// <summary>Sinh hieu moi nhat cua tung chi so; huyet ap lay ca cap.</summary>
    public async Task<(string? Bp, string? Pulse, string? Temp, string? Weight)> VitalsAsync(string encounterId, int tenantId, CancellationToken ct)
    {
        var rows = await _db.VitalSigns.IgnoreQueryFilters()
            .Where(v => v.EncounterId == encounterId && v.TenantId == tenantId && v.DeletedAt == null)
            .OrderByDescending(v => v.RecordedAt).ThenByDescending(v => v.RecordSequence).ToListAsync(ct);
        var bp = rows.FirstOrDefault(v => v.BpSystolic is not null && v.BpDiastolic is not null);
        return (bp is null ? null : $"{bp.BpSystolic}/{bp.BpDiastolic}",
            rows.Select(v => v.HeartRateBpm).FirstOrDefault(x => x is not null)?.ToString(),
            First(OutpatientPrintRules.Num(rows.Select(v => v.TemperatureC).FirstOrDefault(x => x is not null))),
            First(OutpatientPrintRules.Num(rows.Select(v => v.WeightKg).FirstOrDefault(x => x is not null))));
    }

    private sealed class RxHead
    {
        public string PatientId { get; set; } = "";
        public string? EncounterId { get; set; }
        public int? BranchId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? SignedAt { get; set; }
        public string? Note { get; set; }
        public string? AllergyNote { get; set; }
        public string? DiagnosisCode { get; set; }
        public string? DoctorName { get; set; }
        public string? No { get; set; }
    }

    private sealed class RxItem
    {
        public string? Name { get; set; }
        public string? Generic { get; set; }
        public string? Strength { get; set; }
        public string? Category { get; set; }
        public decimal Quantity { get; set; }
        public string? Unit { get; set; }
        public string? DoseUnit { get; set; }
        public int? Days { get; set; }
        public decimal? Morning { get; set; }
        public decimal? Noon { get; set; }
        public decimal? Afternoon { get; set; }
        public decimal? Evening { get; set; }
        public string? Usage { get; set; }
        public string? Note { get; set; }
    }

    private sealed class FuRow
    {
        public int Days { get; set; }
        public DateTime FollowUpDate { get; set; }
    }

    /// <summary>patientId khac null (portal): chi nap don cua dung benh nhan do.</summary>
    public async Task<DiabRxPrint?> PrescriptionAsync(IDbConnection conn, string id, int tenantId, string? patientId, CancellationToken ct)
    {
        var h = await conn.QueryFirstOrDefaultAsync<RxHead>(
            @"SELECT p.patient_id AS PatientId, p.encounter_id AS EncounterId, p.branch_id AS BranchId, p.created_at AS CreatedAt,
                     p.signed_at AS SignedAt, p.note AS Note, p.allergy_note AS AllergyNote, p.diagnosis_icd10 AS DiagnosisCode,
                     doc.full_name AS DoctorName, p.prescription_no AS No
              FROM diab_his_pha_prescriptions p
              LEFT JOIN diab_his_sec_users doc ON doc.id = p.doctor_id
              WHERE p.id = @id AND p.tenant_id = @tenantId AND p.deleted_at IS NULL AND (@patientId IS NULL OR p.patient_id = @patientId)",
            new { id, tenantId, patientId });
        if (h is null) return null;
        var patient = await PatientAsync(conn, h.PatientId, tenantId, ct);
        if (patient is null) return null;

        var items = await conn.QueryAsync<RxItem>(
            @"SELECT COALESCE(d.name, i.drug_name) AS Name, d.generic_name AS Generic, COALESCE(d.strength, i.drug_strength) AS Strength,
                     d.drug_category AS Category, i.quantity AS Quantity, COALESCE(d.unit, i.unit) AS Unit, i.dose_unit AS DoseUnit,
                     i.duration_days AS Days, i.morning_dose AS Morning, i.noon_dose AS Noon, i.afternoon_dose AS Afternoon,
                     i.evening_dose AS Evening, i.cach_dung AS `Usage`, i.note AS Note
              FROM diab_his_pha_prescription_items i
              LEFT JOIN diab_his_pha_drugs d ON d.id = i.drug_id
              WHERE i.prescription_id = @id AND i.tenant_id = @tenantId AND i.deleted_at IS NULL
              ORDER BY i.sort_order, i.created_at", new { id, tenantId });
        var allergies = await conn.QueryAsync<string?>(
            "SELECT allergen FROM diab_his_pat_allergies WHERE patient_id = @pid AND tenant_id = @tenantId AND deleted_at IS NULL ORDER BY created_at",
            new { pid = h.PatientId, tenantId });

        (string? Bp, string? Pulse, string? Temp, string? Weight) v = default;
        string? diagnosis = null;
        DiabRxFollowUp? followUp = null;
        if (h.EncounterId is { Length: > 0 } enc)
        {
            v = await VitalsAsync(enc, tenantId, ct);
            diagnosis = await DiagnosisAsync(enc, tenantId, ct);
            var f = await conn.QueryFirstOrDefaultAsync<FuRow>(
                @"SELECT days AS Days, follow_up_date AS FollowUpDate FROM diab_his_enc_follow_ups
                  WHERE encounter_id = @enc AND tenant_id = @tenantId AND is_enabled = 1 AND deleted_at IS NULL", new { enc, tenantId });
            if (f is not null) followUp = new DiabRxFollowUp(f.Days, DateOnly.FromDateTime(f.FollowUpDate));
        }

        var lines = items.Select(i =>
        {
            decimal D(decimal? x) => x ?? 0;
            var has = D(i.Morning) + D(i.Noon) + D(i.Afternoon) + D(i.Evening) > 0;
            return new DiabRxLine(i.Name ?? "", i.Generic, i.Strength, i.Quantity, i.Unit, First(i.DoseUnit, i.Unit), i.Days,
                D(i.Morning), D(i.Noon), D(i.Afternoon), D(i.Evening), DiabPrintRules.JoinDistinct(new[] { i.Usage, i.Note }),
                DiabPrintRules.IsSupply(i.Category, has));
        }).ToList();

        var advice = Regex.Replace(h.Note ?? "", @"\s*\[HUY:[^\]]*\]", "").Trim();
        return new DiabRxPrint(await HeaderAsync(conn, tenantId, h.BranchId), patient,
            OutpatientPrintRules.ToVietnamTime(h.CreatedAt), v.Bp, v.Pulse, v.Temp, v.Weight,
            diagnosis ?? First(h.DiagnosisCode), DiabPrintRules.JoinDistinct(allergies.Append(h.AllergyNote)), lines,
            followUp, advice.Length == 0 ? null : advice, OutpatientPrintRules.DoctorTitle(h.DoctorName), First(h.No));
    }
}
