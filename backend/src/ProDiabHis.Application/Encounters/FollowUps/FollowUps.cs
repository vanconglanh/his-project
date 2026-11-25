using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Common.Interfaces;

namespace ProDiabHis.Application.Encounters.FollowUps;

/// <summary>Trang thai hen tai kham. Saved=false: chua luu lan nao, dang la gia tri mac dinh.</summary>
public record FollowUpState(bool IsEnabled, int Days, DateOnly Date, string? Content, bool DaysAuto,
    bool DaysManual, bool HasDrugs, bool Saved, int? AppointmentId, DateTime? UpdatedAt)
{
    public DateOnly FollowUpDate => Date;
}

public record FollowUpRequest(bool IsEnabled, int? Days, DateOnly? FollowUpDate, bool DaysManual, string? Content);

public interface IFollowUpService
{
    Task<FollowUpState?> GetEffectiveAsync(Guid encounterId, CancellationToken ct);
    /// <summary>Toa thuoc vua luu: cap nhat so ngay tu dong va lich hen neu bac si chua tu sua.</summary>
    Task SyncAsync(Guid encounterId, CancellationToken ct);
    /// <summary>Luu hen mac dinh khi chua co (dich vu chi dinh truoc gan voi tai kham).</summary>
    Task EnsureSavedAsync(Guid encounterId, CancellationToken ct);
    Task<Result<FollowUpState>> SaveAsync(Guid encounterId, FollowUpRequest request, CancellationToken ct);
}

public static class FollowUpRules
{
    public const int DefaultDays = 30;
    public const int MaxDays = 730;

    /// <summary>Chu nhat nghi: doi sang thu Hai.</summary>
    public static DateOnly SkipSunday(DateOnly d) => d.DayOfWeek == DayOfWeek.Sunday ? d.AddDays(1) : d;

    public static DateOnly DateFor(DateOnly visit, int days) => SkipSunday(visit.AddDays(days));

    public static int AutoDays(int? drugDays) => Math.Min(drugDays is > 0 ? drugDays.Value : DefaultDays, MaxDays);

    public static DateOnly VnDate(DateTime utc) => DateOnly.FromDateTime(utc.AddHours(7));

    /// <summary>Lich hen chi co ngay: ghi 08:00 gio VN (luu UTC).</summary>
    public static DateTime AppointmentAtUtc(DateOnly d) => d.ToDateTime(new TimeOnly(1, 0), DateTimeKind.Utc);
}

public class FollowUpService : IFollowUpService
{
    private readonly IDapperConnectionFactory _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;

    public FollowUpService(IDapperConnectionFactory db, ITenantProvider tenant, ICurrentUser user, IAuditService audit)
    { _db = db; _tenant = tenant; _user = user; _audit = audit; }

    private class Enc
    {
        public string PatientId { get; set; } = "";
        public string? DoctorId { get; set; }
        public int? BranchId { get; set; }
        public string Status { get; set; } = "";
        public DateTime VisitAt { get; set; }
    }

