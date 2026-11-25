using System.Data;
using Dapper;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProDiabHis.Application.Auth;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Common.Interfaces;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.Encounters;

// ────────────────────────────────────────────────
// Create
// ────────────────────────────────────────────────
public class CreateEncounterCommandHandler : IRequestHandler<CreateEncounterCommand, Result<EncounterResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;
    private readonly IDapperConnectionFactory _dapperDb;
    private readonly IBranchProvider? _branch;

    public CreateEncounterCommandHandler(IApplicationDbContext db, ITenantProvider tenant,
        ICurrentUser user, IAuditService audit, IDapperConnectionFactory dapperDb, IBranchProvider? branch = null)
    {
        _db = db; _tenant = tenant; _user = user; _audit = audit; _branch = branch; _dapperDb = dapperDb;
    }

    public async Task<Result<EncounterResponse>> Handle(CreateEncounterCommand command, CancellationToken ct)
    {
        var req = command.Request;

        // Validate patient thuoc tenant (HasQueryFilter tu dong loc)
        var patientExists = await _db.Patients.AnyAsync(p => p.Id.ToString() == req.PatientId, ct);
        if (!patientExists)
            return Result<EncounterResponse>.Failure("PATIENT_NOT_FOUND", "Không tìm thấy bệnh nhân");

        var now = DateTime.UtcNow;
        // BUG-F05: gan branch_id cho luot kham - uu tien body, sau do lay tu chi nhanh dang lam viec cua user
        var branchId = req.BranchId ?? (_branch is not null && _branch.BranchId > 0 ? _branch.BranchId : (int?)null);
        var encounter = new Encounter
        {
            Id = Guid.NewGuid(),
            TenantId = _tenant.TenantId,
            PatientId = req.PatientId,
            DoctorId = req.DoctorId,
            RoomId = req.RoomId,
            EncounterType = req.EncounterType,
            Status = EncounterStatus.Waiting,
            ReasonForVisit = req.ReasonForVisit,
            ChiefComplaint = req.ChiefComplaint,
            TelehealthSessionId = req.TelehealthSessionId,
            BranchId = branchId,
            CreatedAt = now,
            CreatedBy = _user.UserId,
            UpdatedAt = now
        };

        _db.Encounters.Add(encounter);
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("CREATE", "Encounter", encounter.Id.ToString(), new { type = req.EncounterType }, ct);

        // FR-803: ghi nguoc encounter_id vao phien telehealth (best-effort, khong chan luong tao Encounter)
        if (!string.IsNullOrWhiteSpace(req.TelehealthSessionId) && _dapperDb is not null)
        {
            try
            {
                using var conn = _dapperDb.CreateConnection();
                await conn.ExecuteAsync(
                    "UPDATE diab_his_tel_sessions SET encounter_id=@EncId, updated_at=@Now WHERE id=@Id AND tenant_id=@TId",
                    new { EncId = encounter.Id.ToString(), Now = now, Id = req.TelehealthSessionId, TId = _tenant.TenantId });
            }
            catch { /* best-effort, khong lam fail viec tao encounter */ }
        }

        var response = await BuildEncounterResponse(encounter, ct);
        return Result<EncounterResponse>.Success(response);
    }

    internal async Task<EncounterResponse> BuildEncounterResponse(Encounter enc, CancellationToken ct)
    {
        PatientSummaryDto? patSummary = null;
        if (Guid.TryParse(enc.PatientId, out var patGuid))
        {
            var patient = await _db.Patients.AsNoTracking()
                .Where(p => p.Id == patGuid)
                .Select(p => new { p.FullName, p.DateOfBirth, p.Gender, p.Phone })
                .FirstOrDefaultAsync(ct);

            if (patient != null)
                patSummary = new PatientSummaryDto(patient.FullName, patient.DateOfBirth?.Year, patient.Gender, patient.Phone);
        }

        string? doctorName = null;
        if (Guid.TryParse(enc.DoctorId, out var docGuid))
        {
            doctorName = await _db.Users.AsNoTracking()
                .Where(u => u.Id == docGuid)
                .Select(u => u.FullName)
                .FirstOrDefaultAsync(ct);
        }

        // BM-39 (Lark Bug-Feedback): resolve ten phong tuong tu doctorName o tren - truoc day
        // EncounterResponse khong co RoomName nen man Khu vuc benh nhan luon hien "Chua phan
        // phong" du encounter da co RoomId that (trong khi toolbar chuyen phong tu resolve dung
        // ten tu danh sach phong rieng - RoomTransferSelect/useRooms - nen 2 noi hien khac nhau).
        // Phong (diab_his_sys_rooms) chi quan ly qua Dapper, khong co EF entity nen dung Dapper.
        string? roomName = null;
        if (!string.IsNullOrEmpty(enc.RoomId))
        {
            using var conn = _dapperDb.CreateConnection();
            roomName = await conn.QueryFirstOrDefaultAsync<string>(
                "SELECT name FROM diab_his_sys_rooms WHERE id=@RoomId AND deleted_at IS NULL",
                new { RoomId = enc.RoomId });
        }

        var emrSignedCnt = await _db.EmrContents.AsNoTracking()
            .CountAsync(e => e.EncounterId == enc.Id.ToString() && e.SignedAt != null, ct);

        var started = enc.StartedAt;
        var alertOver12h = enc.Status == EncounterStatus.InProgress
            && started.HasValue
            && (DateTime.UtcNow - started.Value).TotalHours > 12;

        return new EncounterResponse(
            enc.Id, enc.TenantId, enc.PatientId, patSummary,
            enc.RoomId, roomName, enc.DoctorId, doctorName,
            enc.EncounterType, enc.ReasonForVisit, enc.ChiefComplaint,
            enc.Status, enc.StartedAt, enc.FinishedAt, alertOver12h,
            Array.Empty<DiagnosisResponse>(), null,
            emrSignedCnt > 0, false, enc.CreatedAt, enc.BranchId);
    }
}

