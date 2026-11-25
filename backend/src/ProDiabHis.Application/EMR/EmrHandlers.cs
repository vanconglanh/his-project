using System.Text;
using System.Text.Json;
using Dapper;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ProDiabHis.Application.Auth;
using ProDiabHis.Application.Common;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.EMR;

// ────────────────────────────────────────────────
// Get EMR
// ────────────────────────────────────────────────
public class GetEmrQueryHandler : IRequestHandler<GetEmrQuery, Result<EmrContentResponse?>>
{
    private readonly IApplicationDbContext _db;

    public GetEmrQueryHandler(IApplicationDbContext db) => _db = db;

    public async Task<Result<EmrContentResponse?>> Handle(GetEmrQuery q, CancellationToken ct)
    {
        var encIdStr = q.EncounterId.ToString();
        var emr = await _db.EmrContents
            .FirstOrDefaultAsync(e => e.EncounterId == encIdStr, ct);

        if (emr is null) return Result<EmrContentResponse?>.Success(null);

        var sig = await _db.EmrSignatures
            .FirstOrDefaultAsync(s => s.EmrId == emr.Id.ToString(), ct);

        string? signerName = null;
        if (emr.SignedBy is not null)
        {
            var signer = await _db.Users.IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id.ToString() == emr.SignedBy, ct);
            signerName = signer?.FullName;
        }

        // §5.8.2 — schema snapshot cua ban ghi lay tu phien ban moi nhat; FE render theo cot nay.
        var emrIdStr = emr.Id.ToString();
        var latestVersion = await _db.EmrVersions
            .Where(v => v.EmrId == emrIdStr)
            .OrderByDescending(v => v.Version)
            .FirstOrDefaultAsync(ct);

        return Result<EmrContentResponse?>.Success(
            MapEmrEntity(emr, sig, signerName, latestVersion?.SchemaSnapshotJson));
    }

    internal static EmrContentResponse MapEmrEntity(EmrContent e, EmrSignature? sig, string? signerName,
        string? schemaSnapshotJson = null)
    {
        SignatureCertDto? cert = sig is null ? null
            : new SignatureCertDto(sig.CertificateSerial, sig.CertificateSubject, sig.SignatureAlgorithm);

        var contentObj = TryParseJson(e.ContentJson) ?? (object)e.ContentJson;

        return new EmrContentResponse(
            e.Id,
            Guid.TryParse(e.EncounterId, out var eid) ? eid : Guid.Empty,
            contentObj,
            e.ContentHtml,
            Guid.TryParse(e.TemplateId, out var tid) ? tid : (Guid?)null,
            e.SignedAt,
            Guid.TryParse(e.SignedBy, out var sbid) ? sbid : (Guid?)null,
            signerName,
            cert,
            e.Version,
            e.UpdatedAt,
            e.UpdatedBy,
            StructuredValues: TryParseJson(e.StructuredValuesJson),
            SchemaSnapshot: TryParseJson(schemaSnapshotJson));
    }

    private static object? TryParseJson(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize<object>(json); } catch { return null; }
    }
}

