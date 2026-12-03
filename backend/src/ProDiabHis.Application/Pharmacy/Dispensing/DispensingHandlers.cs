using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Pharmacy.Warehouse;

namespace ProDiabHis.Application.Pharmacy.Dispensing;

// ─── Commands & Queries ───────────────────────────────────────────────────────
public record GetDispenseQueueQuery(string? WarehouseId, string? Q, int Page, int PageSize)
    : IRequest<Result<PagedResult<DispenseQueueItem>>>;
public record DispenseCommand(string PrescriptionId, DispenseRequest Request) : IRequest<Result<DispenseRecordResponse>>;
public record RejectDispenseCommand(string DispenseRecordId, string Reason) : IRequest<Result<DispenseRecordResponse>>;
public record ReturnDispenseCommand(string DispenseRecordId, ReturnDispenseRequest Request) : IRequest<Result<DispenseRecordResponse>>;
public record GetDispenseHistoryQuery(string? PatientId, DateOnly? FromDate, DateOnly? ToDate, string? Status, int Page, int PageSize)
    : IRequest<Result<PagedResult<DispenseRecordResponse>>>;
public record GetDispenseReceiptPdfQuery(string DispenseRecordId) : IRequest<Result<byte[]>>;
public record GetDispenseBatchOptionsQuery(string PrescriptionId) : IRequest<Result<DispenseBatchOptionsResponse>>;

/// <summary>K-406: lo goi y theo tung dong don (kho chi nhanh dang chon, HSD som nhat truoc, lo qua han khoa kem ly do).</summary>
public class GetDispenseBatchOptionsHandler : IRequestHandler<GetDispenseBatchOptionsQuery, Result<DispenseBatchOptionsResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;
    private readonly IBranchProvider _branch;

    public GetDispenseBatchOptionsHandler(IDapperConnectionFactory db, ICurrentUser currentUser, IBranchProvider branch) { _db = db; _currentUser = currentUser; _branch = branch; }

    public async Task<Result<DispenseBatchOptionsResponse>> Handle(GetDispenseBatchOptionsQuery q, CancellationToken ct)
    {
        if (BranchSql.IsAllBranchesMode(_branch))
            return Result<DispenseBatchOptionsResponse>.Failure(BranchRequiredException.Code, BranchRequiredException.DefaultMessage);
        using var conn = (IDbConnection)_db.CreateConnection();
        var tenantId = _currentUser.TenantId!.Value;
        var (branchId, ignoreBranch) = BranchSql.Params(_branch);
        var writeBranch = BranchSql.WriteBranch(_branch);

        var status = await conn.ExecuteScalarAsync<string?>(
            $"SELECT status FROM diab_his_pha_prescriptions WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL AND {BranchSql.Condition("")}",
            new { id = q.PrescriptionId, tenantId, branchId, ignoreBranch });
        if (status == null)
            return Result<DispenseBatchOptionsResponse>.Failure("PRESCRIPTION_NOT_FOUND", "Không tìm thấy đơn thuốc.");

        var items = (await conn.QueryAsync<dynamic>(
            @"SELECT pi.id, pi.drug_id, pi.drug_name, pi.unit, pi.quantity, COALESCE(pi.charge_status,'CHARGE') AS charge_status
              FROM diab_his_pha_prescription_items pi
              WHERE pi.prescription_id = @id AND pi.tenant_id = @tenantId AND pi.deleted_at IS NULL
              ORDER BY pi.created_at",
            new { id = q.PrescriptionId, tenantId })).ToList();

        var today = DateOnly.FromDateTime(DateTime.Now);
        var lines = new List<DispenseLineOptions>();
        foreach (var it in items)
        {
            string? drugId = it.drug_id?.ToString();
            decimal qty = (decimal)it.quantity;
            string charge = (string)it.charge_status;
            var lots = new List<LotOption>();
            if (drugId != null)
            {
                var rows = await conn.QueryAsync<dynamic>(
                    $@"SELECT id, lot_number, exp_date, quantity, import_price FROM diab_his_pha_stock
                       WHERE tenant_id = @tenantId AND drug_id = @drugId AND quantity > 0 AND {BranchSql.WriteCondition("")}",
                    new { tenantId, drugId, writeBranch });
                lots = rows.Select(r => new LotOption(r.id.ToString(), (string?)r.lot_number ?? "",
                    DateOnly.FromDateTime((DateTime)r.exp_date), (decimal)r.quantity, (decimal?)r.import_price ?? 0m)).ToList();
            }
            var views = KhoDispenseRules.Evaluate(lots, today);
            var (picks, shortage) = drugId != null && charge != "NO_CHARGE"
                ? KhoDispenseRules.Suggest(lots, qty, today)
                : ((IReadOnlyList<LotPick>)Array.Empty<LotPick>(), 0m);
            lines.Add(new DispenseLineOptions(it.id.ToString(), drugId, (string?)it.drug_name ?? "", (string?)it.unit, qty,
                charge, drugId == null, views, picks, shortage));
        }
        return Result<DispenseBatchOptionsResponse>.Success(new DispenseBatchOptionsResponse(q.PrescriptionId, status, lines));
    }
}

