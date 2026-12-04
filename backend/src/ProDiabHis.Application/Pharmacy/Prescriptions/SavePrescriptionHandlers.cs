using System.Data;
using System.Text.Json;
using Dapper;
using FluentValidation;
using MediatR;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Encounters.FollowUps;

namespace ProDiabHis.Application.Pharmacy.Prescriptions;

// Tab Xu tri thuoc (man Kham benh): luu thu cong ca toa nhap trong 1 transaction. Luu KHONG ky don.

public record SavePrescriptionCommand(Guid? Id, SavePrescriptionRequest Request)
    : IRequest<Result<PrescriptionResponse>>, IEncounterScopedCommand
{
    public Guid EncounterId => Request.EncounterId;
}

public record ListPrescriptionTemplatesQuery : IRequest<Result<IReadOnlyList<PrescriptionTemplateResponse>>>;
public record CreatePrescriptionTemplateCommand(PrescriptionTemplateRequest Request) : IRequest<Result<PrescriptionTemplateResponse>>;
public record DeletePrescriptionTemplateCommand(Guid Id) : IRequest<Result<bool>>;

/// <summary>So ngay tai kham tu dong phu thuoc thuoc da luu: dong bo lai sau moi thay doi toa.</summary>
internal static class PrescriptionFollowUp
{
    public static async Task SyncAsync(IDbConnection conn, IFollowUpService? followUp, string presId, int tenantId, CancellationToken ct)
    {
        if (followUp == null) return;
        var encounterId = await conn.ExecuteScalarAsync<string?>(
            "SELECT encounter_id FROM diab_his_pha_prescriptions WHERE id = @presId AND tenant_id = @tenantId", new { presId, tenantId });
        if (Guid.TryParse(encounterId, out var id)) await followUp.SyncAsync(id, ct);
    }
}

/// <summary>Quy tac thuan (khong I/O) khi luu toa — co unit test.</summary>
public static class PrescriptionSaveRules
{
    /// <summary>
    /// Duong dung: uu tien gia tri gui len, roi danh muc thuoc, roi suy tu cach dung. Khong xac dinh duoc
    /// thi de rong, KHONG mac dinh "Uong" (HIS-012: thuoc tiem tung bi ghi sai duong dung).
    /// </summary>
    public static string Route(string? requested, string? catalogRoute, string? usage)
    {
        if (!string.IsNullOrWhiteSpace(requested)) return requested.Trim();
        var mapped = (catalogRoute ?? "").Trim().ToLowerInvariant() switch
        {
            "uong" or "ngam" => "ORAL",
            "tiem_bap" => "IM",
            "tiem_tinh_mach" or "truyen_tinh_mach" => "IV",
            "tiem_duoi_da" => "SC",
            "boi_ngoai" => "TOP",
            "hit" or "xit" => "INH",
            "nho_mat" => "OPH",
            "nho_tai" => "OTIC",
            "nho_mui" => "NAS",
            "dat" => "REC",
            "khac" => "OTHER",
            _ => ""
        };
        if (mapped.Length > 0) return mapped;
        var u = (usage ?? "").Trim().ToLowerInvariant();
        if (u.StartsWith("uống") || u.StartsWith("ngậm")) return "ORAL";
        if (u.StartsWith("tiêm dưới da")) return "SC";
        if (u.StartsWith("tiêm bắp")) return "IM";
        if (u.StartsWith("tiêm tĩnh mạch") || u.StartsWith("truyền")) return "IV";
        if (u.StartsWith("bôi")) return "TOP";
        if (u.StartsWith("hít") || u.StartsWith("xịt họng")) return "INH";
        if (u.StartsWith("nhỏ mắt")) return "OPH";
        if (u.StartsWith("nhỏ tai")) return "OTIC";
        if (u.StartsWith("nhỏ mũi")) return "NAS";
        if (u.StartsWith("đặt")) return "REC";
        return "";
    }

    /// <summary>SL = tong lieu moi ngay x so ngay, tru khi bac si sua tay. Khong nhap lieu thi giu SL gui len.</summary>
    public static decimal Quantity(SavePrescriptionItem i)
    {
        var daily = (i.MorningDose ?? 0) + (i.NoonDose ?? 0) + (i.AfternoonDose ?? 0) + (i.EveningDose ?? 0);
        return i.IsManualQuantity || daily == 0 ? i.Quantity : daily * i.DurationDays;
    }