// ────────────────────────────────────────────────
// Save Draft
// ────────────────────────────────────────────────
public class SaveEmrDraftCommandHandler : IRequestHandler<SaveEmrDraftCommand, Result<EmrContentResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;

    private readonly IDapperConnectionFactory? _dapper;

    public SaveEmrDraftCommandHandler(IApplicationDbContext db, ITenantProvider tenant,
        ICurrentUser user, IAuditService audit, IDapperConnectionFactory? dapper = null)
    { _dapper = dapper; _db = db; _tenant = tenant; _user = user; _audit = audit; }

    public async Task<Result<EmrContentResponse>> Handle(SaveEmrDraftCommand cmd, CancellationToken ct)
    {
        var encIdStr = cmd.EncounterId.ToString();

        // Validate encounter exists
        var enc = await _db.Encounters.FirstOrDefaultAsync(e => e.Id.ToString() == encIdStr, ct);
        if (enc is null)
            return Result<EmrContentResponse>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");

        // BM-57: bac si chi duoc luu benh an cua chinh minh; admin luu duoc cua bat ky ai.
        var isAdmin = _user.Roles.Any(r => r.Contains("admin", StringComparison.OrdinalIgnoreCase)
                                        || r.Contains("Quản trị", StringComparison.Ordinal));
        if (!isAdmin
            && !string.IsNullOrEmpty(enc.DoctorId)
            && _user.UserId.HasValue
            && !string.Equals(enc.DoctorId, _user.UserId.Value.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            return Result<EmrContentResponse>.Failure("FORBIDDEN",
                "Bạn không có quyền chỉnh sửa bệnh án của bác sĩ khác");
        }

        // Check existing EMR
        var existing = await _db.EmrContents
            .FirstOrDefaultAsync(e => e.EncounterId == encIdStr, ct);

        if (existing is not null && existing.SignedAt is not null)
            return Result<EmrContentResponse>.Failure("EMR_ALREADY_SIGNED", "Bệnh án đã được ký số, không thể chỉnh sửa");

        var contentJsonStr = JsonSerializer.Serialize(cmd.Request.ContentJson);
        // §5.8.1 (QD4) — gia tri form: giu nguyen chuoi JSON da serialize de hash ky so on dinh (§5.8.3 muc 2).
        var structuredValuesStr = cmd.Request.StructuredValues is null
            ? null
            : JsonSerializer.Serialize(cmd.Request.StructuredValues);

        if (structuredValuesStr is not null && !isAdmin)
            structuredValuesStr = Bv01Fields.KeepTreatmentDates(structuredValuesStr, existing?.StructuredValuesJson);

        if (structuredValuesStr is not null)
        {
            using var valuesDoc = JsonDocument.Parse(structuredValuesStr);
            if (Bv01Fields.Validate(valuesDoc.RootElement) is { } invalid)
                return Result<EmrContentResponse>.Failure("EMR_FIELD_INVALID", invalid);
            var icd = Bv01Fields.Text(valuesDoc.RootElement, Bv01Fields.DischargeIcd);
            if (icd is not null && _dapper is not null)
            {
                using var conn = (System.Data.IDbConnection)_dapper.CreateConnection();
                if (await conn.ExecuteScalarAsync<int>(
                        "SELECT (SELECT COUNT(*) FROM diab_his_dict_icd10 WHERE code = @icd) + (SELECT COUNT(*) FROM diab_his_ref_icd10 WHERE code = @icd)",
                        new { icd }) == 0)
                    return Result<EmrContentResponse>.Failure("ICD10_NOT_FOUND", "Mã ICD chính khi ra viện không có trong bảng mã ICD-10");
            }
        }

        int newVersion;
        EmrContent emrEntity;

        if (existing is null)
        {
            newVersion = 1;
            emrEntity = new EmrContent
            {
                TenantId             = _tenant.TenantId,
                EncounterId          = encIdStr,
                ContentJson          = contentJsonStr,
                ContentHtml          = cmd.Request.ContentHtml,
                TemplateId           = cmd.Request.TemplateId?.ToString(),
                StructuredValuesJson = structuredValuesStr,
                Version              = 1,
                CreatedBy            = _user.UserId,
            };
            _db.EmrContents.Add(emrEntity);
        }
        else
        {
            newVersion = existing.Version + 1;
            existing.ContentJson = contentJsonStr;
            existing.ContentHtml = cmd.Request.ContentHtml;
            if (cmd.Request.TemplateId.HasValue)
                existing.TemplateId = cmd.Request.TemplateId.Value.ToString();
            if (cmd.Request.StructuredValues is not null)
                existing.StructuredValuesJson = structuredValuesStr;
            existing.Version  = newVersion;
            existing.UpdatedBy = _user.UserId;
            emrEntity = existing;
        }

        await _db.SaveChangesAsync(ct);

        // §5.8.2 (QD5) — CHUP structured_json cua template dang chon vao schema_snapshot_json NGAY khi tao
        // version (khong doi ky). Render benh an LUON theo snapshot nay, khong doc lai template hien tai.
        var effectiveTemplateId = emrEntity.TemplateId;
        string? schemaSnapshotStr = null;
        if (!string.IsNullOrEmpty(effectiveTemplateId) && Guid.TryParse(effectiveTemplateId, out var tplGuid))
        {
            var tpl = await _db.EmrTemplates.FirstOrDefaultAsync(t => t.Id == tplGuid, ct);
            schemaSnapshotStr = tpl?.StructuredJson;
        }

        // Snapshot version — chup content + gia tri form + schema tai thoi diem nay
        var versionEntry = new EmrVersion
        {
            Id                   = Guid.NewGuid(),
            EmrId                = emrEntity.Id.ToString(),
            TenantId             = _tenant.TenantId,
            Version              = newVersion,
            ContentJson          = contentJsonStr,
            TemplateId           = effectiveTemplateId,
            StructuredValuesJson = emrEntity.StructuredValuesJson,
            SchemaSnapshotJson   = schemaSnapshotStr,
            BytesSize            = Encoding.UTF8.GetByteCount(contentJsonStr),
            SavedAt              = DateTime.UtcNow,
            SavedBy              = _user.UserId?.ToString(),
            IsSigned             = false,
        };
        _db.EmrVersions.Add(versionEntry);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync("SAVE_DRAFT", "EMR", emrEntity.Id.ToString(), new { version = newVersion }, ct);

        return Result<EmrContentResponse>.Success(
            GetEmrQueryHandler.MapEmrEntity(emrEntity, null, null, schemaSnapshotStr));
    }
}