// ────────────────────────────────────────────────
// Update
// ────────────────────────────────────────────────
public class UpdateEncounterCommandHandler : IRequestHandler<UpdateEncounterCommand, Result<EncounterResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;
    private readonly IBranchProvider _branch;
    private readonly IDapperConnectionFactory _dapperDb;

    public UpdateEncounterCommandHandler(IApplicationDbContext db, ITenantProvider tenant,
        ICurrentUser user, IAuditService audit, IBranchProvider branch, IDapperConnectionFactory dapperDb)
    {
        _db = db; _tenant = tenant; _user = user; _audit = audit; _branch = branch; _dapperDb = dapperDb;
    }

    public async Task<Result<EncounterResponse>> Handle(UpdateEncounterCommand cmd, CancellationToken ct)
    {
        var enc = await _db.Encounters.FirstOrDefaultAsync(e => e.Id == cmd.EncounterId, ct);
        if (enc is null)
            return Result<EncounterResponse>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");

        // BM-57: bac si chi duoc sua benh an cua chinh minh; admin co the sua cua bat ky ai.
        var isAdmin = _user.Roles.Any(r => r.Contains("admin", StringComparison.OrdinalIgnoreCase)
                                        || r.Contains("Quản trị", StringComparison.Ordinal));
        if (!isAdmin
            && !string.IsNullOrEmpty(enc.DoctorId)
            && _user.UserId.HasValue
            && !string.Equals(enc.DoctorId, _user.UserId.Value.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            return Result<EncounterResponse>.Failure("FORBIDDEN",
                "Bạn không có quyền chỉnh sửa bệnh án của bác sĩ khác");
        }

        var req = cmd.Request;
        if (!string.IsNullOrEmpty(req.RoomId)) enc.RoomId = req.RoomId;
        if (!string.IsNullOrEmpty(req.DoctorId)) enc.DoctorId = req.DoctorId;
        if (!string.IsNullOrEmpty(req.EncounterType)) enc.EncounterType = req.EncounterType;
        if (!string.IsNullOrEmpty(req.ReasonForVisit)) enc.ReasonForVisit = req.ReasonForVisit;
        if (!string.IsNullOrEmpty(req.ChiefComplaint)) enc.ChiefComplaint = req.ChiefComplaint;
        enc.UpdatedBy = _user.UserId;

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("UPDATE", "Encounter", enc.Id.ToString(), null, ct);

        var helper = new CreateEncounterCommandHandler(_db, _tenant, _user, _audit, _dapperDb, _branch);
        return Result<EncounterResponse>.Success(await helper.BuildEncounterResponse(enc, ct));
    }
}

// ────────────────────────────────────────────────
// Admit (Tiep don -> Kham): tao/lay luot kham tu ve hang doi
// ────────────────────────────────────────────────
public class AdmitTicketToEncounterCommandHandler
    : IRequestHandler<AdmitTicketToEncounterCommand, Result<AdmitTicketResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly IDapperConnectionFactory _dapper;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;

    public AdmitTicketToEncounterCommandHandler(IApplicationDbContext db, IDapperConnectionFactory dapper,
        ITenantProvider tenant, ICurrentUser user, IAuditService audit)
    {
        _db = db; _dapper = dapper; _tenant = tenant; _user = user; _audit = audit;
    }

    public async Task<Result<AdmitTicketResponse>> Handle(AdmitTicketToEncounterCommand cmd, CancellationToken ct)
    {
        var tenantId = _tenant.TenantId;
        using var conn = (IDbConnection)_dapper.CreateConnection();

        // 1) Doc ve hang doi
        var ticket = await conn.QueryFirstOrDefaultAsync(
            @"SELECT patient_id, room_id, doctor_id, reason_for_visit, status
              FROM diab_his_rcp_queue_tickets
              WHERE id = @Id AND tenant_id = @Tid AND deleted_at IS NULL",
            new { Id = cmd.TicketId.ToString(), Tid = tenantId });
        if (ticket is null)
            return Result<AdmitTicketResponse>.Failure("TICKET_NOT_FOUND", "Không tìm thấy phiếu tiếp đón");

        string patientId = (string)ticket.patient_id;
        string? roomId = ticket.room_id is null ? null : (string)ticket.room_id;
        string? doctorId = ticket.doctor_id is null ? null : (string)ticket.doctor_id;
        string? reason = ticket.reason_for_visit is null ? null : (string)ticket.reason_for_visit;
        string ticketStatus = (string)ticket.status;

        // 2) Idempotent: neu benh nhan da co luot kham dang hoat dong (Cho/Dang kham) thi dung lai
        var existing = await _db.Encounters
            .Where(e => e.PatientId == patientId
                     && (e.Status == EncounterStatus.Waiting || e.Status == EncounterStatus.InProgress))
            .OrderByDescending(e => e.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (existing is not null)
        {
            // BM-101: luot kham da duoc tao luc check-in -> van phai chuyen ve Cho -> Da goi
            if (ticketStatus == TicketStatus.Waiting)
            {
                await conn.ExecuteAsync(
                    @"UPDATE diab_his_rcp_queue_tickets
                      SET status = 'CALLED', called_at = @now, updated_at = @now
                      WHERE id = @Id AND tenant_id = @Tid",
                    new { now = DateTime.UtcNow, Id = cmd.TicketId.ToString(), Tid = tenantId });
            }
            return Result<AdmitTicketResponse>.Success(new AdmitTicketResponse(existing.Id, false));
        }

        // 3) Tao luot kham moi tu thong tin ve
        var now = DateTime.UtcNow;
        var enc = new Encounter
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PatientId = patientId,
            RoomId = roomId,
            // FIX BUG-05/UTC-ENC-02: KHONG fallback ve _user (nguoi tiep don thuong la LE TAN) khi ve chua gan bac si.
            // De null -> bac si thuc su se duoc gan khi ho "Bat dau kham" (StartEncounterCommandHandler, dong ~275).
            // Truoc day fallback nay khien luot kham hien "Bac si: LT. Test Demo" (le tan lam bac si phu trach).
            DoctorId = doctorId,
            EncounterType = EncounterTypes.FirstVisit,
            Status = EncounterStatus.Waiting,
            ReasonForVisit = reason,
            CreatedAt = now,
            CreatedBy = _user.UserId,
            UpdatedAt = now
        };
        _db.Encounters.Add(enc);

        // Ve dang Cho -> chuyen Da goi (dua vao kham ngu y da goi benh nhan)
        if (ticketStatus == TicketStatus.Waiting)
        {
            await conn.ExecuteAsync(
                @"UPDATE diab_his_rcp_queue_tickets
                  SET status = 'CALLED', called_at = @now, updated_at = @now
                  WHERE id = @Id AND tenant_id = @Tid",
                new { now, Id = cmd.TicketId.ToString(), Tid = tenantId });
        }

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("ADMIT", "Encounter", enc.Id.ToString(),
            new { ticketId = cmd.TicketId }, ct);

        return Result<AdmitTicketResponse>.Success(new AdmitTicketResponse(enc.Id, true));
    }
}