// ─── Handlers ─────────────────────────────────────────────────────────────────
public class GetDispenseQueueHandler : IRequestHandler<GetDispenseQueueQuery, Result<PagedResult<DispenseQueueItem>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;
    private readonly IBranchProvider _branch;

    public GetDispenseQueueHandler(IDapperConnectionFactory db, ICurrentUser currentUser, IBranchProvider branch) { _db = db; _currentUser = currentUser; _branch = branch; }

    public async Task<Result<PagedResult<DispenseQueueItem>>> Handle(GetDispenseQueueQuery q, CancellationToken ct)
    {
        using var conn = ((IDbConnection)_db.CreateConnection());
        var tenantId = _currentUser.TenantId!.Value;
        var offset = (q.Page - 1) * q.PageSize;
        var (branchId, ignoreBranch) = BranchSql.Params(_branch);

        var where = new List<string>
        {
            "p.tenant_id = @tenantId",
            // HIS-049: truoc day chi lay don SIGNED/SUBMITTED_DTQG -> don bac si da luu (DRAFT, chua ky so
            // vi can USB token) bi AN HAN khoi hang cho. Nay hien ca don DRAFT co it nhat 1 dong dang thu,
            // gan trang thai CHO_KY de duoc si biet ly do chua phat duoc thay vi khong thay benh nhan.
            "p.status IN ('DRAFT','SIGNED','SUBMITTED_DTQG')",
            "p.deleted_at IS NULL",
            "EXISTS (SELECT 1 FROM diab_his_pha_prescription_items ci WHERE ci.prescription_id = p.id AND ci.tenant_id = @tenantId AND ci.deleted_at IS NULL)",
            BranchSql.Condition("p"),
            "NOT EXISTS (SELECT 1 FROM diab_his_pha_dispense_records dr WHERE dr.prescription_id = p.ID AND dr.status = 'DISPENSED' AND dr.tenant_id = @tenantId)"
        };
        var prm = new DynamicParameters();
        prm.Add("tenantId", tenantId); prm.Add("offset", offset); prm.Add("limit", q.PageSize);
        prm.Add("branchId", branchId); prm.Add("ignoreBranch", ignoreBranch);

        if (!string.IsNullOrWhiteSpace(q.Q)) { where.Add("(pat.full_name LIKE @q OR p.ID LIKE @q)"); prm.Add("q", $"%{q.Q}%"); }

        var wc = string.Join(" AND ", where);
        var total = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM diab_his_pha_prescriptions p LEFT JOIN diab_his_pat_patients pat ON pat.id = p.patient_id WHERE {wc}", prm);

        // BM-82: bổ sung patient_code, doctor_name, prescription_code, is_bhyt vào hàng chờ phát thuốc
        var rows = await conn.QueryAsync<dynamic>(
            $@"SELECT p.id AS pres_id, p.prescription_no AS pres_code,
                      pat.id AS patient_id, pat.full_name AS patient_name, pat.code AS patient_code,
                      doc.full_name AS doctor_name,
                      p.signed_at, p.is_bhyt, p.status AS pres_status, p.created_at AS pres_created_at,
                      COALESCE(p.rx_kind, 'THUOC') AS rx_kind,
                      COALESCE(SUM(CASE WHEN COALESCE(pi.charge_status,'CHARGE') <> 'NO_CHARGE' THEN pi.unit_price * pi.quantity ELSE 0 END), 0) AS total_amount,
                      SUM(CASE WHEN COALESCE(pi.charge_status,'CHARGE') <> 'NO_CHARGE' THEN 1 ELSE 0 END) AS items_count,
                      COUNT(pi.id) AS all_items_count
               FROM diab_his_pha_prescriptions p
               LEFT JOIN diab_his_pat_patients pat ON pat.id = p.patient_id AND pat.tenant_id = p.tenant_id
               LEFT JOIN diab_his_sec_users doc ON doc.id = p.doctor_id
               LEFT JOIN diab_his_pha_prescription_items pi ON pi.prescription_id = p.id AND pi.deleted_at IS NULL
               WHERE {wc}
               GROUP BY p.id, p.prescription_no, pat.id, pat.full_name, pat.code, doc.full_name, p.signed_at, p.is_bhyt, p.status, p.created_at, p.rx_kind
               ORDER BY COALESCE(p.signed_at, p.created_at) ASC LIMIT @limit OFFSET @offset", prm);

        var items = rows.Select(r => new DispenseQueueItem(
            PrescriptionId: (string)r.pres_id,
            PrescriptionCode: (string?)r.pres_code,
            PatientId: (string?)r.patient_id,
            PatientName: (string?)r.patient_name,
            DoctorName: (string?)r.doctor_name,
            SignedAt: (DateTime?)r.signed_at,
            ItemsCount: Convert.ToInt32(r.items_count ?? 0),
            TotalAmount: (decimal)(r.total_amount ?? 0m),
            IsBhyt: r.is_bhyt == 1,
            PatientCode: (string?)r.patient_code,
            Status: (string?)r.pres_status,
            QueueState: DispenseQueueStates.From((string?)r.pres_status, Convert.ToInt32(r.items_count ?? 0)),
            NoChargeCount: Convert.ToInt32(r.all_items_count ?? 0L) - Convert.ToInt32(r.items_count ?? 0),
            CreatedAt: (DateTime?)r.pres_created_at,
            RxKind: (string?)r.rx_kind ?? "THUOC")).ToList();

        return Result<PagedResult<DispenseQueueItem>>.Success(new PagedResult<DispenseQueueItem>(items, q.Page, q.PageSize, total));
    }
}