// ────────────────────────────────────────────────
// Sign
// ────────────────────────────────────────────────
public class SignEmrCommandHandler : IRequestHandler<SignEmrCommand, Result<EmrContentResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;
    private readonly IEmrSignatureVerifier _verifier;
    private readonly IDapperConnectionFactory? _dapper;

    public SignEmrCommandHandler(IApplicationDbContext db, ITenantProvider tenant,
        ICurrentUser user, IAuditService audit, IEmrSignatureVerifier verifier, IDapperConnectionFactory? dapper = null)
    { _db = db; _tenant = tenant; _user = user; _audit = audit; _verifier = verifier; _dapper = dapper; }

    public async Task<Result<EmrContentResponse>> Handle(SignEmrCommand cmd, CancellationToken ct)
    {
        var encIdStr = cmd.EncounterId.ToString();
        var emr = await _db.EmrContents.FirstOrDefaultAsync(e => e.EncounterId == encIdStr, ct);
        if (emr is null)
            return Result<EmrContentResponse>.Failure("EMR_NOT_FOUND", "Chưa có bệnh án để ký");
        if (emr.SignedAt is not null)
            return Result<EmrContentResponse>.Failure("EMR_ALREADY_SIGNED", "Bệnh án đã được ký số");

        // §5.8.2/§5.8.3 — lay phien ban moi nhat de dung dung content/gia tri/schema da chup.
        var latestVersion = await _db.EmrVersions
            .Where(v => v.EmrId == emr.Id.ToString())
            .OrderByDescending(v => v.Version)
            .FirstOrDefaultAsync(ct);

        var sigBytes = Convert.FromBase64String(cmd.Request.SignatureData);

        // §5.8.3 — hash payload gop 3 phan (v2) cho ban ghi moi; ban ghi cu (ca 2 cot NULL) tu roi ve v1.
        // LUON hash dung chuoi JSON DA LUU (khong serialize lai). Uu tien lay tu version snapshot;
        // fallback ve EmrContent neu chua co version (bao toan luong cu).
        var contentJson         = latestVersion?.ContentJson ?? emr.ContentJson;
        var structuredValues    = latestVersion?.StructuredValuesJson ?? emr.StructuredValuesJson;
        var schemaSnapshot      = latestVersion?.SchemaSnapshotJson;

        // HIS-004: CHAN ky so khi con truong bat buoc (required) cua mau bieu trong - truoc day
        // FE chi validate luc bam "Luu" (BM-64), auto-save + nut "Ky so benh an" o header bo
        // qua validate -> benh an "Da ky so, khong the chinh sua" du "Qua trinh benh ly" trong.
        var schemaForCheck = schemaSnapshot;
        if (string.IsNullOrWhiteSpace(schemaForCheck) && !string.IsNullOrEmpty(emr.TemplateId)
            && Guid.TryParse(emr.TemplateId, out var tplGuid))
        {
            schemaForCheck = await _db.EmrTemplates.Where(t => t.Id == tplGuid)
                .Select(t => t.StructuredJson).FirstOrDefaultAsync(ct);
        }
        var missingRequired = EmrRequiredFields.FindMissing(schemaForCheck, structuredValues);
        // Mau Benh an ngoai tru: chan doan chinh (kem ICD) bat buoc; chua chon o bieu mau thi lay chan doan chinh cua luot kham (nhu ban in)
        if (Bv01Fields.IsPrintable(emr.TemplateId) && Bv01Fields.DischargeMain(structuredValues) is null
            && !await _db.EncounterDiagnoses.AnyAsync(d => d.EncounterId == encIdStr && d.Type == DiagnosisType.Primary, ct))
            missingRequired.Add("Chẩn đoán chính (kèm mã ICD)");
        if (missingRequired.Count > 0)
            return Result<EmrContentResponse>.Failure("EMR_REQUIRED_FIELDS_MISSING",
                $"Chưa thể ký số bệnh án: còn trường bắt buộc chưa nhập ({string.Join(", ", missingRequired)})");

        var contentBytes = EmrSignPayload.Build(contentJson, structuredValues, schemaSnapshot);

        var verifyResult = await _verifier.VerifyAsync(contentBytes, sigBytes, ct);

        if (!verifyResult.IsValid)
            return Result<EmrContentResponse>.Failure("EMR_SIGNATURE_INVALID",
                verifyResult.ErrorMessage ?? "Chữ ký số không hợp lệ");

        var now    = DateTime.UtcNow;
        var userId = _user.UserId?.ToString() ?? string.Empty;

        emr.SignedAt   = now;
        emr.SignedBy   = userId;
        emr.UpdatedBy  = _user.UserId;

        // Chot don thuoc (muc "Da xu tri") tai luc ky. Chi ghi vao EmrContent, KHONG sua version snapshot vi do la payload da ky.
        if (_dapper is not null && Bv01Fields.IsPrintable(emr.TemplateId))
        {
            using var conn = (System.Data.IDbConnection)_dapper.CreateConnection();
            emr.StructuredValuesJson = Bv01Fields.WithPrescriptionSnapshot(emr.StructuredValuesJson,
                await PrescribedTreatmentReader.ReadAsync(conn, encIdStr, emr.TenantId));
        }

        // Insert signature record
        var sigEntity = new EmrSignature
        {
            Id                 = Guid.NewGuid(),
            TenantId           = _tenant.TenantId,
            EmrId              = emr.Id.ToString(),
            EncounterId        = encIdStr,
            SignedAt           = now,
            SignedBy           = userId,
            CertificateSerial  = verifyResult.CertificateSerial,
            CertificateSubject = verifyResult.CertificateSubject,
            SignatureAlgorithm = cmd.Request.SignatureAlgorithm,
            SignatureData      = sigBytes,
            CreatedAt          = now,
        };
        _db.EmrSignatures.Add(sigEntity);

        // Update latest version snapshot as signed (dung lai latestVersion da lay o tren)
        if (latestVersion is not null)
            latestVersion.IsSigned = true;

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("SIGN", "EMR", emr.Id.ToString(), new { encounterId = cmd.EncounterId }, ct);

        string? signerName = null;
        if (_user.UserId.HasValue)
        {
            var signer = await _db.Users.IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id == _user.UserId.Value, ct);
            signerName = signer?.FullName;
        }

        return Result<EmrContentResponse>.Success(GetEmrQueryHandler.MapEmrEntity(emr, sigEntity, signerName));
    }
}

// ────────────────────────────────────────────────
// Unsign
// ────────────────────────────────────────────────
public class UnsignEmrCommandHandler : IRequestHandler<UnsignEmrCommand, Result<bool>>
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;

    public UnsignEmrCommandHandler(IApplicationDbContext db, ICurrentUser user, IAuditService audit)
    { _db = db; _user = user; _audit = audit; }

    public async Task<Result<bool>> Handle(UnsignEmrCommand cmd, CancellationToken ct)
    {
        var encIdStr = cmd.EncounterId.ToString();
        var emr = await _db.EmrContents.FirstOrDefaultAsync(e => e.EncounterId == encIdStr, ct);

        if (emr is null || emr.SignedAt is null)
            return Result<bool>.Failure("EMR_NOT_SIGNED", "Bệnh án chưa được ký số");

        if ((DateTime.UtcNow - emr.SignedAt.Value).TotalHours > 24)
            return Result<bool>.Failure("EMR_UNSIGN_TIMEOUT", "Chỉ được hủy ký trong vòng 24h sau khi ký");

        emr.SignedAt  = null;
        emr.SignedBy  = null;
        emr.UpdatedBy = _user.UserId;

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("UNSIGN", "EMR", emr.Id.ToString(),
            new { reason = cmd.Reason, encounterId = cmd.EncounterId }, ct);

        return Result<bool>.Success(true);
    }
}

/// <summary>Doc moi don thuoc da luu (tru don huy) cua luot kham thanh chu muc "Da xu tri".</summary>
internal static class PrescribedTreatmentReader
{
    public static async Task<string?> ReadAsync(System.Data.IDbConnection conn, string encounterId, int tenantId) =>
        OutpatientPrintRules.PrescribedTreatment(await conn.QueryAsync<PrescribedDrugLine>(
            @"SELECT COALESCE(d.name, i.drug_name) AS DrugName, COALESCE(d.strength, i.drug_strength) AS Strength,
                     COALESCE(NULLIF(i.dose_unit, ''), d.unit, i.unit) AS Unit, i.quantity AS Quantity,
                     i.dosage AS Dosage, i.frequency AS Frequency,
                     i.morning_dose AS MorningDose, i.noon_dose AS NoonDose, i.afternoon_dose AS AfternoonDose,
                     i.evening_dose AS EveningDose, i.cach_dung AS CachDung, i.note AS Note
              FROM diab_his_pha_prescription_items i
              JOIN diab_his_pha_prescriptions p ON p.id = i.prescription_id AND p.tenant_id = i.tenant_id
              LEFT JOIN diab_his_pha_drugs d ON d.id = i.drug_id
              WHERE p.encounter_id = @encounterId AND p.tenant_id = @tenantId AND p.deleted_at IS NULL AND i.deleted_at IS NULL
                AND p.status <> 'CANCELLED'
              ORDER BY p.created_at, p.id, i.sort_order, i.created_at, i.id",
            new { encounterId, tenantId }));
}