// ────────────────────────────────────────────────
// Start
// ────────────────────────────────────────────────
public class StartEncounterCommandHandler : IRequestHandler<StartEncounterCommand, Result<EncounterResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;
    private readonly IDapperConnectionFactory _dapper;
    private readonly IBranchProvider _branch;
    private readonly IPackageEntitlementService _packageEntitlement;
    private readonly ILogger<StartEncounterCommandHandler> _logger;

    public StartEncounterCommandHandler(IApplicationDbContext db, ITenantProvider tenant,
        ICurrentUser user, IAuditService audit, IDapperConnectionFactory dapper,
        IBranchProvider branch, IPackageEntitlementService packageEntitlement,
        ILogger<StartEncounterCommandHandler> logger)
    {
        _db = db; _tenant = tenant; _user = user; _audit = audit; _dapper = dapper;
        _branch = branch; _packageEntitlement = packageEntitlement; _logger = logger;
    }

    public async Task<Result<EncounterResponse>> Handle(StartEncounterCommand cmd, CancellationToken ct)
    {
        var enc = await _db.Encounters.FirstOrDefaultAsync(e => e.Id == cmd.EncounterId, ct);
        if (enc is null)
            return Result<EncounterResponse>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");

        if (!EncounterStatus.CanTransition(enc.Status, EncounterStatus.InProgress))
            return Result<EncounterResponse>.Failure("ENCOUNTER_INVALID_TRANSITION",
                $"Không thể chuyển trạng thái từ {enc.Status} sang IN_PROGRESS");

        enc.Status = EncounterStatus.InProgress;
        enc.StartedAt = DateTime.UtcNow;
        if (string.IsNullOrEmpty(enc.DoctorId)) enc.DoctorId = _user.UserId?.ToString();
        enc.UpdatedBy = _user.UserId;

        await _db.SaveChangesAsync(ct);

        // §4.7.5 (fix T1) — tru dinh muc "luot kham" (VISIT) tai diem MO KHAM (WAITING->IN_PROGRESS).
        // Diem nay chung cho CA walk-in LAN co hen => 2 luong hoi tu, khong con that thoat walk-in.
        // Idempotent theo (source_type=ENCOUNTER, source_id=encounterId, balance_id) => mo/dong nhieu
        // lan van chi tru 1 lan. Best-effort: het dinh muc / loi goi -> KHONG chan kham.
        await TryConsumeVisitAsync(enc, ct);

        await _audit.LogAsync("START", "Encounter", enc.Id.ToString(), null, ct);

        // Dong bo VE hang doi: bac si "Bat dau kham" -> ve chuyen sang "Dang kham"
        // (de man Tiep don + o thong ke "Dang kham" phan anh dung).
        await QueueTicketSync.SyncStatusAsync(
            _dapper, enc.TenantId, enc.PatientId, enc.RoomId, TicketStatus.InProgress, ct);

        var helper = new CreateEncounterCommandHandler(_db, _tenant, _user, _audit, _dapper);
        return Result<EncounterResponse>.Success(await helper.BuildEncounterResponse(enc, ct));
    }

    /// <summary>
    /// §4.7.5 — Tru 1 dinh muc VISIT cho luot kham (neu benh nhan co goi active con luot kham).
    /// Best-effort: moi loi/khong co goi/het dinh muc deu KHONG chan kham. Khi tru duoc, ghi
    /// enc.CoveredBySubscriptionId de UI hien badge "Thuoc goi X" khong can join.
    /// </summary>
    private async Task TryConsumeVisitAsync(Encounter enc, CancellationToken ct)
    {
        if (!Guid.TryParse(enc.PatientId, out var patientGuid)) return;

        try
        {
            using var conn = (IDbConnection)_dapper.CreateConnection();
            var tenantId = _tenant.TenantId;

            // Tim balance VISIT con dinh muc (uu tien goi sap het han truoc) — dong logic voi
            // luong check-in cu, nay dat o day de gom ve 1 diem tru duy nhat.
            var visitBalance = await conn.QueryFirstOrDefaultAsync<string?>(
                @"SELECT b.item_ref_id
                  FROM diab_his_pkg_entitlement_balances b
                  JOIN diab_his_pkg_subscriptions s ON s.id = b.subscription_id
                  WHERE s.tenant_id=@tenantId AND s.patient_id=@patientId AND s.status='active'
                    AND s.expiry_date >= CURDATE()
                    AND b.item_type='VISIT' AND b.remaining_quantity > 0
                  ORDER BY s.expiry_date ASC, s.purchase_date ASC, b.id ASC
                  LIMIT 1",
                new { tenantId, patientId = patientGuid.ToString() });

            if (visitBalance == null || !Guid.TryParse(visitBalance, out var visitItemRefId))
                return;

            var branchId = _branch.BranchId;
            var quote = await _packageEntitlement.ConsumeAsync(
                new PackageCoverageRequest(
                    patientGuid, "ENCOUNTER", enc.Id,
                    new[] { new PackageCoverageLineRequest(PackageItemType.VISIT, visitItemRefId, 1) },
                    _user.UserId, branchId > 0 ? branchId : null),
                ct);

            var covered = quote.Lines.FirstOrDefault(l => l.CoveredQuantity > 0);
            if (covered?.SubscriptionId is Guid subId)
            {
                enc.CoveredBySubscriptionId = subId.ToString();
                await _db.SaveChangesAsync(ct);
            }
        }
        catch (PackageBalanceConflictException ex)
        {
            _logger.LogWarning(ex, "PackageEntitlement conflict khi mo kham encounter {Id}, bo qua tru dinh muc lan nay", enc.Id);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Khong the tru dinh muc VISIT khi mo kham encounter {Id}, bo qua (khong chan kham)", enc.Id);
        }
    }
}