public class DispenseHandler : IRequestHandler<DispenseCommand, Result<DispenseRecordResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;
    private readonly IFefoStrategy _fefo;
    private readonly IAuditService _audit;
    private readonly ICucQldLienThong _cucQld;
    private readonly IBranchProvider _branch;

    public DispenseHandler(IDapperConnectionFactory db, ICurrentUser currentUser,
        IFefoStrategy fefo, IAuditService audit, ICucQldLienThong cucQld, IBranchProvider branch)
    {
        _db = db;
        _currentUser = currentUser;
        _fefo = fefo;
        _audit = audit;
        _cucQld = cucQld;
        _branch = branch;
    }

    // Ban ke hoach cap phat mot dong lo — tinh truoc TOAN BO khi chua ghi gi vao DB.
    private sealed record DispensePlanLine(
        string PrescriptionItemId, string DrugId, string DrugName, string StockId,
        string BatchNo, DateTime Expiry, decimal Quantity, decimal UnitCost);

    public async Task<Result<DispenseRecordResponse>> Handle(DispenseCommand cmd, CancellationToken ct)
    {
        var tenantId = _currentUser.TenantId!.Value;

        // Cap phat = tru kho: bat buoc chon 1 chi nhanh cu the; ton kho chi lay tu chi nhanh do.
        if (BranchSql.IsAllBranchesMode(_branch))
            return Result<DispenseRecordResponse>.Failure(BranchRequiredException.Code, BranchRequiredException.DefaultMessage);
        var (branchId, ignoreBranch) = BranchSql.Params(_branch);
        var writeBranch = BranchSql.WriteBranch(_branch);

        // ── GIAI DOAN 1: LEN KE HOACH (chi doc, KHONG ghi) ─────────────────────
        // Tinh truoc tat ca cac dong lo can tru + kiem du ton cho MOI dong. Neu bat ky
        // dong nao khong du ton / thieu lo -> tra loi ro rang NGAY, chua dong vao kho.
        // (BUG-01: truoc day tru kho ngay trong vong lap, dong sau loi thi dong truoc da mat.)
        var plan = new List<DispensePlanLine>();
        decimal totalAmount = 0;
        var plannedDeductByStock = new Dictionary<string, decimal>();
        var today = DateOnly.FromDateTime(DateTime.Now);

        using (var readConn = (IDbConnection)_db.CreateConnection())
        {
            var pres = await readConn.QueryFirstOrDefaultAsync<dynamic>(
                $"SELECT id, status, tenant_id FROM diab_his_pha_prescriptions WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL AND {BranchSql.Condition("")}",
                new { id = cmd.PrescriptionId, tenantId, branchId, ignoreBranch });

            if (pres == null)
                return Result<DispenseRecordResponse>.Failure("PRESCRIPTION_NOT_FOUND", "Không tìm thấy đơn thuốc.");

            string presStatus = pres.status;
            if (presStatus == "DRAFT")
                return Result<DispenseRecordResponse>.Failure("PRESCRIPTION_NOT_SIGNED",
                    "Đơn thuốc chưa được bác sĩ ký số. Vui lòng báo bác sĩ ký đơn trước khi phát.");
            if (presStatus != "SIGNED" && presStatus != "SUBMITTED_DTQG")
                return Result<DispenseRecordResponse>.Failure("PRESCRIPTION_INVALID_STATE", "Đơn thuốc không ở trạng thái chờ phát.");

            var dupCheck = await readConn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM diab_his_pha_dispense_records WHERE prescription_id = @presId AND tenant_id = @tenantId AND status = 'DISPENSED'",
                new { presId = cmd.PrescriptionId, tenantId });
            if (dupCheck > 0)
                return Result<DispenseRecordResponse>.Failure("PHARMACY_DISPENSE_DUPLICATE", "Đơn này đã được phát thuốc.");

            foreach (var reqItem in cmd.Request.Items)
            {
                var presItem = await readConn.QueryFirstOrDefaultAsync<dynamic>(
                    "SELECT id, drug_id, quantity, COALESCE(charge_status,'CHARGE') AS charge_status FROM diab_his_pha_prescription_items WHERE id = @id AND prescription_id = @presId AND tenant_id = @tenantId AND deleted_at IS NULL",
                    new { id = reqItem.PrescriptionItemId, presId = cmd.PrescriptionId, tenantId });

                // Thuoc ngoai danh muc (drug_id NULL) khong co kho de phat: bo qua dong.
                // K-405: dong Khong thu khong tru kho, khong phat.
                if (presItem == null || presItem.drug_id == null || (string)presItem.charge_status == "NO_CHARGE") continue;

                string drugId = (string)presItem.drug_id;
                decimal neededQty = (decimal)presItem.quantity;

                var drugName = await readConn.ExecuteScalarAsync<string>(
                    "SELECT name FROM diab_his_pha_drugs WHERE id = @id", new { id = drugId }) ?? "";

                // Chon lo: theo batch_picks nguoi dung chi dinh, hoac tu dong FEFO.
                IReadOnlyList<BatchPick> picks;
                if (reqItem.BatchPicks?.Count > 0)
                {
                    picks = reqItem.BatchPicks.Select(bp => new BatchPick(bp.BatchNo, DateOnly.MinValue, bp.Quantity, 0)).ToList();
                    var pickedTotal = picks.Sum(p => p.Quantity);
                    if (pickedTotal != neededQty)
                        return Result<DispenseRecordResponse>.Failure("VALIDATION_ERROR",
                            $"Tổng số lượng chọn theo lô của \"{drugName}\" ({pickedTotal}) phải bằng số lượng kê ({neededQty}).");
                }
                else
                {
                    try
                    {
                        picks = await _fefo.PickAsync(cmd.Request.WarehouseId, tenantId, drugId, neededQty, ct);
                    }
                    catch (InvalidOperationException ex) when (ex.Message.StartsWith("PHARMACY_STOCK_INSUFFICIENT"))
                    {
                        // BUG-07/BUG-01: bien loi nghiep vu "het ton" thanh thong bao ro rang (422),
                        // KHONG de exception noi ra middleware -> tranh 500 "vui long thu lai sau"
                        // (khien duoc si bam lai nhieu lan -> BUG-01 tru kho lap lai).
                        var detail = ex.Message.Contains(':') ? ex.Message.Split(':', 2)[1] : "Tồn kho không đủ để phát thuốc.";
                        return Result<DispenseRecordResponse>.Failure("PHARMACY_STOCK_INSUFFICIENT",
                            $"Không đủ tồn kho để phát \"{drugName}\": {detail}");
                    }
                }

                foreach (var pick in picks)
                {
                    var stock = await readConn.QueryFirstOrDefaultAsync<dynamic>(
                        $"SELECT id, exp_date AS expiry_date, quantity AS quantity_available, import_price AS unit_cost FROM diab_his_pha_stock WHERE tenant_id = @tenantId AND drug_id = @drug AND lot_number = @batch AND {BranchSql.WriteCondition("")} ORDER BY (branch_id IS NULL), exp_date DESC LIMIT 1",
                        new { tenantId, drug = drugId, batch = pick.BatchNo, writeBranch });

                    if (stock == null)
                        return Result<DispenseRecordResponse>.Failure("PHARMACY_BATCH_NOT_FOUND",
                            $"Không tìm thấy lô {pick.BatchNo} của thuốc \"{drugName}\".");

                    string stockId = stock.id.ToString();
                    decimal available = (decimal)stock.quantity_available;
                    // Tru di phan da du kien lay o cac dong truoc cua CHINH lo nay (tranh dem trung).
                    decimal alreadyPlanned = plannedDeductByStock.GetValueOrDefault(stockId, 0m);
                    // K-406: chan lo qua han + thieu ton o SERVER (khong tin client).
                    var pickError = KhoDispenseRules.ValidatePick(drugName, pick.BatchNo,
                        DateOnly.FromDateTime((DateTime)stock.expiry_date), available - alreadyPlanned, pick.Quantity, today);
                    if (pickError is { } pe)
                        return Result<DispenseRecordResponse>.Failure(pe.Code, pe.Message);

                    decimal unitCost = (decimal)stock.unit_cost;
                    plannedDeductByStock[stockId] = alreadyPlanned + pick.Quantity;
                    plan.Add(new DispensePlanLine(
                        reqItem.PrescriptionItemId, drugId, drugName, stockId,
                        pick.BatchNo, (DateTime)stock.expiry_date, pick.Quantity, unitCost));
                    totalAmount += pick.Quantity * unitCost;
                }
            }
        }

        if (plan.Count == 0)
            return Result<DispenseRecordResponse>.Failure("PHARMACY_NOTHING_TO_DISPENSE",
                "Không có dòng thuốc hợp lệ để phát.");

        var dispenseId = Guid.NewGuid().ToString();
        var dispenseItems = new List<DispenseItemResponse>();

        // ── GIAI DOAN 2: GHI (trong 1 TRANSACTION duy nhat) ────────────────────
        // Toan bo tru kho + tao phieu phat + phieu xuat + cap nhat trang thai don nam
        // trong CUNG 1 transaction: bat ky loi nao -> rollback SACH, khong that thoat ton kho.
        // BUG-F08: dispensed_by/performed_by phai ghi UUID nguoi cap phat hien tai (audit log
        // du lieu benh nhan). truoc day hard-code 0 vi cot con kieu INT legacy (da fix o
        // migration 9201_fix_dispensed_by_uuid.sql).
        var dispensedByUserId = _currentUser.UserId?.ToString();
        using (var conn = (IDbConnection)_db.CreateConnection())
        {
            conn.Open();
            using var tx = conn.BeginTransaction();
            try
            {
                foreach (var line in plan)
                {
                    // Khoa dong ton kho + tai kiem tra trong transaction (chong race dong thoi).
                    var current = await conn.ExecuteScalarAsync<decimal?>(
                        "SELECT quantity FROM diab_his_pha_stock WHERE id = @id FOR UPDATE",
                        new { id = line.StockId }, tx);
                    if (current == null || current.Value < line.Quantity)
                    {
                        tx.Rollback();
                        return Result<DispenseRecordResponse>.Failure("PHARMACY_STOCK_INSUFFICIENT",
                            $"Không đủ tồn kho để phát \"{line.DrugName}\" (lô {line.BatchNo}).");
                    }

                    await conn.ExecuteAsync(
                        "UPDATE diab_his_pha_stock SET quantity = quantity - @qty, updated_at = NOW() WHERE id = @id",
                        new { qty = line.Quantity, id = line.StockId }, tx);

                    await conn.ExecuteAsync(
                        @"INSERT INTO diab_his_pha_stock_movements (tenant_id, branch_id, stock_id, warehouse_id, movement_type, quantity, unit_price, reference_type, reference_id, movement_at, performed_by, created_at, updated_at)
                          VALUES (@tenantId, @writeBranch, @stockId, @wh, 'EXPORT', @qty, @cost, 'PRESCRIPTION', @presId, NOW(), @userId, NOW(), NOW())",
                        new { tenantId, writeBranch, stockId = line.StockId, wh = cmd.Request.WarehouseId, qty = line.Quantity, cost = line.UnitCost, presId = cmd.PrescriptionId, userId = dispensedByUserId }, tx);

                    var dispItemId = Guid.NewGuid().ToString();
                    await conn.ExecuteAsync(
                        @"INSERT INTO diab_his_pha_dispense_items (id, tenant_id, dispense_record_id, prescription_item_id, drug_id, batch_no, expiry_date, quantity, unit_cost, stock_id, created_at, updated_at)
                          VALUES (@id, @tenantId, @dispenseId, @presItemId, @drugId, @batchNo, @expiry, @qty, @cost, @stockId, NOW(), NOW())",
                        new { id = dispItemId, tenantId, stockId = line.StockId, dispenseId, presItemId = line.PrescriptionItemId, drugId = line.DrugId, batchNo = line.BatchNo, expiry = line.Expiry, qty = line.Quantity, cost = line.UnitCost }, tx);

                    dispenseItems.Add(new DispenseItemResponse(dispItemId, line.PrescriptionItemId, line.DrugId, line.DrugName,
                        line.BatchNo, DateOnly.FromDateTime(line.Expiry), line.Quantity, line.UnitCost, line.Quantity * line.UnitCost));
                }

                await conn.ExecuteAsync(
                    @"INSERT INTO diab_his_pha_dispense_records (id, tenant_id, branch_id, prescription_id, warehouse_id, dispensed_at, dispensed_by, status, note, total_amount, created_at, updated_at)
                      VALUES (@id, @tenantId, @writeBranch, @presId, @wh, NOW(), @dispensedBy, 'DISPENSED', @note, @totalAmount, NOW(), NOW())",
                    new { id = dispenseId, tenantId, writeBranch, presId = cmd.PrescriptionId, wh = cmd.Request.WarehouseId, dispensedBy = dispensedByUserId, note = cmd.Request.Note, totalAmount }, tx);

                await conn.ExecuteAsync(
                    "UPDATE diab_his_pha_prescriptions SET status = 'DISPENSED', updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId",
                    new { id = cmd.PrescriptionId, tenantId }, tx);

                tx.Commit();
            }
            catch (Exception)
            {
                try { tx.Rollback(); } catch { /* connection da hong — khong con gi de rollback */ }
                // Khong that thoat ton kho vi tat ca nam trong transaction da rollback.
                return Result<DispenseRecordResponse>.Failure("PHARMACY_DISPENSE_FAILED",
                    "Không thể tạo phiếu phát thuốc do lỗi hệ thống. Tồn kho được giữ nguyên, vui lòng thử lại.");
            }
        }

        // ── Sau khi commit: cac tac dong phu (audit, lien thong Cuc QLD) ───────
        await _audit.LogAsync("DISPENSE", "pha_prescriptions", cmd.PrescriptionId.ToString(), new { dispenseId, status = "DISPENSED", dispensedBy = dispensedByUserId }, ct);
        await _cucQld.ReportExportAsync(Guid.Parse(dispenseId), ct);

        // BUG-F08: tra ve dung nguoi vua cap phat thay vi null.
        string? dispensedByName = null;
        if (!string.IsNullOrEmpty(dispensedByUserId))
        {
            using var nameConn = ((IDbConnection)_db.CreateConnection());
            dispensedByName = await nameConn.ExecuteScalarAsync<string?>(
                "SELECT full_name FROM diab_his_sec_users WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
                new { id = dispensedByUserId, tenantId });
        }

        return Result<DispenseRecordResponse>.Success(new DispenseRecordResponse(
            dispenseId, tenantId, cmd.PrescriptionId, cmd.Request.WarehouseId,
            DateTime.UtcNow, dispensedByUserId, dispensedByName, "DISPENSED", cmd.Request.Note, dispenseItems, totalAmount));
    }
}