// ────────────────────────────────────────────────
// Export PDF
// ────────────────────────────────────────────────
public class ExportEmrPdfCommandHandler : IRequestHandler<ExportEmrPdfCommand, Result<byte[]>>
{
    private readonly IApplicationDbContext _db;
    private readonly IOutpatientRecordPdfExporter _exporter;
    private readonly IDapperConnectionFactory _dapper;

    public ExportEmrPdfCommandHandler(IApplicationDbContext db, IOutpatientRecordPdfExporter exporter, IDapperConnectionFactory dapper)
    { _db = db; _exporter = exporter; _dapper = dapper; }

    /// <summary>
    /// Ban in Benh an ngoai tru DiaB (MS 15/BV-01) dot 1. Chi dung du lieu HIS dang co; o chua tach
    /// (benh su, tien su gia dinh, kham bo phan...) de trong dong ke cham, se tach o dot 2.
    /// </summary>
    public async Task<Result<byte[]>> Handle(ExportEmrPdfCommand cmd, CancellationToken ct)
    {
        var encIdStr = cmd.EncounterId.ToString();
        var encounter = await _db.Encounters.FirstOrDefaultAsync(e => e.Id.ToString() == encIdStr, ct);
        if (encounter is null)
            return Result<byte[]>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");

        var patient = await _db.Patients
            .FirstOrDefaultAsync(p => p.Id.ToString() == encounter.PatientId && p.TenantId == encounter.TenantId, ct);
        if (patient is null)
            return Result<byte[]>.Failure("PATIENT_NOT_FOUND", "Không tìm thấy bệnh nhân của lượt khám");

        // Chi benh an da luu bang mau "Benh an ngoai tru (TT32)" moi in duoc BV-01
        var emr = await _db.EmrContents.FirstOrDefaultAsync(e => e.EncounterId == encIdStr, ct);
        if (!Bv01Fields.IsPrintable(emr?.TemplateId))
            return Result<byte[]>.Failure(Bv01Fields.TemplateNotPrintable,
                "Chỉ in được bệnh án đã lưu bằng mẫu Bệnh án ngoại trú (TT32).");
        var preview = cmd.Preview && emr!.SignedAt is null;
        if (emr!.SignedAt is null && !preview)
            return Result<byte[]>.Failure(Bv01Fields.NotSigned, "Bệnh án chưa ký số. Ký số bệnh án xong mới in được.");

        // Chan in khi thieu truong bat buoc — neu ro tung truong
        var missing = OutpatientPrintRules.MissingRequiredFields(patient.FullName, patient.DateOfBirth, patient.Phone, patient.Gender);
        if (missing.Count > 0)
            return Result<byte[]>.Failure(OutpatientPrintRules.MissingFieldsCode,
                "Chưa đủ thông tin bắt buộc để in bệnh án. Vui lòng bổ sung: " + string.Join(", ", missing) + ".",
                new { missing_fields = missing, patient_id = patient.Id });

        string? doctorName = null;
        if (encounter.DoctorId is not null)
            doctorName = (await _db.Users.IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id.ToString() == encounter.DoctorId, ct))?.FullName;
        if (doctorName is null && emr?.SignedBy is not null)
            doctorName = (await _db.Users.IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id.ToString() == emr.SignedBy, ct))?.FullName;

        // Header theo chi nhanh, fallback tenant
        using var conn = (System.Data.IDbConnection)_dapper.CreateConnection();
        var tenant = await conn.QueryFirstOrDefaultAsync<OrgRow>(
            "SELECT name AS Name, address AS Address, logo_url AS LogoUrl FROM diab_his_sys_tenants WHERE id = @tenantId",
            new { tenantId = encounter.TenantId }) ?? new OrgRow();
        var branch = new OrgRow();
        if (encounter.BranchId is not null)
            branch = await conn.QueryFirstOrDefaultAsync<OrgRow>(
                @"SELECT name AS Name, address AS Address, logo_url AS LogoUrl FROM diab_his_sys_branches
                  WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
                new { id = encounter.BranchId, tenantId = encounter.TenantId }) ?? new OrgRow();
        var header = new OutpatientPrintHeader(
            OutpatientPrintRules.Line1,
            FirstNonEmpty(branch.Name, tenant.Name) ?? "Phòng khám",
            OutpatientPrintRules.Line3,
            FirstNonEmpty(branch.Address, tenant.Address),
            FirstNonEmpty(branch.LogoUrl, tenant.LogoUrl));

        // Dia chi: so nha/duong + ten phuong/quan/tinh (in nhu nguoi benh nhap, khong chuan hoa)
        var units = new List<string>();
        try
        {
            foreach (var (table, code) in new[] {
                ("diab_his_cat_wards", patient.WardCode),
                ("diab_his_cat_districts", patient.DistrictCode),
                ("diab_his_cat_provinces", patient.ProvinceCode) })
            {
                if (string.IsNullOrWhiteSpace(code)) continue;
                var n = await conn.QueryFirstOrDefaultAsync<string?>(
                    $"SELECT name_with_type FROM {table} WHERE code = @code", new { code });
                // Ho so cu luu TEN thay vi ma -> in nguyen gia tri; ma so khong co trong danh muc thi bo qua
                if (!string.IsNullOrWhiteSpace(n)) units.Add(n!);
                else if (code.Any(char.IsLetter)) units.Add(code.Trim());
            }
        }
        catch (Exception) { /* danh muc chua co tren moi truong cu -> chi in phan so nha */ }

        // Noi gioi thieu: theo nhom khai o danh muc nguon khach (ban ghi de cua tenant thang ban he thong); khong khai -> Tu den
        var sourceExtra = string.IsNullOrEmpty(patient.CustomerSource) ? null : await conn.QueryFirstOrDefaultAsync<string?>(
            @"SELECT extra FROM diab_his_sys_code_detail
              WHERE code_master_id = 'CUSTOMER_SOURCE' AND code = @code AND (tenant_id IS NULL OR tenant_id = @tenantId)
              ORDER BY (tenant_id IS NULL) LIMIT 1",
            new { code = patient.CustomerSource, tenantId = encounter.TenantId });

        var relative = await _db.EmergencyContacts
            .Where(c => c.PatientId == encounter.PatientId && c.TenantId == encounter.TenantId && c.DeletedAt == null)
            .OrderBy(c => c.CreatedAt).FirstOrDefaultAsync(ct);

        // Form benh nhan (BM-89) luu nguoi lien he o bang guardians
        var guardian = relative is not null ? null : await _db.PatientGuardians
            .Where(g => g.PatientId == patient.Id && g.TenantId == encounter.TenantId && g.DeletedAt == null)
            .OrderBy(g => g.CreatedAt).FirstOrDefaultAsync(ct);
        var relName = relative?.FullName ?? guardian?.FullName;
        var relRole = OutpatientPrintRules.Relationship(relative?.Relationship ?? guardian?.Relationship);

        var diagnoses = await _db.EncounterDiagnoses
            .Where(d => d.EncounterId == encIdStr && d.TenantId == encounter.TenantId && d.DeletedAt == null)
            .OrderBy(d => d.CreatedAt).ToListAsync(ct);
        var primary = diagnoses.FirstOrDefault(d => d.Type == DiagnosisType.Primary) ?? diagnoses.FirstOrDefault();
        var secondary = diagnoses.Where(d => d != primary)
            .Select(d => new OutpatientIcdLine(d.Name, d.Icd10Code)).ToList();

        // Cung quy tac man kham (HIS-003): moi chi so lay gia tri moi nhat khac trong; huyet ap lay ca cap
        var vitalRows = await _db.VitalSigns
            .Where(v => v.EncounterId == encIdStr && v.DeletedAt == null)
            .OrderByDescending(v => v.RecordedAt).ThenByDescending(v => v.RecordSequence)
            .ToListAsync(ct);
        var bpRow = vitalRows.FirstOrDefault(v => v.BpSystolic is not null && v.BpDiastolic is not null);
        EmrVitalsDto? vitals = vitalRows.Count == 0 ? null : new EmrVitalsDto(
            vitalRows.Select(v => v.TemperatureC).FirstOrDefault(x => x is not null),
            vitalRows.Select(v => v.HeartRateBpm).FirstOrDefault(x => x is not null),
            vitalRows.Select(v => v.RespiratoryRate).FirstOrDefault(x => x is not null),
            bpRow?.BpSystolic, bpRow?.BpDiastolic,
            vitalRows.Select(v => v.Spo2Percent).FirstOrDefault(x => x is not null),
            vitalRows.Select(v => v.WeightKg).FirstOrDefault(x => x is not null),
            vitalRows.Select(v => v.HeightCm).FirstOrDefault(x => x is not null),
            vitalRows.Select(v => v.GlucoseMgDl).FirstOrDefault(x => x is not null),
            vitalRows.Select(v => v.WaistCm).FirstOrDefault(x => x is not null));

        // Ho so, phim, anh: khong nhap tren man hinh, dem tu ket qua CLS; benh an cu da go so to thi giu so da go
        var autoSheets = new Dictionary<string, string?>();
        var labCount = await _db.LabResults.Where(r => r.EncounterId == encIdStr && r.TenantId == encounter.TenantId && r.DeletedAt == null)
            .Select(r => r.LabOrderId).Distinct().CountAsync(ct);
        if (labCount > 0) autoSheets["so_to_xet_nghiem"] = labCount.ToString();
        foreach (var rad in await conn.QueryAsync<RadSheetRow>(RadSheetSql, new { encIdStr, tenantId = encounter.TenantId }))
        {
            var key = OutpatientPrintRules.SheetKey(rad.Modality);
            var had = autoSheets.TryGetValue(key, out var n0) && long.TryParse(n0, out var h) ? h : 0;
            autoSheets[key] = (had + rad.Total).ToString();
        }

        // Form EMR co cau truc (o gop hien co)
        var sv = ParseValues(emr?.StructuredValuesJson);
        string? V(params string[] keys) => keys.Select(k => sv.TryGetValue(k, out var x) ? x : null)
            .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

        var cls = new List<string>();
        if (V("tom_tat_kqcls", "can_lam_sang") is { } clsText) cls.Add(clsText);
        foreach (var (key, label, unit) in new[] {
            ("hba1c", "HbA1c", "%"), ("duong_huyet", "Đường huyết", "mmol/L"),
            ("egfr", "eGFR", "mL/ph/1,73 m²"), ("acr", "ACR", "mg/g") })
        {
            if (V(key) is { } x) cls.Add($"{label} {x.Replace('.', ',')} {unit}");
        }
        var clsSummary = cls.Count == 0 ? null : string.Join(" · ", cls);

        // Muc 5 "Da xu tri": lay tu moi don thuoc da ky cua luot kham (tru nhap, huy).
        // Chu bac si da go truoc day o o nay van in ben duoi; ghi chu tu do cu (content_html) khong in nua.
        // Da chot luc ky thi in dung ban chot; benh an ky truoc khi co ban chot thi lay don hien tai.
        var prescribed = Bv01Fields.PrescriptionSnapshot(emr?.StructuredValuesJson)
            ?? await PrescribedTreatmentReader.ReadAsync(conn, encIdStr, encounter.TenantId);
        var treatment = string.Join("\n", new[] { prescribed, V("da_xu_ly", "huong_xu_tri", "muc_tieu_dieu_tri") }
            .Where(x => !string.IsNullOrWhiteSpace(x)));

        var arrivedLocal = OutpatientPrintRules.ToVietnamTime(encounter.StartedAt ?? encounter.CreatedAt);
        DateOnly? finishedLocal = encounter.FinishedAt is { } f
            ? DateOnly.FromDateTime(OutpatientPrintRules.ToVietnamTime(f)) : null;

        // Chan doan ra vien: o rieng (ma tu bang ICD) > o text mau TT32 > chan doan luot kham
        var dischargeIcd = V(Bv01Fields.DischargeIcd);
        var dischargeName = V(Bv01Fields.DischargeName, "benh_chinh") ?? primary?.Name;
        var dischargePrimary = dischargeName is null && dischargeIcd is null ? null
            : new OutpatientIcdLine(dischargeName ?? "", dischargeIcd ?? primary?.Icd10Code);
        var dischargeSecondaryText = V(Bv01Fields.DischargeSecondary, "benh_kem_theo");
        if (dischargeSecondaryText is not null)
            secondary = OutpatientPrintRules.DiagnosisLines(dischargeSecondaryText).Select(t => new OutpatientIcdLine(t, null)).ToList();

        DateOnly? Day(string key) => DateOnly.TryParseExact(V(key), "yyyy-MM-dd", out var d) ? d : null;

        var ctx = new OutpatientRecordPdfContext(
            Header: header,
            PatientCode: patient.Code,
            PatientName: patient.FullName.Trim(),
            Gender: patient.Gender!.Trim().ToUpperInvariant(),
            DateOfBirth: patient.DateOfBirth!.Value,
            PrintDate: DateOnly.FromDateTime(arrivedLocal),
            Ethnicity: patient.Ethnicity,
            Nationality: OutpatientPrintRules.Nationality(patient.Nationality),
            Occupation: patient.Occupation,
            Phone: OutpatientPrintRules.Phone(patient.Phone),
            Email: patient.Email,
            Address: OutpatientPrintRules.AddressLine(patient.Street, units),
            RelativeName: relName is null ? null : relRole is null ? relName : $"{relName} ({relRole})",
            RelativePhone: relName is null ? null : OutpatientPrintRules.Phone(relative?.Phone ?? guardian?.Phone),
            ArrivedAtLocal: arrivedLocal,
            ReferredByMedical: OutpatientPrintRules.IsMedicalReferral(sourceExtra),
            ReferralDiagnosis: V(Bv01Fields.ReferralDiagnosis),
            ReasonForVisit: FirstNonEmpty(encounter.ChiefComplaint, encounter.ReasonForVisit, V("ly_do_kham")),
            MedicalHistory: V("qua_trinh_benh_ly", "benh_su"),
            PersonalHistory: V("tien_su_ban_than", "tien_su", "tien_su_dtd"),
            FamilyHistory: V("tien_su_gia_dinh"),
            GeneralExam: V("kham_toan_than", "kham_lam_sang"),
            OrganExam: OutpatientPrintRules.OrganExam(V("kham_cac_bo_phan", "kham_bo_phan"), k => V(k)),
            ClsSummary: clsSummary,
            InitialDiagnosis: V("chan_doan_ban_dau", "chan_doan", "chan_doan_bien_chung"),
            Treatment: string.IsNullOrWhiteSpace(treatment) ? null : treatment,
            PrimaryDiagnosis: dischargePrimary,
            SecondaryDiagnoses: secondary,
            TreatmentFrom: Day(Bv01Fields.TreatmentFrom) ?? DateOnly.FromDateTime(arrivedLocal),
            TreatmentTo: Day(Bv01Fields.TreatmentTo) ?? finishedLocal,
            Vitals: vitals,
            SignedAtLocal: emr?.SignedAt is { } s ? OutpatientPrintRules.ToVietnamTime(s) : null,
            DoctorTitleName: OutpatientPrintRules.DoctorTitle(doctorName),
            DischargeCondition: V("tinh_trang_ra_vien"),
            FollowUpPlan: V("huong_dieu_tri_tiep_theo", "huong_dieu_tri_tiep", "hen_tai_kham"),
            DobYearOnly: patient.DobYearOnly,
            SummaryCourse: V("qt_benh_ly_dien_bien"),
            SummaryCls: V("tom_tat_kqxn_cls"),
            SummaryTreatment: V("phuong_phap_dieu_tri"),
            SheetCounts: Bv01Fields.SheetCounts.Select(x => V(x.Key) ?? autoSheets.GetValueOrDefault(x.Key)).ToList(),
            SheetOtherName: V("so_to_khac_ten"),
            Preview: preview);

        var pdfBytes = await _exporter.ExportAsync(ctx, ct);
        return Result<byte[]>.Success(pdfBytes);
    }

    private const string RadSheetSql =
        @"SELECT ro.modality AS Modality, COUNT(*) AS Total FROM diab_his_rad_results rr
          JOIN diab_his_cli_rad_orders ro ON ro.id = rr.order_id AND ro.tenant_id = rr.tenant_id
          WHERE ro.encounter_id = @encIdStr AND rr.tenant_id = @tenantId AND rr.deleted_at IS NULL
          GROUP BY ro.modality";

    private sealed class RadSheetRow
    {
        public string? Modality { get; set; }
        public long Total { get; set; }
    }

    private sealed class OrgRow
    {
        public string? Name { get; set; }
        public string? Address { get; set; }
        public string? LogoUrl { get; set; }
    }

    private static string? FirstNonEmpty(params string?[] xs) => xs.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim();

    private static Dictionary<string, string> ParseValues(string? json)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json)) return d;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return d;
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                var v = p.Value.ValueKind switch
                {
                    JsonValueKind.String => p.Value.GetString(),
                    JsonValueKind.Number => p.Value.GetRawText(),
                    JsonValueKind.True => "Có",
                    JsonValueKind.Array => string.Join(", ", p.Value.EnumerateArray()
                        .Select(e => e.ValueKind == JsonValueKind.String ? e.GetString() : e.GetRawText())),
                    _ => null
                };
                if (!string.IsNullOrWhiteSpace(v)) d[p.Name] = v!.Trim();
            }
        }
        catch (JsonException) { }
        return d;
    }
}