// ────────────────────────────────────────────────
// Close
// ────────────────────────────────────────────────
public class CloseEncounterCommandHandler : IRequestHandler<CloseEncounterCommand, Result<bool>>
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;
    private readonly IDapperConnectionFactory _dapper;
    private readonly IFeatureFlagService _featureFlags;

    public CloseEncounterCommandHandler(IApplicationDbContext db, ICurrentUser user, IAuditService audit,
        IDapperConnectionFactory dapper, IFeatureFlagService featureFlags)
    {
        _db = db; _user = user; _audit = audit; _dapper = dapper; _featureFlags = featureFlags;
    }

    public async Task<Result<bool>> Handle(CloseEncounterCommand cmd, CancellationToken ct)
    {
        var enc = await _db.Encounters.FirstOrDefaultAsync(e => e.Id == cmd.EncounterId, ct);
        if (enc is null)
            return Result<bool>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");

        if (!EncounterStatus.CanTransition(enc.Status, EncounterStatus.Done))
            return Result<bool>.Failure("ENCOUNTER_INVALID_TRANSITION",
                $"Không thể đóng lượt khám từ trạng thái {enc.Status}");

        // BM-46: ChiefComplaint co the null neu bac si chua cap nhat —
        // fallback sang ReasonForVisit (nhap luc tiep don) truoc khi bao loi.
        if (string.IsNullOrWhiteSpace(enc.ChiefComplaint))
        {
            if (!string.IsNullOrWhiteSpace(enc.ReasonForVisit))
                enc.ChiefComplaint = enc.ReasonForVisit;
            else
                return Result<bool>.Failure("ENCOUNTER_MISSING_CHIEF_COMPLAINT", "Cần nhập lý do khám chính trước khi đóng");
        }

        var encIdStr = enc.Id.ToString();

        // Mau Benh an ngoai tru: benh an da ky la nguon chan doan (tab Chan doan da an) -> ghi sang luot kham cho XML 4210, bao cao.
        await SyncDiagnosesFromEmrAsync(enc, encIdStr, ct);

        var totalDiag = await _db.EncounterDiagnoses
            .CountAsync(d => d.EncounterId == encIdStr, ct);
        if (totalDiag == 0)
            return Result<bool>.Failure("DIAGNOSIS_REQUIRED", "Chưa có chẩn đoán");

        // G06 - XML 4210 (QD 3176) bat buoc MA_BENH_CHINH duy nhat -> phai co DUNG 1 chan doan chinh
        var primaryCount = await _db.EncounterDiagnoses
            .CountAsync(d => d.EncounterId == encIdStr && d.Type == DiagnosisType.Primary, ct);
        if (primaryCount != 1)
            return Result<bool>.Failure("DIAGNOSIS_PRIMARY_REQUIRED", "Phải chọn đúng 1 chẩn đoán chính");

        // BM-27: yeu cau ky so benh an truoc khi dong luot kham (G03/TT 32-2023).
        // Feature flag "emr.skip_sign_before_close" (mac dinh: false = bat buoc ky so) cho phep
        // tat check nay trong moi truong test/staging khi chua co thiet bi ky so vat ly
        // (USB token / SmartCA). Dat flag = true bang config hoac DB de bo qua ky so.
        // KHONG bat (keep false) o production.
        var skipEmrSign = await _featureFlags.IsEnabledAsync("emr.skip_sign_before_close", ct);
        if (!skipEmrSign)
        {
            var emrSigned = await _db.EmrContents
                .CountAsync(e => e.EncounterId == encIdStr && e.SignedAt != null, ct);
            if (emrSigned == 0)
                return Result<bool>.Failure("EMR_NOT_SIGNED", "Bệnh án cần được ký số trước khi đóng lượt khám");
        }

        var closedAt = DateTime.UtcNow;
        enc.Status = EncounterStatus.Done;
        enc.FinishedAt = closedAt;
        enc.UpdatedBy = _user.UserId;
        // G03 — dong ca => KHOA benh an, moi sua doi ve sau phai qua ban dinh chinh (addendum).
        enc.LockedAt = closedAt;
        enc.LockedBy = _user.UserId;

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("CLOSE", "Encounter", enc.Id.ToString(),
            new { lockedAt = closedAt, locked = true }, ct);

        // Dong luot kham -> ve hang doi chuyen sang "Xong".
        await QueueTicketSync.SyncStatusAsync(
            _dapper, enc.TenantId, enc.PatientId, enc.RoomId, TicketStatus.Done, ct);

        return Result<bool>.Success(true);
    }

    private async Task SyncDiagnosesFromEmrAsync(Encounter enc, string encIdStr, CancellationToken ct)
    {
        var emr = await _db.EmrContents.FirstOrDefaultAsync(e => e.EncounterId == encIdStr && e.SignedAt != null, ct);
        if (emr is null || !EMR.Bv01Fields.IsPrintable(emr.TemplateId)) return;

        var rows = await _db.EncounterDiagnoses.Where(d => d.EncounterId == encIdStr).ToListAsync(ct);
        var (main, secondary) = EMR.Bv01Fields.Diagnoses(emr.StructuredValuesJson, rows.Any(d => d.Type == DiagnosisType.Primary));
        if (main is null && secondary.Count == 0) return;

        var now = DateTime.UtcNow;
        void Touch(EncounterDiagnosis d) { d.UpdatedAt = now; d.UpdatedBy = _user.UserId; }
        EncounterDiagnosis? Find(string code) => rows.FirstOrDefault(d => string.Equals(d.Icd10Code, code, StringComparison.OrdinalIgnoreCase));
        static string Fit(string s) => s.Length > 255 ? s[..255] : s;
        void Add(string code, string name, string type)
        {
            var d = new EncounterDiagnosis
            {
                TenantId = enc.TenantId, EncounterId = encIdStr, Icd10Code = code, Name = Fit(name), Type = type,
                Note = EMR.Bv01Fields.DiagnosisSourceNote, CreatedBy = _user.UserId,
            };
            _db.EncounterDiagnoses.Add(d);
            rows.Add(d);
        }

        if (main is { } m)
        {
            // Chan doan chinh cu khac ma: ha xuong phu, khong xoa
            foreach (var old in rows.Where(d => d.Type == DiagnosisType.Primary && !string.Equals(d.Icd10Code, m.Code, StringComparison.OrdinalIgnoreCase)))
            {
                old.Type = DiagnosisType.Secondary;
                Touch(old);
            }
            if (Find(m.Code) is not { } same) Add(m.Code, m.Name, DiagnosisType.Primary);
            else if (same.Type != DiagnosisType.Primary) { same.Type = DiagnosisType.Primary; Touch(same); }
        }
        foreach (var s in secondary.Where(s => Find(s.Code) is null)) Add(s.Code, s.Name, DiagnosisType.Secondary);

        // Chan doan do chinh benh an ghi sang lan truoc, nay khong con trong benh an -> xoa mem; chan doan bac si tu them giu nguyen
        foreach (var d in rows.Where(d => d.Note == EMR.Bv01Fields.DiagnosisSourceNote && d.Type != DiagnosisType.Primary
                     && secondary.All(s => !string.Equals(s.Code, d.Icd10Code, StringComparison.OrdinalIgnoreCase))))
        {
            d.DeletedAt = now;
            d.DeletedBy = _user.UserId;
        }

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("SYNC_DIAGNOSES_FROM_EMR", "Encounter", encIdStr,
            new { primary = main?.Code, secondary = secondary.Select(s => s.Code).ToArray() }, ct);
    }
}