public class RejectDispenseHandler : IRequestHandler<RejectDispenseCommand, Result<DispenseRecordResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;
    private readonly IBranchProvider _branch;

    public RejectDispenseHandler(IDapperConnectionFactory db, ICurrentUser currentUser, IBranchProvider branch) { _db = db; _currentUser = currentUser; _branch = branch; }

    public async Task<Result<DispenseRecordResponse>> Handle(RejectDispenseCommand cmd, CancellationToken ct)
    {
        if (BranchSql.IsAllBranchesMode(_branch))
            return Result<DispenseRecordResponse>.Failure(BranchRequiredException.Code, BranchRequiredException.DefaultMessage);

        using var conn = ((IDbConnection)_db.CreateConnection());
        var tenantId = _currentUser.TenantId!.Value;
        var (branchId, ignoreBranch) = BranchSql.Params(_branch);

        var rejId = Guid.NewGuid().ToString();
        var presId = await conn.ExecuteScalarAsync<string?>(
            $"SELECT prescription_id FROM diab_his_pha_dispense_records WHERE id = @id AND tenant_id = @tenantId AND {BranchSql.Condition("")}",
            new { id = cmd.DispenseRecordId, tenantId, branchId, ignoreBranch });

        // Create a rejection record (ke thua branch_id cua phieu goc)
        await conn.ExecuteAsync(
            $@"INSERT INTO diab_his_pha_dispense_records (id, tenant_id, branch_id, prescription_id, warehouse_id, dispensed_at, status, note, total_amount, created_at, updated_at)
              SELECT @newId, tenant_id, branch_id, prescription_id, warehouse_id, NOW(), 'REJECTED', @reason, 0, NOW(), NOW()
              FROM diab_his_pha_dispense_records WHERE id = @id AND tenant_id = @tenantId AND {BranchSql.Condition("")}",
            new { newId = rejId, reason = cmd.Reason, id = cmd.DispenseRecordId, tenantId, branchId, ignoreBranch });

        return Result<DispenseRecordResponse>.Success(new DispenseRecordResponse(
            rejId, tenantId, presId ?? "", "", DateTime.UtcNow, null, null, "REJECTED", cmd.Reason, [], 0));
    }
}