// ────────────────────────────────────────────────
// List Versions
// ────────────────────────────────────────────────
public class GetEmrVersionsQueryHandler : IRequestHandler<GetEmrVersionsQuery, Result<IReadOnlyList<EmrVersionMetaDto>>>
{
    private readonly IApplicationDbContext _db;

    public GetEmrVersionsQueryHandler(IApplicationDbContext db) => _db = db;

    public async Task<Result<IReadOnlyList<EmrVersionMetaDto>>> Handle(GetEmrVersionsQuery q, CancellationToken ct)
    {
        var encIdStr = q.EncounterId.ToString();
        var emr = await _db.EmrContents.FirstOrDefaultAsync(e => e.EncounterId == encIdStr, ct);
        if (emr is null)
            return Result<IReadOnlyList<EmrVersionMetaDto>>.Success(Array.Empty<EmrVersionMetaDto>());

        var emrIdStr = emr.Id.ToString();
        var versions = await _db.EmrVersions
            .Where(v => v.EmrId == emrIdStr)
            .OrderByDescending(v => v.Version)
            .ToListAsync(ct);

        var result = new List<EmrVersionMetaDto>();
        foreach (var v in versions)
        {
            string? savedByName = null;
            if (!string.IsNullOrEmpty(v.SavedBy))
            {
                var u = await _db.Users.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(u => u.Id.ToString() == v.SavedBy, ct);
                savedByName = u?.FullName;
            }
            result.Add(new EmrVersionMetaDto(
                v.Id,
                v.Version,
                v.SavedAt,
                Guid.TryParse(v.SavedBy, out var sbid) ? sbid : (Guid?)null,
                savedByName,
                v.IsSigned,
                v.BytesSize));
        }

        return Result<IReadOnlyList<EmrVersionMetaDto>>.Success(result.AsReadOnly());
    }
}

