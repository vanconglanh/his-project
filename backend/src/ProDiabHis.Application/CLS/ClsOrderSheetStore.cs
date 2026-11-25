using System.Data;
using Dapper;
using Microsoft.Extensions.Logging;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Common.Interfaces;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.CLS;

internal class SheetOrderRow
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Modality { get; set; }
    public int Quantity { get; set; }
    public string? Note { get; set; }
    public decimal UnitPrice { get; set; }
    public bool IsFree { get; set; }
    public string Status { get; set; } = "";
    public string? RoundId { get; set; }
    public int? RoundNo { get; set; }
    public string? RoundStatus { get; set; }
    public string? PaymentStatus { get; set; }
    public bool HasResult { get; set; }

    public string? LockReason => ClsOrderSheetRules.LockReason(Status, HasResult, RoundStatus, PaymentStatus);
}

internal class PlannedRow
{
    public string Id { get; set; } = "";
    public string EncounterId { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int Quantity { get; set; }
    public string? Note { get; set; }
    public bool IsFree { get; set; }
    public string Mode { get; set; } = "";
    public DateTime? PlannedDate { get; set; }
    public string? Modality { get; set; }
    public decimal UnitPrice { get; set; }

    public PlannedServiceResponse ToResponse(DateOnly? followUpDate)
    {
        var (key, name) = ClsOrderSheetRules.Group(Kind, Modality);
        var date = Mode == PlannedServiceMode.FollowUp
            ? followUpDate
            : PlannedDate.HasValue ? DateOnly.FromDateTime(PlannedDate.Value) : null;
        return new PlannedServiceResponse(Guid.Parse(Id), Guid.Parse(EncounterId), Kind, Code, Name, key, name,
            Quantity, Note, UnitPrice, IsFree, Mode, date);
    }
}

/// <summary>Doc/ghi bang chi dinh. MOI cau SQL deu loc tenant_id.</summary>
public class ClsOrderSheetStore
{
    private readonly IDapperConnectionFactory _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;
    private readonly IPackageEntitlementService _package;
    private readonly ILogger<ClsOrderSheetStore> _logger;

    public ClsOrderSheetStore(IDapperConnectionFactory db, ITenantProvider tenant, ICurrentUser user,
        IAuditService audit, IPackageEntitlementService package, ILogger<ClsOrderSheetStore> logger)
    { _db = db; _tenant = tenant; _user = user; _audit = audit; _package = package; _logger = logger; }

    private const string PlannedSelect = @"
        SELECT p.id AS Id, p.encounter_id AS EncounterId, p.kind AS Kind, p.code AS Code, p.name AS Name,
               p.quantity AS Quantity, p.note AS Note, p.is_free AS IsFree, p.mode AS Mode,
               p.planned_date AS PlannedDate, r.modality AS Modality,
               COALESCE(CASE WHEN p.kind='LAB' THEN l.default_price ELSE r.default_price END, 0) AS UnitPrice
        FROM diab_his_enc_planned_services p
        LEFT JOIN diab_his_dict_lab_tests l ON p.kind='LAB' AND l.code = p.code
        LEFT JOIN diab_his_dict_rad_procedures r ON p.kind='RAD' AND r.code = p.code
        WHERE p.tenant_id=@TId AND p.deleted_at IS NULL AND p.status='PLANNED'";

    internal async Task<(string Id, string PatientId)?> FindEncounterAsync(Guid encounterId)
    {
        using var conn = _db.CreateConnection();
        var row = await conn.QueryFirstOrDefaultAsync<dynamic>(
            "SELECT id, patient_id FROM diab_his_enc_encounters WHERE id=@Id AND tenant_id=@TId AND deleted_at IS NULL",
            new { Id = encounterId.ToString(), TId = _tenant.TenantId });
        return row is null ? null : ((string)row.id, (string)row.patient_id);
    }

    internal async Task<List<SheetOrderRow>> LoadOrdersAsync(Guid encounterId)
    {
        using var conn = _db.CreateConnection();
        return await LoadOrdersAsync(conn, encounterId.ToString(), null);
    }