    public static string DosageText(SavePrescriptionItem i)
    {
        static string N(decimal? v) => (v ?? 0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        return $"{N(i.MorningDose)}-{N(i.NoonDose)}-{N(i.AfternoonDose)}-{N(i.EveningDose)}";
    }

    public static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

public class SavePrescriptionItemValidator : AbstractValidator<SavePrescriptionItem>
{
    public SavePrescriptionItemValidator()
    {
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.DrugId) || !string.IsNullOrWhiteSpace(x.DrugName))
            .WithMessage("Dòng thuốc chưa có tên thuốc");
        RuleFor(x => x.DrugName).MaximumLength(255).WithMessage("Tên thuốc tối đa 255 ký tự");
        RuleFor(x => x.Unit).MaximumLength(20).WithMessage("Đơn vị tính tối đa 20 ký tự");
        RuleFor(x => x.DoseUnit).MaximumLength(50).WithMessage("Đơn vị dùng tối đa 50 ký tự");
        // frequency luu cung noi dung, cot VARCHAR(100)
        RuleFor(x => x.CachDung).MaximumLength(100).WithMessage("Cách dùng tối đa 100 ký tự");
        RuleFor(x => x.DurationDays).InclusiveBetween(1, 3650).WithMessage("Số ngày dùng thuốc phải từ 1 đến 3650");
        RuleFor(x => x.Quantity).InclusiveBetween(0, 9999999).WithMessage("Số lượng thuốc không hợp lệ");
        foreach (var dose in new System.Linq.Expressions.Expression<Func<SavePrescriptionItem, decimal?>>[]
                 { x => x.MorningDose, x => x.NoonDose, x => x.AfternoonDose, x => x.EveningDose })
            RuleFor(dose).InclusiveBetween(0, 99999).WithMessage("Liều dùng không hợp lệ");
    }
}

public class SavePrescriptionCommandValidator : AbstractValidator<SavePrescriptionCommand>
{
    public SavePrescriptionCommandValidator()
    {
        RuleFor(x => x.Request).NotNull().WithMessage("Thiếu dữ liệu toa thuốc");
        When(x => x.Request != null, () =>
        {
            RuleFor(x => x.Request.EncounterId).NotEmpty().WithMessage("Lượt khám là bắt buộc");
            RuleFor(x => x.Request.RowVersion).NotNull().When(x => x.Id.HasValue).WithMessage("Thiếu phiên bản toa thuốc");
            RuleFor(x => x.Request.DefaultDays).InclusiveBetween(1, 3650).WithMessage("TG dùng phải từ 1 đến 3650 ngày");
            RuleFor(x => x.Request.Note).MaximumLength(2000).WithMessage("Lời dặn tối đa 2000 ký tự");
            RuleFor(x => x.Request.AllergyNote).MaximumLength(2000).WithMessage("Ghi chú dị ứng tối đa 2000 ký tự");
            RuleFor(x => x.Request.Items).NotNull().WithMessage("Thiếu danh sách thuốc")
                .Must(i => i == null || i.Count <= 100).WithMessage("Tối đa 100 thuốc mỗi toa");
            RuleForEach(x => x.Request.Items).SetValidator(new SavePrescriptionItemValidator());
        });
    }
}