// ────────────────────────────────────────────────
// Version Diff
// ────────────────────────────────────────────────
public class GetEmrVersionDiffQueryHandler : IRequestHandler<GetEmrVersionDiffQuery, Result<EmrVersionDiffDto>>
{
    private readonly IApplicationDbContext _db;

    public GetEmrVersionDiffQueryHandler(IApplicationDbContext db) => _db = db;

    public async Task<Result<EmrVersionDiffDto>> Handle(GetEmrVersionDiffQuery q, CancellationToken ct)
    {
        var v1 = await _db.EmrVersions.FirstOrDefaultAsync(v => v.Id == q.VersionId, ct);
        if (v1 is null)
            return Result<EmrVersionDiffDto>.Failure("EMR_VERSION_NOT_FOUND", "Không tìm thấy phiên bản");

        var ops = new List<object> { new { op = "replace", path = "/", from = v1.ContentJson } };

        if (q.CompareTo.HasValue)
        {
            var v2 = await _db.EmrVersions.FirstOrDefaultAsync(v => v.Id == q.CompareTo.Value, ct);
            if (v2 is not null)
                ops.Add(new { op = "replace", path = "/", value = v2.ContentJson });
        }

        return Result<EmrVersionDiffDto>.Success(new EmrVersionDiffDto(ops.AsReadOnly()));
    }
}