/// <summary>
/// Dong bo trang thai VE hang doi (diab_his_rcp_queue_tickets) theo LUOT KHAM.
/// ReceptionTicket khong nam trong EF context nen cap nhat truc tiep bang Dapper.
/// Match theo benh nhan + phong (neu biet) + cac trang thai con hoat dong; khong lam
/// fail luong kham neu khong tim thay ve tuong ung (0 dong bi anh huong).
/// </summary>
internal static class QueueTicketSync
{
    public static async Task SyncStatusAsync(
        IDapperConnectionFactory dapper, int tenantId, string patientId, string? roomId,
        string newStatus, CancellationToken ct)
    {
        // Dong bo trang thai ve hang doi tiep don chi la SIDE-EFFECT hien thi (man Tiep don + thong ke).
        // Khong duoc lam hong nghiep vu bat dau/dong luot kham neu buoc dong bo nay loi -> non-fatal.
        try
        {
            using var conn = (IDbConnection)dapper.CreateConnection();
            var now = DateTime.UtcNow;
            // Trang thai nguon hop le: Bat dau kham chi tu Cho/Da goi; Xong thi tu ca Dang kham.
            var fromStatuses = newStatus == TicketStatus.InProgress
                ? new[] { TicketStatus.Waiting, TicketStatus.Called }
                : new[] { TicketStatus.Waiting, TicketStatus.Called, TicketStatus.InProgress };
            var startedAt  = newStatus == TicketStatus.InProgress ? (DateTime?)now : null;
            var finishedAt = newStatus == TicketStatus.Done       ? (DateTime?)now : null;

            await conn.ExecuteAsync(
                @"UPDATE diab_his_rcp_queue_tickets
                  SET status      = @newStatus,
                      started_at  = COALESCE(@startedAt, started_at),
                      finished_at = COALESCE(@finishedAt, finished_at),
                      updated_at  = @now
                  WHERE tenant_id = @tenantId
                    AND patient_id = @patientId
                    AND status IN @fromStatuses
                    AND deleted_at IS NULL
                    AND (@roomId IS NULL OR room_id = @roomId)",
                new { newStatus, startedAt, finishedAt, now, tenantId, patientId, fromStatuses, roomId });
        }
        catch
        {
            // Nuot loi dong bo hang doi (khong chan luong kham). Loi thuc su van duoc log boi middleware neu bubble len.
        }
    }
}

// ────────────────────────────────────────────────
// Chief complaint
// ────────────────────────────────────────────────
public class UpdateChiefComplaintCommandHandler : IRequestHandler<UpdateChiefComplaintCommand, Result<bool>>
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _user;

    public UpdateChiefComplaintCommandHandler(IApplicationDbContext db, ICurrentUser user)
    {
        _db = db; _user = user;
    }

    public async Task<Result<bool>> Handle(UpdateChiefComplaintCommand cmd, CancellationToken ct)
    {
        var enc = await _db.Encounters.FirstOrDefaultAsync(e => e.Id == cmd.EncounterId, ct);
        if (enc is null)
            return Result<bool>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");

        enc.ChiefComplaint = cmd.ChiefComplaint;
        enc.UpdatedBy = _user.UserId;
        await _db.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }
}