public class ReturnDispenseHandler : IRequestHandler<ReturnDispenseCommand, Result<DispenseRecordResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;
    private readonly IBranchProvider _branch;

    public ReturnDispenseHandler(IDapperConnectionFactory db, ICurrentUser currentUser, IBranchProvider branch) { _db = db; _currentUser = currentUser; _branch = branch; }

    public async Task<Result<DispenseRecordResponse>> Handle(ReturnDispenseCommand cmd, CancellationToken ct)
    {
        if (BranchSql.IsAllBranchesMode(_branch))
            return Result<DispenseRecordResponse>.Failure(BranchRequiredException.Code, BranchRequiredException.DefaultMessage);

        using var conn = ((IDbConnection)_db.CreateConnection());
        var tenantId = _currentUser.TenantId!.Value;
        var (branchId, ignoreBranch) = BranchSql.Params(_branch);
        var writeBranch = BranchSql.WriteBranch(_branch);

        var record = await conn.QueryFirstOrDefaultAsync<dynamic>(
            $"SELECT id, prescription_id, warehouse_id, status FROM diab_his_pha_dispense_records WHERE id = @id AND tenant_id = @tenantId AND {BranchSql.Condition("")}",
            new { id = cmd.DispenseRecordId, tenantId, branchId, ignoreBranch });

        if (record == null)
            return Result<DispenseRecordResponse>.Failure("PHARMACY_BATCH_NOT_FOUND", "Không tìm thấy phiếu phát.");

        if (cmd.Request.Items is null || cmd.Request.Items.Count == 0)
            return Result<DispenseRecordResponse>.Failure("VALIDATION_ERROR", "Chọn ít nhất 1 dòng thuốc để hoàn trả.");
        if ((string)record.status != "DISPENSED" && (string)record.status != "RETURNED")
            return Result<DispenseRecordResponse>.Failure("PHARMACY_RETURN_INVALID_STATE", "Phiếu phát không ở trạng thái cho phép hoàn trả.");

        // K-406: hoan tra cong lai DUNG lo da tru (stock_id luu luc phat, migration 9285); phieu cu chua co
        // stock_id thi tim lo theo drug + so lo trong kho chi nhanh dang lam viec. Tat ca trong 1 transaction.
        var performedBy = _currentUser.UserId?.ToString();
        conn.Open();
        using var tx = conn.BeginTransaction();
        try
        {
            foreach (var retItem in cmd.Request.Items)
            {
                var di = await conn.QueryFirstOrDefaultAsync<dynamic>(
                    @"SELECT id, drug_id, batch_no, unit_cost, stock_id, quantity, COALESCE(returned_quantity,0) AS returned_quantity
                      FROM diab_his_pha_dispense_items WHERE id = @id AND dispense_record_id = @recId AND tenant_id = @tenantId FOR UPDATE",
                    new { id = retItem.DispenseItemId, recId = cmd.DispenseRecordId, tenantId }, tx);
                if (di == null) { tx.Rollback(); return Result<DispenseRecordResponse>.Failure("PHARMACY_RETURN_ITEM_NOT_FOUND", "Không tìm thấy dòng thuốc của phiếu phát."); }

                decimal remaining = (decimal)di.quantity - (decimal)di.returned_quantity;
                if (retItem.Quantity <= 0 || retItem.Quantity > remaining)
                {
                    tx.Rollback();
                    return Result<DispenseRecordResponse>.Failure("VALIDATION_ERROR",
                        $"Số lượng hoàn trả lô {(string)di.batch_no} phải lớn hơn 0 và không vượt quá {remaining}.");
                }

                string? stockId = di.stock_id?.ToString();
                if (string.IsNullOrEmpty(stockId))
                {
                    stockId = (await conn.ExecuteScalarAsync<object?>(
                        $@"SELECT id FROM diab_his_pha_stock WHERE tenant_id = @tenantId AND drug_id = @drug AND lot_number = @batch
                           AND {BranchSql.WriteCondition("")} ORDER BY (branch_id IS NULL) LIMIT 1",
                        new { tenantId, drug = (string)di.drug_id, batch = (string)di.batch_no, writeBranch }, tx))?.ToString();
                }
                if (string.IsNullOrEmpty(stockId))
                {
                    tx.Rollback();
                    return Result<DispenseRecordResponse>.Failure("PHARMACY_BATCH_NOT_FOUND", $"Không tìm thấy lô {(string)di.batch_no} trong kho chi nhánh để hoàn trả.");
                }

                var updated = await conn.ExecuteAsync(
                    $@"UPDATE diab_his_pha_stock SET quantity = quantity + @qty, updated_at = NOW()
                       WHERE id = @stockId AND tenant_id = @tenantId AND {BranchSql.WriteCondition("")}",
                    new { qty = retItem.Quantity, stockId, tenantId, writeBranch }, tx);
                if (updated == 0)
                {
                    tx.Rollback();
                    return Result<DispenseRecordResponse>.Failure("PHARMACY_BATCH_NOT_FOUND", "Lô đã phát không thuộc kho chi nhánh đang chọn.");
                }

                await conn.ExecuteAsync(
                    @"INSERT INTO diab_his_pha_stock_movements (tenant_id, branch_id, stock_id, warehouse_id, movement_type, quantity, unit_price, reference_type, reference_id, movement_at, performed_by, created_at, updated_at)
                      VALUES (@tenantId, @writeBranch, @stockId, @wh, 'RETURN', @qty, @cost, 'PRESCRIPTION', @presId, NOW(), @performedBy, NOW(), NOW())",
                    new { tenantId, writeBranch, stockId, wh = (string)record.warehouse_id, qty = retItem.Quantity, cost = (decimal?)di.unit_cost, presId = (string)record.prescription_id, performedBy }, tx);

                await conn.ExecuteAsync(
                    "UPDATE diab_his_pha_dispense_items SET is_returned = 1, returned_quantity = COALESCE(returned_quantity,0) + @qty, updated_at = NOW() WHERE id = @id",
                    new { qty = retItem.Quantity, id = retItem.DispenseItemId }, tx);
            }

            await conn.ExecuteAsync(
                "UPDATE diab_his_pha_dispense_records SET status = 'RETURNED', updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId",
                new { id = cmd.DispenseRecordId, tenantId }, tx);
            tx.Commit();
        }
        catch (Exception)
        {
            try { tx.Rollback(); } catch { /* bo qua */ }
            return Result<DispenseRecordResponse>.Failure("PHARMACY_RETURN_FAILED", "Không thể hoàn trả do lỗi hệ thống. Tồn kho được giữ nguyên, vui lòng thử lại.");
        }

        return Result<DispenseRecordResponse>.Success(new DispenseRecordResponse(
            cmd.DispenseRecordId, tenantId, (string)record.prescription_id, (string)record.warehouse_id,
            DateTime.UtcNow, null, null, "RETURNED", cmd.Request.Reason, [], 0));
    }
}