// ────────────────────────────────────────────────
// Template CRUD
// ────────────────────────────────────────────────
public class ListEmrTemplatesQueryHandler : IRequestHandler<ListEmrTemplatesQuery, Result<IReadOnlyList<EmrTemplateResponse>>>
{
    private readonly IApplicationDbContext _db;
    private readonly IDapperConnectionFactory _dapper;

    public ListEmrTemplatesQueryHandler(IApplicationDbContext db, IDapperConnectionFactory dapper)
    { _db = db; _dapper = dapper; }

    public async Task<Result<IReadOnlyList<EmrTemplateResponse>>> Handle(ListEmrTemplatesQuery q, CancellationToken ct)
    {
        var query = _db.EmrTemplates.AsQueryable();

        if (!string.IsNullOrEmpty(q.Speciality)) query = query.Where(e => e.Speciality == q.Speciality);
        if (q.IsSystem.HasValue)                 query = query.Where(e => e.IsSystem   == q.IsSystem.Value);

        var templates = await query
            .OrderByDescending(e => e.IsSystem)
            .ThenBy(e => e.Name)
            .ToListAsync(ct);

        // §5.7.3 — neu loc theo goi benh nhan: mau gan voi goi (bang noi) hien len DAU.
        HashSet<string> packageTemplateIds = new();
        if (q.PackageId.HasValue)
        {
            using var conn = (System.Data.IDbConnection)_dapper.CreateConnection();
            var ids = await Dapper.SqlMapper.QueryAsync<string>(conn,
                @"SELECT template_id FROM diab_his_cli_emr_template_package_map
                  WHERE package_id = @packageId AND deleted_at IS NULL",
                new { packageId = q.PackageId.Value.ToString() });
            packageTemplateIds = ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        var result = templates
            .OrderByDescending(t => packageTemplateIds.Contains(t.Id.ToString()))
            .ThenByDescending(t => t.IsSystem)
            .ThenBy(t => t.Name)
            .Select(t => MapTemplate(t))
            .ToList();

        return Result<IReadOnlyList<EmrTemplateResponse>>.Success(result.AsReadOnly());
    }

    internal static EmrTemplateResponse MapTemplate(EmrTemplate t) => new(
        t.Id,
        t.TenantId,
        t.Name,
        TryParseJson(t.ContentJson) ?? (object)t.ContentJson,
        t.Speciality,
        t.IsSystem,
        t.CreatedBy,
        t.CreatedAt,
        StructuredJson: TryParseJson(t.StructuredJson),
        IsDefault: t.IsDefault);

    internal static object? TryParseJson(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize<object>(json); } catch { return null; }
    }

    /// <summary>§5.7.2 — serialize structured_json; null -> null (rong, hop le); loi serialize -> false.</summary>
    internal static bool TrySerializeStructured(object? structured, out string? json)
    {
        json = null;
        if (structured is null) return true;
        try { json = JsonSerializer.Serialize(structured); return true; }
        catch { return false; }
    }
}

// §5.7.3 — GET /api/v1/emr-templates/{id} — tra du structuredJson de FE nap form
public class GetEmrTemplateQueryHandler : IRequestHandler<GetEmrTemplateQuery, Result<EmrTemplateResponse?>>
{
    private readonly IApplicationDbContext _db;

    public GetEmrTemplateQueryHandler(IApplicationDbContext db) => _db = db;

    public async Task<Result<EmrTemplateResponse?>> Handle(GetEmrTemplateQuery q, CancellationToken ct)
    {
        var t = await _db.EmrTemplates.FirstOrDefaultAsync(e => e.Id == q.TemplateId, ct);
        return Result<EmrTemplateResponse?>.Success(
            t is null ? null : ListEmrTemplatesQueryHandler.MapTemplate(t));
    }
}