// ────────────────────────────────────────────────
// Add Diagnosis
// ────────────────────────────────────────────────
public class AddDiagnosisCommandHandler : IRequestHandler<AddDiagnosisCommand, Result<DiagnosisResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;
    private readonly IDapperConnectionFactory _dapper;

    public AddDiagnosisCommandHandler(IApplicationDbContext db, ITenantProvider tenant,
        ICurrentUser user, IAuditService audit, IDapperConnectionFactory dapper)
    {
        _db = db; _tenant = tenant; _user = user; _audit = audit; _dapper = dapper;
    }

    public async Task<Result<DiagnosisResponse>> Handle(AddDiagnosisCommand cmd, CancellationToken ct)
    {
        var encExists = await _db.Encounters.AnyAsync(e => e.Id == cmd.EncounterId, ct);
        if (!encExists)
            return Result<DiagnosisResponse>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");

        // G06 - chuan hoa loai chan doan: chi chap nhan PRIMARY / SECONDARY
        var diagType = (cmd.Request.Type ?? string.Empty).Trim().ToUpperInvariant();
        if (diagType != DiagnosisType.Primary && diagType != DiagnosisType.Secondary)
            return Result<DiagnosisResponse>.Failure("DIAGNOSIS_TYPE_INVALID",
                "Loại chẩn đoán không hợp lệ (chỉ nhận PRIMARY hoặc SECONDARY)");

        var encKey = cmd.EncounterId.ToString();

        // Khong cho trung ma ICD-10 trong cung 1 luot kham
        var dupCode = await _db.EncounterDiagnoses.AnyAsync(
            d => d.EncounterId == encKey && d.Icd10Code == cmd.Request.Icd10Code, ct);
        if (dupCode)
            return Result<DiagnosisResponse>.Failure("DIAGNOSIS_DUPLICATED",
                $"Mã ICD-10 {cmd.Request.Icd10Code} đã có trong lượt khám này");

        // G06 - bat buoc DUNG 1 chan doan chinh: them mot PRIMARY moi thi ha cap PRIMARY cu thanh SECONDARY
        List<EncounterDiagnosis> demoted = new();
        if (diagType == DiagnosisType.Primary)
        {
            demoted = await _db.EncounterDiagnoses
                .Where(d => d.EncounterId == encKey && d.Type == DiagnosisType.Primary)
                .ToListAsync(ct);
            foreach (var old in demoted)
            {
                old.Type = DiagnosisType.Secondary;
                old.UpdatedAt = DateTime.UtcNow;
                old.UpdatedBy = _user.UserId;
            }
        }

        // Tra ten benh tu tu dien ICD-10 (uu tien dict, fallback ref, cuoi cung dung ma)
        using var conn = (IDbConnection)_dapper.CreateConnection();
        var icdName = await conn.QueryFirstOrDefaultAsync<string?>(
            @"SELECT name FROM (
                  SELECT 1 AS pri, name_vi AS name FROM diab_his_dict_icd10 WHERE code = @code AND name_vi <> ''
                  UNION ALL
                  SELECT 2 AS pri, name_vi AS name FROM diab_his_ref_icd10  WHERE code = @code AND name_vi <> ''
              ) t ORDER BY pri LIMIT 1",
            new { code = cmd.Request.Icd10Code });
        if (string.IsNullOrWhiteSpace(icdName))
            icdName = cmd.Request.Icd10Code;
        var now = DateTime.UtcNow;
        var diagnosis = new EncounterDiagnosis
        {
            Id = Guid.NewGuid(),
            TenantId = _tenant.TenantId,
            EncounterId = cmd.EncounterId.ToString(),
            Icd10Code = cmd.Request.Icd10Code,
            Name = icdName,
            Type = diagType,
            Note = cmd.Request.Note,
            CreatedAt = now,
            CreatedBy = _user.UserId,
            UpdatedAt = now
        };

        _db.EncounterDiagnoses.Add(diagnosis);
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("ADD_DIAGNOSIS", "Encounter", cmd.EncounterId.ToString(),
            new
            {
                icd10Code = cmd.Request.Icd10Code,
                type = diagType,
                demotedToSecondary = demoted.Select(d => d.Icd10Code).ToArray()
            }, ct);

        return Result<DiagnosisResponse>.Success(new DiagnosisResponse(
            diagnosis.Id, diagnosis.Icd10Code, icdName, diagnosis.Type, diagnosis.Note, now));
    }
}

// ────────────────────────────────────────────────
// Remove Diagnosis
// ────────────────────────────────────────────────
public class RemoveDiagnosisCommandHandler : IRequestHandler<RemoveDiagnosisCommand, Result<bool>>
{
    private readonly IApplicationDbContext _db;

    public RemoveDiagnosisCommandHandler(IApplicationDbContext db) => _db = db;

    public async Task<Result<bool>> Handle(RemoveDiagnosisCommand cmd, CancellationToken ct)
    {
        var diagnosis = await _db.EncounterDiagnoses
            .FirstOrDefaultAsync(d => d.Id == cmd.DiagnosisId && d.EncounterId == cmd.EncounterId.ToString(), ct);

        if (diagnosis is null)
            return Result<bool>.Failure("DIAGNOSIS_NOT_FOUND", "Không tìm thấy chẩn đoán");

        diagnosis.DeletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }
}

// ────────────────────────────────────────────────
// BM-61: cong lam sang — vai tro thieu quyen (emr.read / vital_sign.read) khong duoc nhan
// du lieu lam sang (chan doan / sinh hieu / EMR) trong chi tiet luot kham.
// ────────────────────────────────────────────────
public static class EncounterClinicalGate
{
    /// <summary>Tra ve danh sach goc neu co quyen, nguoc lai tra ve danh sach rong.</summary>
    public static IReadOnlyList<T> GateList<T>(bool canRead, IReadOnlyList<T> value)
        => canRead ? value : Array.Empty<T>();

    /// <summary>Tra ve gia tri goc neu co quyen, nguoc lai tra ve null.</summary>
    public static T? GateRef<T>(bool canRead, T? value) where T : class
        => canRead ? value : null;
}