public class GetDispenseHistoryHandler : IRequestHandler<GetDispenseHistoryQuery, Result<PagedResult<DispenseRecordResponse>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;
    private readonly IBranchProvider _branch;

    public GetDispenseHistoryHandler(IDapperConnectionFactory db, ICurrentUser currentUser, IBranchProvider branch) { _db = db; _currentUser = currentUser; _branch = branch; }

    public async Task<Result<PagedResult<DispenseRecordResponse>>> Handle(GetDispenseHistoryQuery q, CancellationToken ct)
    {
        using var conn = ((IDbConnection)_db.CreateConnection());
        var tenantId = _currentUser.TenantId!.Value;
        var offset = (q.Page - 1) * q.PageSize;
        var (branchId, ignoreBranch) = BranchSql.Params(_branch);

        var where = new List<string> { "dr.tenant_id = @tenantId", "dr.deleted_at IS NULL", BranchSql.Condition("dr") };
        var prm = new DynamicParameters();
        prm.Add("tenantId", tenantId); prm.Add("offset", offset); prm.Add("limit", q.PageSize);
        prm.Add("branchId", branchId); prm.Add("ignoreBranch", ignoreBranch);

        if (!string.IsNullOrWhiteSpace(q.Status)) { where.Add("dr.status = @status"); prm.Add("status", q.Status); }
        if (q.FromDate.HasValue) { where.Add("DATE(dr.dispensed_at) >= @fromDate"); prm.Add("fromDate", q.FromDate.Value); }
        if (q.ToDate.HasValue) { where.Add("DATE(dr.dispensed_at) <= @toDate"); prm.Add("toDate", q.ToDate.Value); }

        var wc = string.Join(" AND ", where);
        var total = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM diab_his_pha_dispense_records dr WHERE {wc}", prm);

        var rows = await conn.QueryAsync<dynamic>(
            $@"SELECT dr.id, dr.tenant_id, dr.prescription_id, dr.warehouse_id,
                      dr.dispensed_at, dr.dispensed_by, u.full_name AS dispensed_by_name, dr.status, dr.note, dr.total_amount
               FROM diab_his_pha_dispense_records dr
               LEFT JOIN diab_his_sec_users u ON u.id = dr.dispensed_by AND u.tenant_id = dr.tenant_id
               WHERE {wc} ORDER BY dr.dispensed_at DESC LIMIT @limit OFFSET @offset", prm);

        var items = rows.Select(r => new DispenseRecordResponse(
            (string)r.id, (int)r.tenant_id, (string)r.prescription_id, (string)r.warehouse_id,
            (DateTime)r.dispensed_at, (string?)r.dispensed_by, (string?)r.dispensed_by_name, (string)r.status, (string?)r.note, [], (decimal)r.total_amount)).ToList();

        return Result<PagedResult<DispenseRecordResponse>>.Success(new PagedResult<DispenseRecordResponse>(items, q.Page, q.PageSize, total));
    }
}