public class SavePrescriptionHandler : IRequestHandler<SavePrescriptionCommand, Result<PrescriptionResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;
    private readonly IBranchProvider _branch;
    private readonly IAuditService _audit;
    private readonly ISender _sender;
    private readonly IFollowUpService? _followUp;

    public SavePrescriptionHandler(IDapperConnectionFactory db, ICurrentUser currentUser, IBranchProvider branch,
        IAuditService audit, ISender sender, IFollowUpService? followUp = null)
    {
        _followUp = followUp;
        _db = db; _currentUser = currentUser; _branch = branch; _audit = audit; _sender = sender;
    }

    // Cot unit VARCHAR(20)
    private static string Unit20(string s) => s.Length > 20 ? s[..20] : s;

    private sealed class DrugInfo
    {
        public string Id { get; set; } = "";
        public string? Name { get; set; }
        public string? ItemType { get; set; }
        public string? Strength { get; set; }
        public string? Unit { get; set; }
        public decimal? Price { get; set; }
        public string? Route { get; set; }
    }

    public async Task<Result<PrescriptionResponse>> Handle(SavePrescriptionCommand cmd, CancellationToken ct)
    {
        var tenantId = _currentUser.TenantId!.Value;
        var userId = _currentUser.UserId?.ToString();
        var req = cmd.Request;
        var presId = (cmd.Id ?? Guid.NewGuid()).ToString();

        using var conn = (IDbConnection)_db.CreateConnection();
        if (conn.State != ConnectionState.Open) conn.Open();

        // Benh nhan lay tu luot kham (dung tenant), khong tin client
        var patientId = await conn.ExecuteScalarAsync<string?>(
            "SELECT patient_id FROM diab_his_enc_encounters WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
            new { id = req.EncounterId.ToString(), tenantId });
        if (patientId == null)
            return Result<PrescriptionResponse>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám.");

        // Bat buoc co chan doan (ban dau / chinh / phu trong benh an, hoac chan doan cua luot kham) moi luu duoc don
        var hasDiagnosis = await conn.ExecuteScalarAsync<int>(
            @"SELECT EXISTS (SELECT 1 FROM diab_his_enc_diagnoses
                             WHERE encounter_id = @id AND tenant_id = @tenantId AND deleted_at IS NULL)
                  OR EXISTS (SELECT 1 FROM diab_his_enc_emr_contents
                             WHERE encounter_id = @id AND tenant_id = @tenantId AND deleted_at IS NULL
                               AND (TRIM(COALESCE(JSON_UNQUOTE(JSON_EXTRACT(structured_values_json, '$.chan_doan_ban_dau')), '')) NOT IN ('', 'null')
                                 OR TRIM(COALESCE(JSON_UNQUOTE(JSON_EXTRACT(structured_values_json, '$.chan_doan_ra_vien_ten')), '')) NOT IN ('', 'null')
                                 OR TRIM(COALESCE(JSON_UNQUOTE(JSON_EXTRACT(structured_values_json, '$.chan_doan_ra_vien_icd')), '')) NOT IN ('', 'null')
                                 OR TRIM(COALESCE(JSON_UNQUOTE(JSON_EXTRACT(structured_values_json, '$.chan_doan_ra_vien_phu')), '')) NOT IN ('', 'null')))",
            new { id = req.EncounterId.ToString(), tenantId });
        if (hasDiagnosis == 0)
            return Result<PrescriptionResponse>.Failure("DIAGNOSIS_REQUIRED",
                "Chưa có chẩn đoán. Nhập chẩn đoán ban đầu, chẩn đoán chính hoặc chẩn đoán phụ ở tab Bệnh án trước khi lưu đơn thuốc.");

        var drugIds = req.Items.Where(i => !string.IsNullOrWhiteSpace(i.DrugId)).Select(i => i.DrugId!).Distinct().ToList();
        var drugs = drugIds.Count == 0
            ? new Dictionary<string, DrugInfo>()
            : (await conn.QueryAsync<DrugInfo>(
                @"SELECT id AS Id, name AS Name, strength AS Strength, unit AS Unit, price AS Price, route AS Route, item_type AS ItemType
                  FROM diab_his_pha_drugs WHERE id IN @drugIds AND tenant_id = @tenantId AND deleted_at IS NULL",
                new { drugIds, tenantId })).ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        if (drugIds.Any(id => !drugs.ContainsKey(id)))
            return Result<PrescriptionResponse>.Failure("DRUG_NOT_FOUND", "Có thuốc không còn trong danh mục, vui lòng chọn lại.");

        // K-403: toa TPCN rieng chi chua TPCN (thuoc go tay ngoai danh muc van duoc phep, K-408).
        var rxKind = cmd.Id.HasValue
            ? await conn.ExecuteScalarAsync<string?>(
                "SELECT COALESCE(rx_kind,'THUOC') FROM diab_his_pha_prescriptions WHERE id = @presId AND tenant_id = @tenantId",
                new { presId, tenantId }) ?? "THUOC"
            : RxKindRules.Normalize(req.RxKind);
        var rxKindError = RxKindRules.Validate(rxKind, req.Items.Where(i => !string.IsNullOrWhiteSpace(i.DrugId))
            .Select(i => drugs[i.DrugId!]).Select(d => (d.Name ?? "", d.ItemType)));
        if (rxKindError != null)
            return Result<PrescriptionResponse>.Failure("RX_KIND_MISMATCH", rxKindError);

        using (var tx = conn.BeginTransaction())
        {
            if (cmd.Id.HasValue)
            {
                var current = await conn.QueryFirstOrDefaultAsync<(string Status, int RowVersion)?>(
                    @"SELECT status AS Status, row_version AS RowVersion FROM diab_his_pha_prescriptions
                      WHERE id = @presId AND tenant_id = @tenantId AND encounter_id = @encounterId AND deleted_at IS NULL FOR UPDATE",
                    new { presId, tenantId, encounterId = req.EncounterId.ToString() }, tx);
                if (current is null)
                    return Result<PrescriptionResponse>.Failure("PRESCRIPTION_NOT_FOUND", "Không tìm thấy đơn thuốc.");
                if (current.Value.Status == "CANCELLED")
                    return Result<PrescriptionResponse>.Failure("PRESCRIPTION_INVALID_STATE", "Đơn thuốc đã bị huỷ, không thể chỉnh sửa.");
                if (current.Value.Status != "DRAFT")
                    return Result<PrescriptionResponse>.Failure("PRESCRIPTION_ALREADY_SIGNED", "Đơn thuốc đã được ký, không thể chỉnh sửa.");
                if (current.Value.RowVersion != req.RowVersion)
                    return Result<PrescriptionResponse>.Failure("PRESCRIPTION_CONFLICT", "Đơn thuốc đã bị thay đổi ở nơi khác, vui lòng tải lại trước khi lưu.");

                await conn.ExecuteAsync(
                    @"UPDATE diab_his_pha_prescriptions
                      SET note = @note, allergy_note = @allergy, default_days = @days, updated_at = NOW(), updated_by = @userId,
                          row_version = row_version + 1
                      WHERE id = @presId AND tenant_id = @tenantId;
                      UPDATE diab_his_pha_prescription_items SET deleted_at = NOW(), deleted_by = @userId
                      WHERE prescription_id = @presId AND tenant_id = @tenantId AND deleted_at IS NULL",
                    new { note = PrescriptionSaveRules.Trim(req.Note), allergy = PrescriptionSaveRules.Trim(req.AllergyNote),
                          days = req.DefaultDays, userId, presId, tenantId }, tx);
            }
            else
            {
                await conn.ExecuteAsync(
                    @"INSERT INTO diab_his_pha_prescriptions
                      (id, tenant_id, encounter_id, patient_id, doctor_id, status, note, allergy_note, default_days, rx_kind, created_at, updated_at, created_by)
                      VALUES (@presId, @tenantId, @encounterId, @patientId, @userId, 'DRAFT', @note, @allergy, @days, @rxKind, NOW(), NOW(), @userId)",
                    new { presId, tenantId, rxKind, encounterId = req.EncounterId.ToString(), patientId, userId,
                          note = PrescriptionSaveRules.Trim(req.Note), allergy = PrescriptionSaveRules.Trim(req.AllergyNote), days = req.DefaultDays }, tx);
            }

            var order = 0;
            foreach (var item in req.Items)
            {
                var drug = string.IsNullOrWhiteSpace(item.DrugId) ? null : drugs[item.DrugId!];
                var quantity = PrescriptionSaveRules.Quantity(item);
                // Gia luon lay tu danh muc, khong tin client; thuoc ngoai danh muc khong co gia
                var price = drug?.Price ?? 0m;
                var usage = PrescriptionSaveRules.Trim(item.CachDung);
                await conn.ExecuteAsync(
                    @"INSERT INTO diab_his_pha_prescription_items
                      (id, tenant_id, prescription_id, drug_id, drug_name, drug_strength, unit, dose_unit, dosage, frequency, route, duration_days,
                       quantity, is_manual_quantity, unit_price, line_total, note, morning_dose, noon_dose, afternoon_dose, evening_dose, cach_dung, sort_order)
                      VALUES (UUID(), @tenantId, @presId, @drugId, @drugName, @strength, @unit, @doseUnit, @dosage, @frequency, @route, @days,
                       @quantity, @manual, @price, @total, @note, @m, @n, @a, @e, @usage, @order)",
                    new
                    {
                        tenantId, presId, drugId = drug?.Id,
                        drugName = drug != null ? drug.Name ?? "" : item.DrugName!.Trim(),
                        strength = drug?.Strength,
                        unit = drug != null ? drug.Unit ?? "" : Unit20(PrescriptionSaveRules.Trim(item.Unit) ?? PrescriptionSaveRules.Trim(item.DoseUnit) ?? ""),
                        doseUnit = PrescriptionSaveRules.Trim(item.DoseUnit),
                        dosage = PrescriptionSaveRules.DosageText(item), frequency = usage ?? "",
                        route = PrescriptionSaveRules.Route(item.Route, drug?.Route, usage),
                        days = item.DurationDays, quantity, manual = item.IsManualQuantity, price, total = price * quantity,
                        note = PrescriptionSaveRules.Trim(item.Instructions),
                        m = item.MorningDose, n = item.NoonDose, a = item.AfternoonDose, e = item.EveningDose,
                        usage, order = order++
                    }, tx);
            }
            tx.Commit();
        }

        // K-404: dong Ngoai kho (go tay) va Het hang (kho chi nhanh khong con lo con han) mac dinh Khong thu.
        // Thu ngan co the Thu lai. Loi khi lay ton -> giu nguyen dang thu (Chua ro ton).
        try
        {
            var writeBranch = BranchSql.WriteBranch(_branch);
            await conn.ExecuteAsync(
                $@"UPDATE diab_his_pha_prescription_items pi
                      SET pi.charge_status = 'NO_CHARGE',
                          pi.no_charge_reason = CASE WHEN pi.drug_id IS NULL THEN 'Ngoài kho' ELSE 'Hết hàng' END,
                          pi.no_charge_at = UTC_TIMESTAMP()
                    WHERE pi.prescription_id = @presId AND pi.tenant_id = @tenantId AND pi.deleted_at IS NULL
                      AND (pi.drug_id IS NULL OR NOT EXISTS (
                            SELECT 1 FROM diab_his_pha_stock st
                             WHERE st.tenant_id = @tenantId AND st.drug_id = pi.drug_id AND st.quantity > 0 AND st.exp_date > CURDATE()
                               AND {BranchSql.WriteCondition("st")}))",
                new { presId, tenantId, writeBranch });
        }
        catch (Exception) { /* khong chan luu toa */ }

        await _audit.LogAsync(cmd.Id.HasValue ? "UPDATE" : "CREATE", "diab_his_pha_prescriptions", presId,
            new { status = "DRAFT", items = req.Items.Count }, ct);

        if (_followUp != null) await _followUp.SyncAsync(req.EncounterId, ct);

        var warnings = await StockWarningsAsync(conn, tenantId, presId);
        var saved = await _sender.Send(new GetPrescriptionQuery(Guid.Parse(presId)), ct);
        return saved.IsSuccess ? Result<PrescriptionResponse>.Success(saved.Value! with { Warnings = warnings }) : saved;
    }

    /// <summary>Doi chieu ton kho: chi canh bao, khong chan luu. Thuoc chua tung nhap kho thi bo qua.</summary>
    private async Task<IReadOnlyList<string>> StockWarningsAsync(IDbConnection conn, int tenantId, string presId)
    {
        var (branchId, ignoreBranch) = BranchSql.Params(_branch);
        return (await conn.QueryAsync<string>(
            $@"SELECT x.drug_name FROM (
                   SELECT drug_id, MAX(drug_name) AS drug_name, SUM(quantity) AS qty FROM diab_his_pha_prescription_items
                   WHERE prescription_id = @presId AND tenant_id = @tenantId AND deleted_at IS NULL AND drug_id IS NOT NULL
                   GROUP BY drug_id) x
               JOIN (SELECT s.drug_id, SUM(IF(s.exp_date >= CURDATE(), s.quantity, 0)) AS qty FROM diab_his_pha_stock s
                     WHERE s.tenant_id = @tenantId AND {BranchSql.Condition("s")} GROUP BY s.drug_id) st ON st.drug_id = x.drug_id
               WHERE x.qty > st.qty",
            new { presId, tenantId, branchId, ignoreBranch }))
            .Select(n => $"Số lượng \"{n}\" vượt tồn kho hiện có.").ToList();
    }
}