// ────────────────────────────────────────────────
// Get Detail
// ────────────────────────────────────────────────
public class GetEncounterDetailQueryHandler : IRequestHandler<GetEncounterDetailQuery, Result<EncounterDetailResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;
    private readonly IDapperConnectionFactory _dapperDb;
    private readonly IPermissionChecker _permissions;

    public GetEncounterDetailQueryHandler(IApplicationDbContext db, ITenantProvider tenant,
        ICurrentUser user, IAuditService audit, IDapperConnectionFactory dapperDb,
        IPermissionChecker permissions)
    {
        _db = db; _tenant = tenant; _user = user; _audit = audit; _dapperDb = dapperDb;
        _permissions = permissions;
    }

    public async Task<Result<EncounterDetailResponse>> Handle(GetEncounterDetailQuery query, CancellationToken ct)
    {
        var enc = await _db.Encounters.AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == query.EncounterId, ct);

        if (enc is null)
            return Result<EncounterDetailResponse>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");

        // HIS-002: bac si khong mo duoc luot kham da phan cho bac si KHAC (luot chua phan bac si
        // thi moi bac si deu mo duoc). Admin khong bi chan. Ghi audit lan truy cap bi tu choi.
        if (!EncounterDoctorScope.CanDoctorView(_user.RoleCodes, _user.Roles, _user.UserId, enc.DoctorId))
        {
            await _audit.LogAsync("ACCESS_DENIED", "Encounter", enc.Id.ToString(),
                new { reason = "ENCOUNTER_OTHER_DOCTOR", doctorId = enc.DoctorId }, ct);
            return Result<EncounterDetailResponse>.Failure("ENCOUNTER_FORBIDDEN",
                "Lượt khám này đã được phân cho bác sĩ khác, bạn không có quyền xem.");
        }

        // P0-01: ghi nhat ky truy cap (doc) benh an - yeu cau tuan thu TT 13/2025/TT-BYT
        await _audit.LogAsync(AuditAction.View, "Encounter", enc.Id.ToString(), null, ct);

        var helper = new CreateEncounterCommandHandler(_db, _tenant, _user, _audit, _dapperDb);
        var base_ = await helper.BuildEncounterResponse(enc, ct);

        var encIdStr = enc.Id.ToString();

        var diags = await _db.EncounterDiagnoses.AsNoTracking()
            .Where(d => d.EncounterId == encIdStr)
            .OrderBy(d => d.CreatedAt)
            .Select(d => new DiagnosisResponse(d.Id, d.Icd10Code, d.Name, d.Type, d.Note, d.CreatedAt))
            .ToListAsync(ct);

        var latestVital = await _db.VitalSigns.AsNoTracking()
            .Where(v => v.EncounterId == encIdStr)
            .OrderByDescending(v => v.RecordedAt)
            .FirstOrDefaultAsync(ct);

        // BM-115: neu luot kham hien tai chua co sinh hieu (vd do o tiep don thuoc mot
        // encounter check-in khac), hien sinh hieu moi nhat cua benh nhan de bac si thay ngay
        // o profile ma khong phai bam "Xem tat ca". Pham vi benh nhan dong nhat voi lich su sinh hieu.
        if (latestVital is null)
        {
            latestVital = await _db.VitalSigns.AsNoTracking()
                .Where(v => v.PatientId == enc.PatientId)
                .OrderByDescending(v => v.RecordedAt)
                .FirstOrDefaultAsync(ct);
        }

        var emrRow = await _db.EmrContents.AsNoTracking()
            .FirstOrDefaultAsync(e => e.EncounterId == encIdStr, ct);

        EmrSummaryDto? emrSummary = emrRow is null ? null
            : new EmrSummaryDto(emrRow.Id, emrRow.SignedAt, emrRow.Version);

        // BM-61: vai tro thieu quyen lam sang (vd Le tan chi co encounter.read, khong co emr.read/
        // vital_sign.read) KHONG duoc nhan du lieu lam sang. May chu bo chan doan + sinh hieu + EMR
        // khoi response cho cac vai tro nay (truoc day van tra ve -> lo du lieu lam sang).
        var canReadEmr = _permissions.HasPermission("emr.read");
        var canReadVital = _permissions.HasPermission("vital_sign.read");

        var diagsOut = EncounterClinicalGate.GateList(canReadEmr, diags.AsReadOnly());
        var vitalOut = EncounterClinicalGate.GateRef(canReadVital, latestVital);
        var emrOut = EncounterClinicalGate.GateRef(canReadEmr, emrSummary);

        return Result<EncounterDetailResponse>.Success(new EncounterDetailResponse(
            base_.Id, base_.TenantId, base_.PatientId, base_.PatientSummary,
            base_.RoomId, base_.RoomName, base_.DoctorId, base_.DoctorName,
            base_.EncounterType, base_.ReasonForVisit, base_.ChiefComplaint,
            base_.Status, base_.StartedAt, base_.FinishedAt, base_.AlertOver12h,
            diagsOut, vitalOut, base_.HasEmrSigned, base_.HasPrescription, base_.CreatedAt,
            Array.Empty<object>(), Array.Empty<object>(), Array.Empty<object>(), Array.Empty<object>(),
            emrOut));
    }
}

// ────────────────────────────────────────────────
// List Encounters
// ────────────────────────────────────────────────
public class ListEncountersQueryHandler : IRequestHandler<ListEncountersQuery, Result<PagedResult<EncounterResponse>>>
{
    // BM-07 (tiep, Lark 2026-09-16): DateFrom/DateTo la ngay lich theo gio VN (FE gui
    // format(new Date(), "yyyy-MM-dd") tu gio dia phuong nguoi dung khi bam "Dang kham
    // hom nay"), nhung CreatedAt luu DateTime.UtcNow (UTC). So sanh truc tiep se lech 7h:
    // benh nhan check-in sau 17:00 UTC (tuc sau 00:00 hom sau theo VN) van con la "hom
    // nay" theo VN nhung CreatedAt (UTC) da la ngay hom truoc -> bi loc mat. Quy doi bien
    // ngay VN sang UTC truoc khi so sanh (giong pattern VnOffset trong DoctorDutyChecker).
    private static readonly TimeSpan VnOffset = TimeSpan.FromHours(7);

    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;
    private readonly IDapperConnectionFactory _dapperDb;

    public ListEncountersQueryHandler(IApplicationDbContext db, ITenantProvider tenant,
        ICurrentUser user, IAuditService audit, IDapperConnectionFactory dapperDb)
    {
        _db = db; _tenant = tenant; _user = user; _audit = audit; _dapperDb = dapperDb;
    }