    private class Row
    {
        public bool IsEnabled { get; set; }
        public int Days { get; set; }
        public bool DaysManual { get; set; }
        public DateTime FollowUpDate { get; set; }
        public string? Content { get; set; }
        public int? AppointmentId { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    private Task<Enc?> LoadEncounter(IDbConnection conn, Guid id, IDbTransaction? tx = null, bool forUpdate = false) =>
        conn.QueryFirstOrDefaultAsync<Enc?>(@"
            SELECT patient_id AS PatientId, doctor_id AS DoctorId, branch_id AS BranchId, status AS Status,
                   COALESCE(started_at, created_at) AS VisitAt
            FROM diab_his_enc_encounters
            WHERE id = @id AND tenant_id = @t AND deleted_at IS NULL" + (forUpdate ? " FOR UPDATE" : ""),
            new { id = id.ToString(), t = _tenant.TenantId }, tx);

    private Task<Row?> LoadRow(IDbConnection conn, Guid id, IDbTransaction? tx = null) =>
        conn.QueryFirstOrDefaultAsync<Row?>(@"
            SELECT is_enabled AS IsEnabled, days AS Days, days_manual AS DaysManual, follow_up_date AS FollowUpDate,
                   content AS Content, appointment_id AS AppointmentId, updated_at AS UpdatedAt
            FROM diab_his_enc_follow_ups
            WHERE encounter_id = @id AND tenant_id = @t AND deleted_at IS NULL",
            new { id = id.ToString(), t = _tenant.TenantId }, tx);

    /// <summary>So ngay dung lon nhat cua cac toa da luu; null = chua co thuoc.</summary>
    private Task<int?> MaxDrugDays(IDbConnection conn, Guid id, IDbTransaction? tx = null) =>
        conn.ExecuteScalarAsync<int?>(@"
            SELECT MAX(i.duration_days)
            FROM diab_his_pha_prescriptions p
            JOIN diab_his_pha_prescription_items i ON i.prescription_id = p.id AND i.tenant_id = p.tenant_id
            WHERE p.encounter_id = @id AND p.tenant_id = @t AND p.deleted_at IS NULL AND i.deleted_at IS NULL
              AND p.status NOT LIKE 'CANCEL%' AND i.duration_days > 0",
            new { id = id.ToString(), t = _tenant.TenantId }, tx);

    private static FollowUpState Compute(Enc enc, Row? row, int? drugDays)
    {
        // Bac si tu sua, hoac luot kham da ket thuc: giu dung ngay da luu, khong tu doi theo toa
        if (row is not null && (row.DaysManual || enc.Status == "DONE"))
            return new FollowUpState(row.IsEnabled, row.Days, DateOnly.FromDateTime(row.FollowUpDate), row.Content,
                !row.DaysManual && drugDays is > 0, row.DaysManual, drugDays is > 0, true, row.AppointmentId, row.UpdatedAt);
        var days = FollowUpRules.AutoDays(drugDays);
        return new FollowUpState(row?.IsEnabled ?? true, days, FollowUpRules.DateFor(FollowUpRules.VnDate(enc.VisitAt), days),
            row?.Content, drugDays is > 0, false, drugDays is > 0, row is not null, row?.AppointmentId, row?.UpdatedAt);
    }

    public async Task<FollowUpState?> GetEffectiveAsync(Guid encounterId, CancellationToken ct)
    {
        using var conn = _db.CreateConnection();
        var enc = await LoadEncounter(conn, encounterId);
        if (enc is null) return null;
        return Compute(enc, await LoadRow(conn, encounterId), await MaxDrugDays(conn, encounterId));
    }

    public async Task SyncAsync(Guid encounterId, CancellationToken ct)
    {
        using var conn = _db.CreateConnection();
        var enc = await LoadEncounter(conn, encounterId);
        var row = enc is null ? null : await LoadRow(conn, encounterId);
        if (enc is null || row is null || row.DaysManual || enc.Status == "DONE") return;
        await Write(encounterId, new FollowUpRequest(row.IsEnabled, null, null, false, row.Content), ct);
    }

    public async Task EnsureSavedAsync(Guid encounterId, CancellationToken ct)
    {
        var s = await GetEffectiveAsync(encounterId, ct);
        if (s is { Saved: false }) await Write(encounterId, new FollowUpRequest(true, null, null, false, null), ct);
    }

    public async Task<Result<FollowUpState>> SaveAsync(Guid encounterId, FollowUpRequest req, CancellationToken ct)
    {
        using (var conn = _db.CreateConnection())
        {
            var enc = await LoadEncounter(conn, encounterId);
            if (enc is null) return Result<FollowUpState>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");
            if (enc.Status != "IN_PROGRESS")
                return Result<FollowUpState>.Failure("ENCOUNTER_NOT_IN_PROGRESS", "Chỉ sửa được hẹn tái khám khi lượt khám đang khám");
            var isAdmin = _user.Roles.Any(r => r.Contains("admin", StringComparison.OrdinalIgnoreCase) || r.Contains("Quản trị", StringComparison.Ordinal));
            if (!isAdmin && !string.IsNullOrEmpty(enc.DoctorId) && _user.UserId.HasValue
                && !string.Equals(enc.DoctorId, _user.UserId.Value.ToString(), StringComparison.OrdinalIgnoreCase))
                return Result<FollowUpState>.Failure("FORBIDDEN", "Bạn không có quyền sửa hẹn tái khám của bác sĩ khác");
            if (req.IsEnabled && req.DaysManual)
            {
                var visit = FollowUpRules.VnDate(enc.VisitAt);
                var days = req.FollowUpDate is { } d ? d.DayNumber - visit.DayNumber : req.Days ?? 0;
                if (days < 1 || days > FollowUpRules.MaxDays)
                    return Result<FollowUpState>.Failure("VALIDATION_ERROR", $"Số ngày tái khám phải từ 1 đến {FollowUpRules.MaxDays}");
            }
            if (req.Content?.Length > 2000)
                return Result<FollowUpState>.Failure("VALIDATION_ERROR", "Nội dung tái khám tối đa 2000 ký tự");
        }
        return await Write(encounterId, req, ct);
    }

    private async Task<Result<FollowUpState>> Write(Guid encounterId, FollowUpRequest req, CancellationToken ct)
    {
        using var conn = _db.CreateConnection();
        if (conn.State != ConnectionState.Open) conn.Open();
        using var tx = conn.BeginTransaction();
        // Khoa dong luot kham: 2 lan luu song song khong tao 2 lich hen
        var enc = await LoadEncounter(conn, encounterId, tx, forUpdate: true);
        if (enc is null) return Result<FollowUpState>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");
        var row = await LoadRow(conn, encounterId, tx);
        var drugDays = await MaxDrugDays(conn, encounterId, tx);
        var visit = FollowUpRules.VnDate(enc.VisitAt);

        int days;
        DateOnly date;
        var manual = req.DaysManual;
        if (!req.IsEnabled && row is not null)
        {
            // Tat hen: giu so ngay da chon de bat lai
            days = row.Days;
            date = DateOnly.FromDateTime(row.FollowUpDate);
            manual = row.DaysManual;
        }
        else if (manual && req.FollowUpDate is { } picked)
        {
            date = FollowUpRules.SkipSunday(picked);
            days = date.DayNumber - visit.DayNumber;
        }
        else if (manual && req.Days is { } n)
        {
            days = n;
            date = FollowUpRules.DateFor(visit, n);
        }
        else
        {
            manual = false;
            days = FollowUpRules.AutoDays(drugDays);
            date = FollowUpRules.DateFor(visit, days);
        }

        var content = string.IsNullOrWhiteSpace(req.Content) ? null : req.Content.Trim();
        var apptId = await SyncAppointment(conn, tx, enc, row, req.IsEnabled, date, content);
        var uid = _user.UserId?.ToString();
        await conn.ExecuteAsync(@"
            INSERT INTO diab_his_enc_follow_ups
                (tenant_id, branch_id, encounter_id, is_enabled, days, days_manual, follow_up_date, content, appointment_id, created_by, updated_by)
            VALUES (@t, @b, @e, @on, @days, @manual, @date, @content, @apptId, @uid, @uid)
            ON DUPLICATE KEY UPDATE is_enabled = @on, days = @days, days_manual = @manual, follow_up_date = @date,
                content = @content, appointment_id = @apptId, updated_by = @uid, updated_at = NOW(), deleted_at = NULL",
            new
            {
                t = _tenant.TenantId, b = enc.BranchId, e = encounterId.ToString(), on = req.IsEnabled, days, manual,
                date = date.ToDateTime(TimeOnly.MinValue), content, apptId, uid
            }, tx);
        var saved = await LoadRow(conn, encounterId, tx);
        tx.Commit();
        await _audit.LogAsync(row is null ? "CREATE" : "UPDATE", "EncounterFollowUp", encounterId.ToString(),
            new { req.IsEnabled, days, date = date.ToString("yyyy-MM-dd"), appointmentId = apptId }, ct);
        return Result<FollowUpState>.Success(Compute(enc, saved, drugDays));
    }

    /// <summary>Mot luot kham co toi da 1 lich hen do tab nay tao. Lich da tiep don thi khong dong vao.</summary>
    private async Task<int?> SyncAppointment(IDbConnection conn, IDbTransaction tx, Enc enc, Row? row, bool on, DateOnly date, string? content)
    {
        var t = _tenant.TenantId;
        var at = FollowUpRules.AppointmentAtUtc(date);
        var now = DateTime.UtcNow;
        if (row?.AppointmentId is { } id)
        {
            if (!on)
            {
                await conn.ExecuteAsync(@"UPDATE diab_his_sch_appointments SET status = 'CANCELLED', updated_at = @now
                    WHERE id = @id AND tenant_id = @t AND status IN ('PENDING','CONFIRMED')", new { id, t, now }, tx);
                return null;
            }
            // Doi ngay thi nhac lai theo ngay moi; le tan da chinh gio trong cung ngay thi giu gio
            var exists = await conn.ExecuteScalarAsync<int>(@"SELECT COUNT(*) FROM diab_his_sch_appointments
                WHERE id = @id AND tenant_id = @t AND status IN ('PENDING','CONFIRMED','CHECKED_IN') AND deleted_at IS NULL", new { id, t }, tx);
            if (exists > 0)
            {
                await conn.ExecuteAsync(@"
                    UPDATE diab_his_sch_appointments
                    SET reminder_sent_at = IF(DATE(DATE_ADD(appointment_at, INTERVAL 7 HOUR)) = @day, reminder_sent_at, NULL),
                        appointment_at = IF(DATE(DATE_ADD(appointment_at, INTERVAL 7 HOUR)) = @day, appointment_at, @at),
                        note = @content, updated_at = @now
                    WHERE id = @id AND tenant_id = @t AND status IN ('PENDING','CONFIRMED')",
                    new { id, t, at, day = date.ToDateTime(TimeOnly.MinValue), content, now }, tx);
                return id;
            }
        }
        if (!on) return null;
        return await conn.ExecuteScalarAsync<int>(@"
            INSERT INTO diab_his_sch_appointments
                (tenant_id, branch_id, patient_ref, doctor_ref, appointment_at, duration_minutes, status, source, note, created_at, updated_at)
            VALUES (@t, @b, @p, @d, @at, 30, 'PENDING', 'WALK_IN', @content, @now, @now);
            SELECT LAST_INSERT_ID();",
            new { t, b = enc.BranchId, p = enc.PatientId, d = enc.DoctorId, at, content, now }, tx);
    }
}

public record GetFollowUpQuery(Guid EncounterId) : IRequest<Result<FollowUpState>>;

public record SaveFollowUpCommand(Guid EncounterId, FollowUpRequest Request)
    : IRequest<Result<FollowUpState>>, IEncounterScopedCommand;

public class GetFollowUpQueryHandler : IRequestHandler<GetFollowUpQuery, Result<FollowUpState>>
{
    private readonly IFollowUpService _svc;
    public GetFollowUpQueryHandler(IFollowUpService svc) => _svc = svc;

    public async Task<Result<FollowUpState>> Handle(GetFollowUpQuery q, CancellationToken ct)
    {
        var s = await _svc.GetEffectiveAsync(q.EncounterId, ct);
        return s is null
            ? Result<FollowUpState>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám")
            : Result<FollowUpState>.Success(s);
    }
}

public class SaveFollowUpCommandHandler : IRequestHandler<SaveFollowUpCommand, Result<FollowUpState>>
{
    private readonly IFollowUpService _svc;
    public SaveFollowUpCommandHandler(IFollowUpService svc) => _svc = svc;

    public Task<Result<FollowUpState>> Handle(SaveFollowUpCommand c, CancellationToken ct) => _svc.SaveAsync(c.EncounterId, c.Request, ct);
}