public class GetDispenseReceiptPdfHandler : IRequestHandler<GetDispenseReceiptPdfQuery, Result<byte[]>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;
    private readonly IBranchProvider _branch;
    private readonly IPharmacyDispenseReceiptPdfBuilder _builder;

    public GetDispenseReceiptPdfHandler(IDapperConnectionFactory db, ICurrentUser currentUser, IBranchProvider branch, IPharmacyDispenseReceiptPdfBuilder builder)
    { _db = db; _currentUser = currentUser; _branch = branch; _builder = builder; }

    public async Task<Result<byte[]>> Handle(GetDispenseReceiptPdfQuery q, CancellationToken ct)
    {
        using var conn = ((IDbConnection)_db.CreateConnection());
        var tenantId = _currentUser.TenantId!.Value;
        var (branchId, ignoreBranch) = BranchSql.Params(_branch);

        var record = await conn.QueryFirstOrDefaultAsync<dynamic>(
            $@"SELECT dr.id, dr.prescription_id, dr.total_amount, dr.dispensed_at, dr.note,
                     COALESCE(pat.full_name, '') AS patient_name, pat.code AS patient_code
              FROM diab_his_pha_dispense_records dr
              LEFT JOIN diab_his_pha_prescriptions p ON p.id = dr.prescription_id AND p.tenant_id = dr.tenant_id
              LEFT JOIN diab_his_pat_patients pat ON pat.id = p.patient_id AND pat.tenant_id = dr.tenant_id
              WHERE dr.id = @id AND dr.tenant_id = @tenantId AND {BranchSql.Condition("dr")}",
            new { id = q.DispenseRecordId, tenantId, branchId, ignoreBranch });

        if (record == null)
            return Result<byte[]>.Failure("PHARMACY_BATCH_NOT_FOUND", "Không tìm thấy phiếu phát.");

        var itemRows = await conn.QueryAsync<dynamic>(
            @"SELECT di.batch_no, di.expiry_date, di.quantity,
                     COALESCE(d.name, d.name_vi) AS drug_name, d.unit AS unit
              FROM diab_his_pha_dispense_items di
              LEFT JOIN diab_his_pha_drugs d ON d.id = di.drug_id AND d.tenant_id = di.tenant_id
              WHERE di.dispense_record_id = @id AND di.tenant_id = @tenantId
              ORDER BY di.created_at ASC",
            new { id = q.DispenseRecordId, tenantId });

        var items = itemRows.Select((r, idx) => new DispenseReceiptItem(
            idx + 1,
            (string?)r.drug_name ?? "—",
            (string?)r.unit,
            (decimal)r.quantity,
            (string?)r.batch_no,
            r.expiry_date == null ? (DateOnly?)null : DateOnly.FromDateTime((DateTime)r.expiry_date))).ToList();

        var lh = await conn.QueryFirstOrDefaultAsync<Reports.LetterheadDto>(
            @"SELECT name AS ClinicName, cskcb_code AS CskcbCode, company_name AS CompanyName, address AS Address,
                     phone AS Phone, email AS Email, email_support AS EmailSupport, logo_url AS LogoUrl,
                     slogan AS Slogan, website AS Website
              FROM diab_his_sys_tenants WHERE id = @tenantId", new { tenantId });
        lh ??= new Reports.LetterheadDto("Pro-Diab HIS", null, null, null, null, null, null, null);

        var data = new DispenseReceiptData(
            lh, (string)record.id, (string)record.prescription_id,
            string.IsNullOrWhiteSpace((string)record.patient_name) ? null : (string)record.patient_name,
            (string?)record.patient_code,
            (DateTime)record.dispensed_at, (string?)record.note, items, (decimal)record.total_amount);

        var pdf = _builder.Build(data);
        return Result<byte[]>.Success(pdf);
    }
}