    public async Task<Result<PagedResult<EncounterResponse>>> Handle(ListEncountersQuery q, CancellationToken ct)
    {
        var query = _db.Encounters.AsNoTracking();

        if (!string.IsNullOrEmpty(q.PatientId)) query = query.Where(e => e.PatientId == q.PatientId);

        // HIS-002: bac si chi xem luot cua minh (+ luot dang cho chua phan bac si). Enforce o BE,
        // khong tin doctor_id tu client.
        if (EncounterDoctorScope.IsDoctorOnly(_user.RoleCodes, _user.Roles) && _user.UserId.HasValue)
        {
            var me = _user.UserId.Value.ToString();
            query = query.Where(e => e.DoctorId == me || (e.DoctorId == null && e.Status == "WAITING"));
        }
        else if (!string.IsNullOrEmpty(q.DoctorId))
        {
            query = query.Where(e => e.DoctorId == q.DoctorId);
        }

        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            var term = q.Q.Trim();
            // Patient.Id la Guid, Encounter.PatientId la chuoi -> lay danh sach id roi loc (gioi han 500).
            var patientIds = (await _db.Patients.AsNoTracking()
                    .Where(p => p.FullName.Contains(term))
                    .Select(p => p.Id)
                    .Take(500)
                    .ToListAsync(ct))
                .Select(id => id.ToString())
                .ToList();
            query = query.Where(e => patientIds.Contains(e.PatientId));
        }
        if (!string.IsNullOrEmpty(q.RoomId))    query = query.Where(e => e.RoomId == q.RoomId);
        // BUG-11: ho tro loc nhieu trang thai (CSV, vd "WAITING,IN_PROGRESS") de hang cho
        // Dieu duong khong lam mat benh nhan da chuyen sang "Dang kham". Van tuong thich 1 gia tri.
        if (!string.IsNullOrEmpty(q.Status))
        {
            var statuses = q.Status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (statuses.Length == 1) query = query.Where(e => e.Status == statuses[0]);
            else if (statuses.Length > 1) query = query.Where(e => statuses.Contains(e.Status));
        }
        if (!string.IsNullOrEmpty(q.EncounterType)) query = query.Where(e => e.EncounterType == q.EncounterType);
        if (q.DateFrom.HasValue)
        {
            var from = q.DateFrom.Value.ToDateTime(TimeOnly.MinValue) - VnOffset;
            query = query.Where(e => e.CreatedAt >= from);
        }
        if (q.DateTo.HasValue)
        {
            var to = q.DateTo.Value.ToDateTime(TimeOnly.MaxValue) - VnOffset;
            query = query.Where(e => e.CreatedAt <= to);
        }

        var total = await query.CountAsync(ct);
        var offset = (q.Page - 1) * q.PageSize;
        var encounters = await query.OrderByDescending(e => e.CreatedAt)
            .Skip(offset).Take(q.PageSize).ToListAsync(ct);

        var helper = new CreateEncounterCommandHandler(_db, _tenant, _user, _audit, _dapperDb);
        var items = new List<EncounterResponse>();
        foreach (var enc in encounters)
            items.Add(await helper.BuildEncounterResponse(enc, ct));

        return Result<PagedResult<EncounterResponse>>.Success(
            new PagedResult<EncounterResponse>(items, q.Page, q.PageSize, total));
    }
}

// ────────────────────────────────────────────────
// Timeline
// ────────────────────────────────────────────────
public class GetEncounterTimelineQueryHandler : IRequestHandler<GetEncounterTimelineQuery, Result<IReadOnlyList<TimelineEventDto>>>
{
    private readonly IApplicationDbContext _db;

    public GetEncounterTimelineQueryHandler(IApplicationDbContext db) => _db = db;

    public async Task<Result<IReadOnlyList<TimelineEventDto>>> Handle(GetEncounterTimelineQuery q, CancellationToken ct)
    {
        var eidStr = q.EncounterId.ToString();
        var events = new List<TimelineEventDto>();

        var vitals = await _db.VitalSigns.AsNoTracking()
            .Where(v => v.EncounterId == eidStr)
            .OrderBy(v => v.RecordedAt)
            .ToListAsync(ct);

        foreach (var v in vitals)
            events.Add(new TimelineEventDto(v.RecordedAt, "VITAL", null, null,
                v.Id, $"Sinh hiệu: HR={v.HeartRateBpm} BP={v.BpSystolic}/{v.BpDiastolic}", null));

        var emr = await _db.EmrContents.AsNoTracking()
            .FirstOrDefaultAsync(e => e.EncounterId == eidStr, ct);
        if (emr != null)
        {
            var evType = emr.SignedAt.HasValue ? "EMR_SIGNED" : "EMR_SAVED";
            events.Add(new TimelineEventDto(emr.UpdatedAt, evType, null, null,
                emr.Id, $"Bệnh án v{emr.Version}", null));
        }

        events.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));
        return Result<IReadOnlyList<TimelineEventDto>>.Success(events.AsReadOnly());
    }
}

// ────────────────────────────────────────────────
// Over 12h Alerts
// ────────────────────────────────────────────────
public class GetOver12hAlertsQueryHandler : IRequestHandler<GetOver12hAlertsQuery, Result<IReadOnlyList<Over12hAlertDto>>>
{
    private readonly IApplicationDbContext _db;

    public GetOver12hAlertsQueryHandler(IApplicationDbContext db) => _db = db;

    public async Task<Result<IReadOnlyList<Over12hAlertDto>>> Handle(GetOver12hAlertsQuery q, CancellationToken ct)
    {
        var cutoff = DateTime.UtcNow.AddHours(-12);

        var encounters = await _db.Encounters.AsNoTracking()
            .Where(e => e.Status == EncounterStatus.InProgress
                && e.StartedAt.HasValue && e.StartedAt.Value < cutoff)
            .ToListAsync(ct);

        var result = encounters.Select(e =>
        {
            var started = e.StartedAt!.Value;
            return new Over12hAlertDto(e.Id, "", null, started,
                (DateTime.UtcNow - started).TotalHours, null);
        }).ToList();

        return Result<IReadOnlyList<Over12hAlertDto>>.Success(result.AsReadOnly());
    }
}