    private async Task<List<SheetOrderRow>> LoadOrdersAsync(IDbConnection conn, string encId, IDbTransaction? tx)
    {
        var lockSql = tx is null ? "" : " FOR UPDATE";
        // 2 cau rieng (khong UNION) de khoa dong duoc khi nam trong transaction
        var labs = await conn.QueryAsync<SheetOrderRow>($@"
            SELECT o.id AS Id, 'LAB' AS Kind, o.test_code AS Code, o.test_name AS Name, NULL AS Modality,
                   o.quantity AS Quantity, o.note AS Note, COALESCE(d.default_price,0) AS UnitPrice, o.is_free AS IsFree,
                   o.status AS Status, o.round_id AS RoundId, r.round_no AS RoundNo, r.status AS RoundStatus,
                   r.payment_status AS PaymentStatus,
                   EXISTS (SELECT 1 FROM diab_his_lab_results x WHERE x.tenant_id=o.tenant_id AND x.lab_order_id=o.id) AS HasResult
            FROM {ClsRoundSql.LabTable} o
            LEFT JOIN diab_his_dict_lab_tests d ON d.code = o.test_code
            LEFT JOIN {ClsRoundSql.RoundTable} r ON r.id=o.round_id AND r.tenant_id=o.tenant_id
            WHERE o.tenant_id=@TId AND o.encounter_id=@EId AND o.deleted_at IS NULL AND o.status <> 'cancelled'
            ORDER BY o.ordered_at, o.id{lockSql}", new { TId = _tenant.TenantId, EId = encId }, tx);
        var rads = await conn.QueryAsync<SheetOrderRow>($@"
            SELECT o.id AS Id, 'RAD' AS Kind, o.procedure_code AS Code, o.procedure_name AS Name, o.modality AS Modality,
                   o.quantity AS Quantity, o.note AS Note, COALESCE(d.default_price,0) AS UnitPrice, o.is_free AS IsFree,
                   o.status AS Status, o.round_id AS RoundId, r.round_no AS RoundNo, r.status AS RoundStatus,
                   r.payment_status AS PaymentStatus,
                   EXISTS (SELECT 1 FROM diab_his_rad_results x WHERE x.tenant_id=o.tenant_id AND x.order_id=o.id) AS HasResult
            FROM {ClsRoundSql.RadTable} o
            LEFT JOIN diab_his_dict_rad_procedures d ON d.code = o.procedure_code
            LEFT JOIN {ClsRoundSql.RoundTable} r ON r.id=o.round_id AND r.tenant_id=o.tenant_id
            WHERE o.tenant_id=@TId AND o.encounter_id=@EId AND o.deleted_at IS NULL AND o.status <> 'cancelled'
            ORDER BY o.ordered_at, o.id{lockSql}", new { TId = _tenant.TenantId, EId = encId }, tx);
        return labs.Concat(rads).ToList();
    }

    internal async Task<List<PlannedRow>> LoadPlannedAsync(Guid encounterId)
    {
        using var conn = _db.CreateConnection();
        return (await conn.QueryAsync<PlannedRow>(PlannedSelect + " AND p.encounter_id=@EId ORDER BY p.created_at, p.id",
            new { TId = _tenant.TenantId, EId = encounterId.ToString() })).ToList();
    }

    /// <summary>Chi dinh truoc con hieu luc cua benh nhan, tru luot kham dang mo.</summary>
    internal async Task<List<PlannedRow>> LoadPlannedOfPatientAsync(string patientId, string? exceptEncounterId)
    {
        using var conn = _db.CreateConnection();
        return (await conn.QueryAsync<PlannedRow>(PlannedSelect +
            " AND p.patient_id=@PId AND (@EId IS NULL OR p.encounter_id <> @EId) ORDER BY p.created_at, p.id",
            new { TId = _tenant.TenantId, PId = patientId, EId = exceptEncounterId })).ToList();
    }

    private static Result Fail(string code, string message) => Result.Failure(code, message);

    private sealed record CatalogRow(string Code, string Name, string? Extra);

    private async Task<CatalogRow?> CatalogAsync(IDbConnection conn, IDbTransaction tx, string kind, string code)
    {
        var sql = kind == ClsOrderKind.Lab
            ? "SELECT code, name, sample_type AS extra FROM diab_his_dict_lab_tests WHERE code=@Code AND is_active=1"
            : "SELECT code, name, modality AS extra FROM diab_his_dict_rad_procedures WHERE code=@Code AND is_active=1";
        var r = await conn.QueryFirstOrDefaultAsync<dynamic>(sql, new { Code = code }, tx);
        return r is null ? null : new CatalogRow((string)r.code, (string)r.name, (string?)r.extra);
    }

    /// <summary>Ap toan bo thay doi trong 1 transaction. Nguoi goi da kiem tra quy tac chi dinh truoc.</summary>
    internal async Task<Result> SaveAsync(Guid encounterId, string patientId, SaveClsOrderSheetRequest req, CancellationToken ct)
    {
        var tid = _tenant.TenantId;
        var encId = encounterId.ToString();
        var uid = _user.UserId?.ToString();
        var now = DateTime.UtcNow;
        var adds = req.Adds ?? [];
        var updates = req.Updates ?? [];
        var removes = req.Removes ?? [];
        var plannedUpdates = req.PlannedUpdates ?? [];
        var plannedRemoves = req.PlannedRemoves ?? [];

        if (adds.Any(a => a.Kind is not (ClsOrderKind.Lab or ClsOrderKind.Rad)))
            return Fail("VALIDATION_ERROR", "Loại dịch vụ không hợp lệ");
        if (adds.Select(a => a.Quantity).Concat(updates.Select(u => u.Quantity)).Concat(plannedUpdates.Select(p => p.Quantity))
            .Any(q => !ClsOrderSheetRules.IsQuantityValid(q)))
            return Fail("VALIDATION_ERROR", $"Số lượng phải từ 1 đến {ClsOrderSheetRules.MaxQuantity}");

        var created = new List<(string Id, string Kind, string Code, int Qty)>();
        var touchedRounds = new HashSet<string>();

        using var conn = _db.CreateConnection();
        if (conn.State != ConnectionState.Open) conn.Open();
        using var tx = conn.BeginTransaction();
        try
        {
            // Tuan tu hoa cac lan luu cua cung luot kham (tranh 2 dot trung so)
            await conn.ExecuteScalarAsync<string?>(
                "SELECT id FROM diab_his_enc_encounters WHERE id=@Id AND tenant_id=@TId FOR UPDATE",
                new { Id = encId, TId = tid }, tx);

            var orders = (await LoadOrdersAsync(conn, encId, tx)).ToDictionary(o => o.Id, StringComparer.OrdinalIgnoreCase);

            foreach (var (id, kind) in removes.Select(r => (r.Id, r.Kind)).Concat(updates.Select(u => (u.Id, u.Kind))))
            {
                if (!orders.TryGetValue(id.ToString(), out var o) || o.Kind != kind)
                    return Fail("CLS_ORDER_NOT_FOUND", "Có dịch vụ đã bị xoá hoặc thay đổi ở nơi khác. Tải lại rồi thử lại.");
                if (o.LockReason is { } reason)
                    return Fail("CLS_ORDER_LOCKED", $"{o.Name}: {reason}, không sửa hoặc xoá được");
            }

            foreach (var r in removes)
            {
                var o = orders[r.Id.ToString()];
                await conn.ExecuteAsync(
                    $"UPDATE {Table(o.Kind)} SET deleted_at=@Now, updated_at=@Now WHERE id=@Id AND tenant_id=@TId",
                    new { Now = now, Id = o.Id, TId = tid }, tx);
                if (o.RoundId is not null) touchedRounds.Add(o.RoundId);
            }

            foreach (var u in updates)
            {
                var o = orders[u.Id.ToString()];
                if (o.Quantity != u.Quantity)
                {
                    // Dinh muc goi da tru theo so luong cu: khong doi ngam
                    var deducted = await conn.ExecuteScalarAsync<int>(@"
                        SELECT COUNT(*) FROM diab_his_pkg_usage_logs l
                        WHERE l.tenant_id=@TId AND l.source_id=@Id AND l.source_type=@Type AND l.action='DEDUCT'
                          AND NOT EXISTS (SELECT 1 FROM diab_his_pkg_usage_logs r WHERE r.reversal_of_id=l.id AND r.action='REVERSE')",
                        new { TId = tid, Id = o.Id, Type = SourceType(o.Kind) }, tx);
                    if (deducted > 0)
                        return Fail("CLS_ORDER_PACKAGE_USED",
                            $"{o.Name}: đã trừ định mức gói trả trước, hãy xoá rồi chỉ định lại để đổi số lượng");
                }
                await conn.ExecuteAsync(
                    $"UPDATE {Table(o.Kind)} SET quantity=@Qty, note=@Note, updated_at=@Now WHERE id=@Id AND tenant_id=@TId",
                    new { Qty = u.Quantity, Note = Clean(u.Note), Now = now, Id = o.Id, TId = tid }, tx);
                if (o.RoundId is not null) touchedRounds.Add(o.RoundId);
            }

            foreach (var id in plannedRemoves)
            {
                var n = await conn.ExecuteAsync(@"
                    UPDATE diab_his_enc_planned_services SET status='CANCELLED', updated_at=@Now, updated_by=@Uid
                    WHERE id=@Id AND tenant_id=@TId AND encounter_id=@EId AND status='PLANNED' AND deleted_at IS NULL",
                    new { Id = id.ToString(), TId = tid, EId = encId, Now = now, Uid = uid }, tx);
                if (n == 0) return Fail("PLANNED_SERVICE_NOT_FOUND", "Có dịch vụ chỉ định trước đã thay đổi ở nơi khác. Tải lại rồi thử lại.");
            }

            foreach (var p in plannedUpdates)
            {
                // Khong dung so dong bi doi: MySQL co the tra 0 khi gia tri khong doi
                var exists = await conn.ExecuteScalarAsync<int>(@"
                    SELECT COUNT(*) FROM diab_his_enc_planned_services
                    WHERE id=@Id AND tenant_id=@TId AND encounter_id=@EId AND status='PLANNED' AND deleted_at IS NULL",
                    new { Id = p.Id.ToString(), TId = tid, EId = encId }, tx);
                if (exists == 0) return Fail("PLANNED_SERVICE_NOT_FOUND", "Có dịch vụ chỉ định trước đã thay đổi ở nơi khác. Tải lại rồi thử lại.");
                await conn.ExecuteAsync(@"
                    UPDATE diab_his_enc_planned_services
                    SET quantity=@Qty, note=@Note, mode=@Mode, planned_date=@Date, updated_at=@Now, updated_by=@Uid
                    WHERE id=@Id AND tenant_id=@TId",
                    new
                    {
                        Id = p.Id.ToString(), TId = tid, Qty = p.Quantity, Note = Clean(p.Note), Mode = p.Plan.Mode,
                        Date = PlanDate(p.Plan), Now = now, Uid = uid
                    }, tx);
            }

            string? roundId = null;
            foreach (var a in adds)
            {
                var cat = await CatalogAsync(conn, tx, a.Kind, a.Code);
                if (cat is null)
                    return Fail("VALIDATION_ERROR", $"Mã dịch vụ '{a.Code}' không có trong danh mục đang dùng");

                if (a.Plan is not null)
                {
                    await conn.ExecuteAsync(@"
                        INSERT INTO diab_his_enc_planned_services
                            (id, tenant_id, encounter_id, patient_id, kind, code, name, quantity, note, is_free, mode,
                             planned_date, status, created_at, created_by, updated_at, updated_by)
                        VALUES (@Id, @TId, @EId, @PId, @Kind, @Code, @Name, @Qty, @Note, @Free, @Mode,
                             @Date, 'PLANNED', @Now, @Uid, @Now, @Uid)",
                        new
                        {
                            Id = Guid.NewGuid().ToString(), TId = tid, EId = encId, PId = patientId, a.Kind, Code = cat.Code,
                            cat.Name, Qty = a.Quantity, Note = Clean(a.Note), Free = a.IsFree ? 1 : 0, a.Plan.Mode,
                            Date = PlanDate(a.Plan), Now = now, Uid = uid
                        }, tx);
                    continue;
                }

                roundId ??= await EnsureOpenRoundAsync(conn, tx, encId, now, uid);
                touchedRounds.Add(roundId);
                var orderId = Guid.NewGuid().ToString();
                if (a.Kind == ClsOrderKind.Lab)
                    await conn.ExecuteAsync($@"
                        INSERT INTO {ClsRoundSql.LabTable}
                            (id, tenant_id, encounter_id, round_id, test_code, test_name, sample_type, quantity,
                             priority, status, ordered_at, ordered_by, note, is_free, created_at, created_by, updated_at)
                        VALUES (@Id, @TId, @EId, @RId, @Code, @Name, @Extra, @Qty,
                             @Priority, 'ordered', @Now, @Uid, @Note, @Free, @Now, @Uid, @Now)",
                        OrderParams(orderId, a, cat), tx);
                else
                    await conn.ExecuteAsync($@"
                        INSERT INTO {ClsRoundSql.RadTable}
                            (id, tenant_id, encounter_id, round_id, modality, contrast, procedure_code, procedure_name, quantity,
                             priority, status, ordered_at, ordered_by, note, is_free, created_at, created_by, updated_at)
                        VALUES (@Id, @TId, @EId, @RId, @Extra, 0, @Code, @Name, @Qty,
                             @Priority, 'ordered', @Now, @Uid, @Note, @Free, @Now, @Uid, @Now)",
                        OrderParams(orderId, a, cat), tx);

                if (a.FromPlannedId is { } pid)
                {
                    var n = await conn.ExecuteAsync(@"
                        UPDATE diab_his_enc_planned_services
                        SET status='CONVERTED', converted_encounter_id=@EId, converted_order_id=@OId, updated_at=@Now, updated_by=@Uid
                        WHERE id=@Id AND tenant_id=@TId AND patient_id=@PId AND kind=@Kind AND code=@Code
                          AND status='PLANNED' AND deleted_at IS NULL",
                        new { Id = pid.ToString(), TId = tid, PId = patientId, a.Kind, Code = cat.Code, EId = encId, OId = orderId, Now = now, Uid = uid }, tx);
                    if (n == 0)
                        return Fail("PLANNED_SERVICE_NOT_FOUND", "Dịch vụ chỉ định trước đã được dùng hoặc đã bỏ ở nơi khác. Tải lại rồi thử lại.");
                }
                created.Add((orderId, a.Kind, cat.Code, a.Quantity));
            }

            foreach (var rid in touchedRounds)
                await ClsRoundSql.RecalcTotalAsync(conn, tid, rid, tx);

            tx.Commit();

            object OrderParams(string orderId, SheetAddRequest a, CatalogRow cat) => new
            {
                Id = orderId, TId = tid, EId = encId, RId = roundId, Code = cat.Code, cat.Name,
                Extra = a.Kind == ClsOrderKind.Rad ? cat.Extra ?? "OTHER" : cat.Extra,
                Qty = a.Quantity, Priority = ClsPriority.Normal, Now = now, Uid = uid, Note = Clean(a.Note), Free = a.IsFree ? 1 : 0
            };
        }
        catch
        {
            if (tx.Connection is not null) tx.Rollback();
            throw;
        }

        await SyncPackageAsync(patientId, created, removes, ct);
        await _audit.LogAsync("SAVE", "ClsOrderSheet", encId, new
        {
            added = created.Select(c => new { c.Id, c.Code, c.Qty }),
            updated = updates.Select(u => new { u.Id, u.Quantity }),
            removed = removes.Select(r => r.Id),
            plannedAdded = adds.Where(a => a.Plan is not null).Select(a => new { a.Code, a.Plan!.Mode, a.Plan.Date }),
            plannedUpdated = plannedUpdates.Select(p => p.Id),
            plannedRemoved = plannedRemoves
        }, ct);
        return Result.Success();
    }

    private async Task<string> EnsureOpenRoundAsync(IDbConnection conn, IDbTransaction tx, string encId, DateTime now, string? uid)
    {
        var rows = (await conn.QueryAsync<dynamic>($@"
            SELECT id, round_no, status, payment_status, deleted_at FROM {ClsRoundSql.RoundTable}
            WHERE tenant_id=@TId AND encounter_id=@EId ORDER BY round_no DESC FOR UPDATE",
            new { TId = _tenant.TenantId, EId = encId }, tx)).ToList();
        foreach (var r in rows)
            if (r.deleted_at is null && ClsOrderSheetRules.CanReuseRound((string)r.status, (string)r.payment_status))
                return (string)r.id;

        var id = Guid.NewGuid().ToString();
        var no = rows.Count == 0 ? 1 : Convert.ToInt32(rows[0].round_no) + 1;
        await conn.ExecuteAsync($@"
            INSERT INTO {ClsRoundSql.RoundTable}
                (id, tenant_id, encounter_id, round_no, status, payment_status, total_amount,
                 created_at, created_by, updated_at, updated_by)
            VALUES (@Id, @TId, @EId, @No, 'OPEN', 'UNPAID', 0, @Now, @Uid, @Now, @Uid)",
            new { Id = id, TId = _tenant.TenantId, EId = encId, No = no, Now = now, Uid = uid }, tx);
        return id;
    }

    /// <summary>FR-1204: tru/hoan dinh muc goi tra truoc nhu man chi dinh cu. Best-effort, khong chan viec chi dinh.</summary>
    private async Task SyncPackageAsync(string patientId, List<(string Id, string Kind, string Code, int Qty)> created,
        IReadOnlyList<SheetRemoveRequest> removes, CancellationToken ct)
    {
        foreach (var r in removes)
        {
            try { await _package.ReverseAsync(SourceType(r.Kind), r.Id, "Xóa chỉ định", _user.UserId, ct); }
            catch (Exception ex) { _logger.LogWarning(ex, "Khong hoan duoc dinh muc goi cho chi dinh {OrderId}", r.Id); }
        }

        if (created.Count == 0 || !Guid.TryParse(patientId, out var pid)) return;
        using var conn = _db.CreateConnection();
        foreach (var (id, kind, code, qty) in created)
        {
            try
            {
                var sid = await conn.ExecuteScalarAsync<string?>(
                    "SELECT id FROM diab_his_bil_services WHERE tenant_id=@TId AND code=@Code AND deleted_at IS NULL",
                    new { TId = _tenant.TenantId, Code = code });
                if (!Guid.TryParse(sid, out var serviceId)) continue;
                await _package.ConsumeAsync(new PackageCoverageRequest(pid, SourceType(kind), Guid.Parse(id),
                    new[] { new PackageCoverageLineRequest(PackageItemType.SERVICE, serviceId, qty) }, _user.UserId), ct);
            }
            catch (Exception ex) { _logger.LogWarning(ex, "Khong tru duoc dinh muc goi cho chi dinh {OrderId}", id); }
        }
    }

    private static string Table(string kind) => kind == ClsOrderKind.Lab ? ClsRoundSql.LabTable : ClsRoundSql.RadTable;
    private static string SourceType(string kind) => kind == ClsOrderKind.Lab ? "LAB_ORDER" : "RAD_ORDER";
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static DateTime? PlanDate(SheetPlanRequest p)
        => p.Mode == PlannedServiceMode.Date ? p.Date?.ToDateTime(TimeOnly.MinValue) : null;
}