public class CreatePrescriptionTemplateCommandValidator : AbstractValidator<CreatePrescriptionTemplateCommand>
{
    public CreatePrescriptionTemplateCommandValidator()
    {
        RuleFor(x => x.Request).NotNull().WithMessage("Thiếu dữ liệu toa mẫu");
        When(x => x.Request != null, () =>
        {
            RuleFor(x => x.Request.Name).NotEmpty().WithMessage("Nhập tên toa mẫu").MaximumLength(200).WithMessage("Tên toa mẫu tối đa 200 ký tự");
            RuleFor(x => x.Request.Items).NotEmpty().WithMessage("Toa mẫu chưa có thuốc")
                .Must(i => i == null || i.Count <= 100).WithMessage("Tối đa 100 thuốc mỗi toa");
            RuleForEach(x => x.Request.Items).SetValidator(new SavePrescriptionItemValidator());
        });
    }
}

/// <summary>Toa mau rieng tung bac si: moi cau lenh deu loc tenant_id + doctor_id dang dang nhap.</summary>
public class PrescriptionTemplateHandlers :
    IRequestHandler<ListPrescriptionTemplatesQuery, Result<IReadOnlyList<PrescriptionTemplateResponse>>>,
    IRequestHandler<CreatePrescriptionTemplateCommand, Result<PrescriptionTemplateResponse>>,
    IRequestHandler<DeletePrescriptionTemplateCommand, Result<bool>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;

    public PrescriptionTemplateHandlers(IDapperConnectionFactory db, ICurrentUser currentUser)
    {
        _db = db; _currentUser = currentUser;
    }

    public async Task<Result<IReadOnlyList<PrescriptionTemplateResponse>>> Handle(ListPrescriptionTemplatesQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var rows = await conn.QueryAsync<(string Id, string Name, string Json)>(
            @"SELECT id, name, items_json FROM diab_his_pha_prescription_templates
              WHERE tenant_id = @tenantId AND doctor_id = @doctorId AND deleted_at IS NULL ORDER BY name",
            new { tenantId = _currentUser.TenantId!.Value, doctorId = _currentUser.UserId?.ToString() });
        return Result<IReadOnlyList<PrescriptionTemplateResponse>>.Success(rows
            .Select(r => new PrescriptionTemplateResponse(Guid.Parse(r.Id), r.Name,
                JsonSerializer.Deserialize<List<SavePrescriptionItem>>(r.Json) ?? new()))
            .ToList());
    }

    public async Task<Result<PrescriptionTemplateResponse>> Handle(CreatePrescriptionTemplateCommand cmd, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var tenantId = _currentUser.TenantId!.Value;
        var doctorId = _currentUser.UserId?.ToString();
        if (doctorId == null)
            return Result<PrescriptionTemplateResponse>.Failure("UNAUTHORIZED", "Phiên đăng nhập không hợp lệ.");
        var name = cmd.Request.Name.Trim();
        var exists = await conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(*) FROM diab_his_pha_prescription_templates
              WHERE tenant_id = @tenantId AND doctor_id = @doctorId AND name = @name AND deleted_at IS NULL",
            new { tenantId, doctorId, name });
        if (exists > 0)
            return Result<PrescriptionTemplateResponse>.Failure("PRESCRIPTION_TEMPLATE_DUPLICATE", "Đã có toa mẫu cùng tên.");
        var id = Guid.NewGuid();
        await conn.ExecuteAsync(
            @"INSERT INTO diab_his_pha_prescription_templates (id, tenant_id, doctor_id, name, items_json, created_by)
              VALUES (@id, @tenantId, @doctorId, @name, @json, @doctorId)",
            new { id = id.ToString(), tenantId, doctorId, name, json = JsonSerializer.Serialize(cmd.Request.Items) });
        return Result<PrescriptionTemplateResponse>.Success(new PrescriptionTemplateResponse(id, name, cmd.Request.Items));
    }

    public async Task<Result<bool>> Handle(DeletePrescriptionTemplateCommand cmd, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var affected = await conn.ExecuteAsync(
            @"UPDATE diab_his_pha_prescription_templates SET deleted_at = NOW(), updated_by = @doctorId
              WHERE id = @id AND tenant_id = @tenantId AND doctor_id = @doctorId AND deleted_at IS NULL",
            new { id = cmd.Id.ToString(), tenantId = _currentUser.TenantId!.Value, doctorId = _currentUser.UserId?.ToString() });
        return affected == 0
            ? Result<bool>.Failure("PRESCRIPTION_TEMPLATE_NOT_FOUND", "Không tìm thấy toa mẫu.")
            : Result<bool>.Success(true);
    }
}