public class CreateEmrTemplateCommandHandler : IRequestHandler<CreateEmrTemplateCommand, Result<EmrTemplateResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;

    public CreateEmrTemplateCommandHandler(IApplicationDbContext db, ITenantProvider tenant, ICurrentUser user)
    { _db = db; _tenant = tenant; _user = user; }

    public async Task<Result<EmrTemplateResponse>> Handle(CreateEmrTemplateCommand cmd, CancellationToken ct)
    {
        var req    = cmd.Request;
        // §5.7.2 — structured_json (dinh nghia form) — validate la JSON hop le neu khong rong
        if (!ListEmrTemplatesQueryHandler.TrySerializeStructured(req.StructuredJson, out var structuredJsonStr))
            return Result<EmrTemplateResponse>.Failure("EMR_TEMPLATE_STRUCTURED_INVALID",
                "Cấu hình biểu mẫu (structuredJson) không phải JSON hợp lệ");

        var entity = new EmrTemplate
        {
            TenantId       = _tenant.TenantId,
            Name           = req.Name,
            ContentJson    = JsonSerializer.Serialize(req.ContentJson),
            StructuredJson = structuredJsonStr,
            Speciality     = req.Speciality,
            IsSystem       = false,
            IsDefault      = req.IsDefault,
            CreatedBy      = _user.UserId,
        };

        _db.EmrTemplates.Add(entity);
        await _db.SaveChangesAsync(ct);

        return Result<EmrTemplateResponse>.Success(
            ListEmrTemplatesQueryHandler.MapTemplate(entity));
    }
}

public class UpdateEmrTemplateCommandHandler : IRequestHandler<UpdateEmrTemplateCommand, Result<bool>>
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _user;

    public UpdateEmrTemplateCommandHandler(IApplicationDbContext db, ICurrentUser user)
    { _db = db; _user = user; }

    public async Task<Result<bool>> Handle(UpdateEmrTemplateCommand cmd, CancellationToken ct)
    {
        var entity = await _db.EmrTemplates.FirstOrDefaultAsync(e => e.Id == cmd.TemplateId, ct);
        if (entity is null)
            return Result<bool>.Failure("TEMPLATE_NOT_FOUND", "Không tìm thấy mẫu bệnh án");

        // §5.7.2 — validate structured_json
        if (!ListEmrTemplatesQueryHandler.TrySerializeStructured(cmd.Request.StructuredJson, out var structuredJsonStr))
            return Result<bool>.Failure("EMR_TEMPLATE_STRUCTURED_INVALID",
                "Cấu hình biểu mẫu (structuredJson) không phải JSON hợp lệ");

        entity.Name           = cmd.Request.Name;
        entity.ContentJson    = JsonSerializer.Serialize(cmd.Request.ContentJson);
        entity.StructuredJson = structuredJsonStr;
        entity.Speciality     = cmd.Request.Speciality;
        entity.IsDefault      = cmd.Request.IsDefault;
        entity.UpdatedBy      = _user.UserId;

        await _db.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }
}

public class DeleteEmrTemplateCommandHandler : IRequestHandler<DeleteEmrTemplateCommand, Result<bool>>
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _user;

    public DeleteEmrTemplateCommandHandler(IApplicationDbContext db, ICurrentUser user)
    { _db = db; _user = user; }

    public async Task<Result<bool>> Handle(DeleteEmrTemplateCommand cmd, CancellationToken ct)
    {
        var entity = await _db.EmrTemplates.FirstOrDefaultAsync(e => e.Id == cmd.TemplateId, ct);
        if (entity is null)
            return Result<bool>.Failure("TEMPLATE_NOT_FOUND", "Không tìm thấy mẫu bệnh án");
        if (entity.IsSystem)
            return Result<bool>.Failure("TEMPLATE_SYSTEM", "Không thể xóa mẫu bệnh án hệ thống");

        entity.DeletedAt = DateTime.UtcNow;
        entity.DeletedBy = _user.UserId;
        await _db.SaveChangesAsync(ct);

        return Result<bool>.Success(true);
    }
}


/// <summary>HIS-004: kiem truong bat buoc cua mau bieu (mirror validateRequiredFields o FE).</summary>
public static class EmrRequiredFields
{
    /// <summary>Tra ve nhan (label, fallback key) cac truong required con trong.</summary>
    public static List<string> FindMissing(string? schemaJson, string? valuesJson)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(schemaJson)) return missing;
        JsonDocument schema;
        try { schema = JsonDocument.Parse(schemaJson); } catch (JsonException) { return missing; }
        using (schema)
        {
            if (schema.RootElement.ValueKind != JsonValueKind.Array) return missing;
            JsonDocument? values = null;
            try { if (!string.IsNullOrWhiteSpace(valuesJson)) values = JsonDocument.Parse(valuesJson); }
            catch (JsonException) { values = null; }
            using (values)
            {
                foreach (var f in schema.RootElement.EnumerateArray())
                {
                    if (f.ValueKind != JsonValueKind.Object) continue;
                    if (!f.TryGetProperty("required", out var req) || req.ValueKind != JsonValueKind.True) continue;
                    if (!f.TryGetProperty("key", out var k) || k.ValueKind != JsonValueKind.String) continue;
                    var key = k.GetString()!;
                    var label = f.TryGetProperty("label", out var l) && l.ValueKind == JsonValueKind.String
                        && !string.IsNullOrWhiteSpace(l.GetString()) ? l.GetString()! : key;
                    if (IsEmpty(values, key)) missing.Add(label);
                }
            }
        }
        return missing;
    }

    private static bool IsEmpty(JsonDocument? values, string key)
    {
        if (values is null || values.RootElement.ValueKind != JsonValueKind.Object) return true;
        if (!values.RootElement.TryGetProperty(key, out var v)) return true;
        return v.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => true,
            JsonValueKind.String => string.IsNullOrWhiteSpace(v.GetString()),
            JsonValueKind.Array => v.GetArrayLength() == 0,
            _ => false,
        };
    }
}
