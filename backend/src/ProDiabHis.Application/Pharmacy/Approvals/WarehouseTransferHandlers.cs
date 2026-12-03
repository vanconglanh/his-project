using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Pharmacy.StockTransfers;

namespace ProDiabHis.Application.Pharmacy.Approvals;

// ─── DTO ─────────────────────────────────────────────────────────────────────
public record WhTransferLineRequest(string DrugId, string LotNo, decimal Quantity, string? Note);
public record WhTransferSaveRequest(int FromWarehouseId, int ToWarehouseId, string? Reason, string? RequestId, IReadOnlyList<WhTransferLineRequest> Items);
public record WhReceiveLine(string ItemId, decimal QtyReceived, string? Reason);
public record WhReceiveRequest(IReadOnlyList<WhReceiveLine> Items, string? Note);

public record WhTransferLineDto(
    string Id, string DrugId, string? DrugCode, string? DrugName, string? Unit, string? PackUnit, int PackFactor,
    string? LotNo, DateOnly? ExpiryDate, decimal FromStock, decimal Quantity, decimal QtyShipped, decimal QtyReceived,
    string? ReceiveDiffReason, string? LineError);

public record WhTransferDetailDto(
    string Id, string TransferNo, string Status, int? FromWarehouseId, string? FromWarehouseCode, int? ToWarehouseId, string? ToWarehouseCode,
    string? FromLabel, string? ToLabel, bool IsLegacy, string? Reason, string? RequestId, string? RequestNo,
    string? MakerId, string? MakerName, DateTime CreatedAt, DateTime? SubmittedAt, string? ApprovedByName, DateTime? ApprovedAt,
    DateTime? ShippedAt, string? ReceivedByName, DateTime? ReceivedAt, string? ReceiveNote, string? RejectReason,
    IReadOnlyList<WhTransferLineDto> Items, IReadOnlyList<ApprovalLogDto> History, string? PendingApprovalId, bool CanSubmit);

public record WhTransferListItemDto(
    string Id, string TransferNo, string Status, string? FromLabel, string? ToLabel, bool IsLegacy, string? RequestNo,
    decimal TotalQty, string? MakerName, DateTime CreatedAt);

public record WarehouseLotDto(string LotNo, DateOnly? ExpiryDate, decimal Quantity, bool IsExpired, string? PackUnit, int PackFactor);

// ─── Queries / commands ──────────────────────────────────────────────────────
public record ListWhTransfersQuery(string? Status, int? WarehouseId, int Page, int PageSize) : IRequest<Result<PagedResult<WhTransferListItemDto>>>;
public record GetWhTransferQuery(string Id) : IRequest<Result<WhTransferDetailDto>>;
public record SaveWhTransferCommand(string? Id, WhTransferSaveRequest Request) : IRequest<Result<WhTransferDetailDto>>;
public record WhTransferActionCommand(string Id, string Action) : IRequest<Result<WhTransferDetailDto>>;
public record ReceiveWhTransferCommand(string Id, WhReceiveRequest Request) : IRequest<Result<WhTransferDetailDto>>;
public record ListWarehouseLotsQuery(int WarehouseId, string DrugId) : IRequest<Result<IReadOnlyList<WarehouseLotDto>>>;

/// <summary>Duoc si chi thao tac kho minh duoc gan (Cau hinh kho -> nhan su). Vai tro khac khong gioi han.</summary>
public static class WarehouseAccess
{
    public static async Task<bool> IsAssignedAsync(IDbConnection conn, int tenantId, string? userId, int warehouseId, IDbTransaction? tx = null) =>
        !string.IsNullOrEmpty(userId) && await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM diab_his_pha_warehouse_staff WHERE tenant_id = @tenantId AND user_id = @userId AND warehouse_id = @warehouseId",
            new { tenantId, userId, warehouseId }, tx) > 0;

    public static async Task<string?> CheckAsync(IDbConnection conn, ICurrentUser user, int tenantId, int warehouseId, IDbTransaction? tx = null)
    {
        if (!WarehouseStaffScope.AppliesTo(user.RoleCodes)) return null;
        return await IsAssignedAsync(conn, tenantId, user.UserId?.ToString(), warehouseId, tx)
            ? null : "Bạn chưa được gán vào kho này (Cấu hình kho → Nhân sự kho)";
    }
}

public static class WhTransferService
{
    public static async Task<decimal> LotQtyAsync(IDbConnection conn, int tenantId, WarehouseInfo wh, string drugId, string lot, IDbTransaction? tx = null) =>
        await conn.ExecuteScalarAsync<decimal?>(
            $@"SELECT SUM(s.quantity) FROM diab_his_pha_stock s WHERE s.tenant_id = @tenantId AND s.drug_id = @drugId
               AND COALESCE(s.lot_number, '') = @lot AND {WarehouseStockLedger.InWarehouse} AND s.deleted_at IS NULL",
            new { tenantId, drugId, lot, whId = wh.Id, whBranchId = wh.BranchId }, tx) ?? 0m;

    public static async Task<decimal> DrugQtyAsync(IDbConnection conn, int tenantId, WarehouseInfo wh, string drugId) =>
        await conn.ExecuteScalarAsync<decimal?>(
            $@"SELECT SUM(s.quantity) FROM diab_his_pha_stock s WHERE s.tenant_id = @tenantId AND s.drug_id = @drugId
               AND {WarehouseStockLedger.InWarehouse} AND s.deleted_at IS NULL AND (s.exp_date IS NULL OR s.exp_date >= CURDATE())",
            new { tenantId, drugId, whId = wh.Id, whBranchId = wh.BranchId }) ?? 0m;

    /// <summary>Lo con dung duoc cua hang trong kho, xep HSD gan nhat truoc (FEFO).</summary>
    public static async Task<IReadOnlyList<WarehouseLotDto>> LotsAsync(IDbConnection conn, int tenantId, WarehouseInfo wh, string drugId)
    {
        var rows = await conn.QueryAsync<dynamic>(
            $@"SELECT COALESCE(s.lot_number, '') AS lot_no, MIN(s.exp_date) AS exp_date, SUM(s.quantity) AS qty,
                      MAX(d.pack_unit) AS pack_unit, MAX(COALESCE(d.pack_factor, 1)) AS pack_factor
               FROM diab_his_pha_stock s LEFT JOIN diab_his_pha_drugs d ON d.id = s.drug_id AND d.tenant_id = s.tenant_id
               WHERE s.tenant_id = @tenantId AND s.drug_id = @drugId AND {WarehouseStockLedger.InWarehouse} AND s.deleted_at IS NULL AND s.quantity > 0
               GROUP BY COALESCE(s.lot_number, '') ORDER BY MIN(s.exp_date) IS NULL, MIN(s.exp_date)",
            new { tenantId, drugId, whId = wh.Id, whBranchId = wh.BranchId });
        return rows.Select(r =>
        {
            DateOnly? exp = r.exp_date is DateTime d ? DateOnly.FromDateTime(d) : null;
            return new WarehouseLotDto((string)r.lot_no, exp, Convert.ToDecimal(r.qty), exp != null && exp < DateOnly.FromDateTime(DateTime.Today),
                (string?)r.pack_unit, Convert.ToInt32(r.pack_factor));
        }).ToList();
    }

    /// <summary>Kiem tung dong: lo ton tai, khong qua han, tong SL theo lo khong vuot ton lo kho di.</summary>
    public static async Task<List<string?>> ValidateLinesAsync(IDbConnection conn, int tenantId, WarehouseInfo from,
        IReadOnlyList<(string DrugId, string Lot, decimal Qty)> lines, IDbTransaction? tx = null)
    {
        var errors = new List<string?>();
        var totals = lines.GroupBy(l => (l.DrugId, l.Lot.Trim())).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty));
        var cache = new Dictionary<(string, string), (decimal Qty, DateTime? Exp)>();
        foreach (var l in lines)
        {
            var key = (l.DrugId, l.Lot.Trim());
            if (!cache.TryGetValue(key, out var info))
            {
                var r = await conn.QueryFirstOrDefaultAsync<dynamic>(
                    $@"SELECT SUM(s.quantity) AS qty, MIN(s.exp_date) AS exp FROM diab_his_pha_stock s WHERE s.tenant_id = @tenantId AND s.drug_id = @drugId
                       AND COALESCE(s.lot_number, '') = @lot AND {WarehouseStockLedger.InWarehouse} AND s.deleted_at IS NULL",
                    new { tenantId, drugId = l.DrugId, lot = key.Item2, whId = from.Id, whBranchId = from.BranchId }, tx);
                info = (r?.qty == null ? 0m : Convert.ToDecimal(r.qty), (DateTime?)r?.exp);
                cache[key] = info;
            }
            if (l.Qty <= 0) errors.Add("Số lượng chuyển phải lớn hơn 0");
            else if (info.Exp is DateTime e && e.Date < DateTime.Today) errors.Add("Lô đã quá hạn, không chọn được");
            else if (totals[key] > info.Qty) errors.Add($"Vượt tồn lô: chuyển {totals[key]:0.##}, chỉ còn {info.Qty:0.##} ở {from.Code}");
            else errors.Add(null);
        }
        return errors;
    }

    /// <summary>Cap nhat SL da chuyen + trang thai yeu cau xin hang theo cac phieu chuyen da duyet (Dang chuyen / Da nhan).</summary>
    public static async Task RefreshRequestAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string? requestId)
    {
        if (string.IsNullOrEmpty(requestId)) return;
        await conn.ExecuteAsync(
            @"UPDATE diab_his_pha_stock_request_items ri
              SET qty_transferred = (
                  SELECT COALESCE(SUM(ti.qty_shipped), 0) FROM diab_his_pha_stock_transfer_items ti
                  JOIN diab_his_pha_stock_transfers t ON t.id = ti.transfer_id AND t.tenant_id = ti.tenant_id
                  WHERE t.request_id = ri.request_id AND t.tenant_id = ri.tenant_id AND ti.drug_id = ri.drug_id
                    AND t.status IN ('IN_TRANSIT', 'RECEIVED', 'PARTIALLY_RECEIVED', 'CLOSED') AND t.deleted_at IS NULL)
              WHERE ri.request_id = @requestId AND ri.tenant_id = @tenantId", new { requestId, tenantId }, tx);
        var rows = (await conn.QueryAsync<dynamic>(
            "SELECT qty_requested, qty_transferred FROM diab_his_pha_stock_request_items WHERE request_id = @requestId AND tenant_id = @tenantId",
            new { requestId, tenantId }, tx)).Select(r => ((decimal)Convert.ToDecimal(r.qty_requested), (decimal)Convert.ToDecimal(r.qty_transferred))).ToList();
        var next = StockRequestRules.StatusFromQuantities(rows);
        if (next != null)
            await conn.ExecuteAsync(
                "UPDATE diab_his_pha_stock_requests SET status = @next, updated_at = NOW() WHERE id = @requestId AND tenant_id = @tenantId AND status IN ('SUBMITTED','PARTIAL','FULFILLED')",
                new { next, requestId, tenantId }, tx);
    }

    public static async Task<WhTransferDetailDto?> LoadAsync(IDbConnection conn, int tenantId, string id)
    {
        var h = await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT t.*, fw.code AS from_code, tw.code AS to_code, fb.name AS from_branch, tb.name AS to_branch, rq.request_no,
                     mu.full_name AS maker_name, au.full_name AS approved_name, ru.full_name AS received_name
              FROM diab_his_pha_stock_transfers t
              LEFT JOIN pha_warehouses fw ON fw.id = t.from_warehouse_id
              LEFT JOIN pha_warehouses tw ON tw.id = t.to_warehouse_id
              LEFT JOIN diab_his_sys_branches fb ON fb.id = t.from_branch_id
              LEFT JOIN diab_his_sys_branches tb ON tb.id = t.to_branch_id
              LEFT JOIN diab_his_pha_stock_requests rq ON rq.id = t.request_id AND rq.tenant_id = t.tenant_id
              LEFT JOIN diab_his_sec_users mu ON mu.id = t.requested_by
              LEFT JOIN diab_his_sec_users au ON au.id = t.approved_by
              LEFT JOIN diab_his_sec_users ru ON ru.id = t.received_by
              WHERE t.id = @id AND t.tenant_id = @tenantId AND t.deleted_at IS NULL", new { id, tenantId });
        if (h == null) return null;
        string status = h.status;
        int? fromWh = h.from_warehouse_id, toWh = h.to_warehouse_id;
        var from = fromWh is int f ? await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, f) : null;

        var rows = (await conn.QueryAsync<dynamic>(
            @"SELECT ti.*, d.code AS drug_code, COALESCE(NULLIF(d.name_vi, ''), d.name) AS drug_name, d.unit, d.pack_unit, COALESCE(d.pack_factor, 1) AS pack_factor
              FROM diab_his_pha_stock_transfer_items ti LEFT JOIN diab_his_pha_drugs d ON d.id = ti.drug_id AND d.tenant_id = ti.tenant_id
              WHERE ti.transfer_id = @id AND ti.tenant_id = @tenantId ORDER BY ti.created_at, ti.id", new { id, tenantId })).ToList();

        List<string?> errors = rows.Select(_ => (string?)null).ToList();
        if (from != null && status == StockTransferStatus.Draft && rows.Count > 0)
            errors = await ValidateLinesAsync(conn, tenantId, from,
                rows.Select(r => ((string)r.drug_id, (string)((string?)r.lot_no ?? ""), (decimal)Convert.ToDecimal(r.qty_requested))).ToList());

        var items = new List<WhTransferLineDto>();
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            decimal fromStock = from != null ? await LotQtyAsync(conn, tenantId, from, (string)r.drug_id, (string?)r.lot_no ?? "") : 0m;
            items.Add(new WhTransferLineDto((string)r.id, (string)r.drug_id, (string?)r.drug_code, (string?)r.drug_name, (string?)r.unit,
                (string?)r.pack_unit, Convert.ToInt32(r.pack_factor), (string?)r.lot_no, PurchasingShared.ToDateOnly(r.expiry_date), fromStock,
                Convert.ToDecimal(r.qty_requested), Convert.ToDecimal(r.qty_shipped), Convert.ToDecimal(r.qty_received),
                (string?)r.receive_diff_reason, errors[i]));
        }

        var isLegacy = fromWh == null;
        return new WhTransferDetailDto((string)h.id, (string)h.transfer_no, status, fromWh, (string?)h.from_code, toWh, (string?)h.to_code,
            isLegacy ? (string?)h.from_branch : (string?)h.from_code, isLegacy ? (string?)h.to_branch : (string?)h.to_code, isLegacy,
            (string?)h.reason, (string?)h.request_id, (string?)h.request_no, (string?)h.requested_by, (string?)h.maker_name,
            (DateTime)h.created_at, (DateTime?)h.submitted_at ?? (DateTime?)h.requested_at, (string?)h.approved_name, (DateTime?)h.approved_at,
            (DateTime?)h.shipped_at, (string?)h.received_name, (DateTime?)h.received_at, (string?)h.receive_note,
            status == StockTransferStatus.Draft ? (string?)h.rejected_reason : null,
            items, await PurchasingShared.HistoryAsync(conn, tenantId, ApprovalDocTypes.Transfer, id),
            await PurchasingShared.PendingRequestIdAsync(conn, tenantId, ApprovalDocTypes.Transfer, id),
            !isLegacy && status == StockTransferStatus.Draft && items.Count > 0 && items.All(x => x.LineError == null));
    }

    /// <summary>Tao/sua phieu chuyen Du thao (kho di khac kho den). Dung chung cho "lap tu yeu cau".</summary>
    public static async Task<Result<string>> SaveDraftAsync(IDbConnection conn, ICurrentUser user, int tenantId, string? id, WhTransferSaveRequest r)
    {
        if (r.FromWarehouseId == r.ToWarehouseId)
            return Result<string>.Failure(StockTransferErrors.SameBranch, "Kho đi và kho đến phải khác nhau");
        if (r.Items == null || r.Items.Count == 0)
            return Result<string>.Failure(StockTransferErrors.EmptyItems, "Phiếu chuyển phải có ít nhất một dòng hàng");
        if (conn.State != ConnectionState.Open) conn.Open();
        var from = await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, r.FromWarehouseId);
        var to = await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, r.ToWarehouseId);
        if (from == null || to == null) return Result<string>.Failure("WAREHOUSE_NOT_FOUND", "Kho đi/kho đến không hợp lệ");
        if (await WarehouseAccess.CheckAsync(conn, user, tenantId, from.Id) is { } denied)
            return Result<string>.Failure(StockTransferErrors.WarehouseNotAssigned, denied);

        var errs = await ValidateLinesAsync(conn, tenantId, from, r.Items.Select(i => (i.DrugId, i.LotNo ?? "", i.Quantity)).ToList());
        var firstErr = errs.Select((e, i) => e == null ? null : $"Dòng {i + 1}: {e}").FirstOrDefault(e => e != null);
        if (firstErr != null) return Result<string>.Failure("STOCK_TRANSFER_LINE_INVALID", firstErr);

        using var tx = conn.BeginTransaction();
        var userId = user.UserId?.ToString();
        if (id == null)
        {
            id = Guid.NewGuid().ToString();
            var no = await WarehouseStockLedger.NextDocNoAsync(conn, tx, tenantId, "CK");
            await conn.ExecuteAsync(
                @"INSERT INTO diab_his_pha_stock_transfers (id, tenant_id, transfer_no, from_branch_id, to_branch_id, from_warehouse_id, to_warehouse_id,
                    request_id, status, reason, requested_by, created_by, created_at, updated_at)
                  VALUES (@id, @tenantId, @no, @fb, @tb, @fw, @tw, @requestId, 'DRAFT', @reason, @userId, @userId, NOW(), NOW())",
                new { id, tenantId, no, fb = from.BranchId, tb = to.BranchId, fw = from.Id, tw = to.Id, requestId = r.RequestId, reason = r.Reason, userId }, tx);
        }
        else
        {
            var rows = await conn.ExecuteAsync(
                @"UPDATE diab_his_pha_stock_transfers SET from_branch_id = @fb, to_branch_id = @tb, from_warehouse_id = @fw, to_warehouse_id = @tw,
                         reason = @reason, updated_at = NOW()
                  WHERE id = @id AND tenant_id = @tenantId AND status = 'DRAFT' AND deleted_at IS NULL",
                new { id, tenantId, fb = from.BranchId, tb = to.BranchId, fw = from.Id, tw = to.Id, reason = r.Reason }, tx);
            if (rows == 0) { tx.Rollback(); return Result<string>.Failure(StockTransferErrors.InvalidState, "Chỉ sửa được phiếu Dự thảo"); }
            await conn.ExecuteAsync("DELETE FROM diab_his_pha_stock_transfer_items WHERE transfer_id = @id AND tenant_id = @tenantId", new { id, tenantId }, tx);
        }
        decimal total = 0;
        foreach (var it in r.Items)
        {
            var lot = await conn.QueryFirstOrDefaultAsync<dynamic>(
                $@"SELECT MIN(s.exp_date) AS exp, MAX(s.import_price) AS price FROM diab_his_pha_stock s WHERE s.tenant_id = @tenantId AND s.drug_id = @drugId
                   AND COALESCE(s.lot_number, '') = @lot AND {WarehouseStockLedger.InWarehouse}",
                new { tenantId, drugId = it.DrugId, lot = (it.LotNo ?? "").Trim(), whId = from.Id, whBranchId = from.BranchId }, tx);
            decimal price = lot?.price == null ? 0m : Convert.ToDecimal(lot.price);
            total += price * it.Quantity;
            await conn.ExecuteAsync(
                @"INSERT INTO diab_his_pha_stock_transfer_items (id, transfer_id, tenant_id, drug_id, lot_no, expiry_date, qty_requested, unit_cost, note, created_at)
                  VALUES (UUID(), @id, @tenantId, @drugId, @lot, @exp, @qty, @price, @note, NOW())",
                new { id, tenantId, drugId = it.DrugId, lot = (it.LotNo ?? "").Trim(), exp = (DateTime?)lot?.exp, qty = it.Quantity, price, note = it.Note }, tx);
        }
        await conn.ExecuteAsync("UPDATE diab_his_pha_stock_transfers SET total_value = @total WHERE id = @id AND tenant_id = @tenantId", new { total, id, tenantId }, tx);
        tx.Commit();
        return Result<string>.Success(id);
    }
}

public class ListWhTransfersHandler : IRequestHandler<ListWhTransfersQuery, Result<PagedResult<WhTransferListItemDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public ListWhTransfersHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<PagedResult<WhTransferListItemDto>>> Handle(ListWhTransfersQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var tenantId = _user.TenantId!.Value;
        var where = "t.tenant_id = @tenantId AND t.deleted_at IS NULL"
            + (string.IsNullOrWhiteSpace(q.Status) ? "" : " AND t.status = @status")
            + (q.WarehouseId is null ? "" : " AND (t.from_warehouse_id = @wh OR t.to_warehouse_id = @wh)");
        var prm = new { tenantId, status = q.Status, wh = q.WarehouseId, limit = q.PageSize, offset = (Math.Max(1, q.Page) - 1) * q.PageSize };
        var total = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM diab_his_pha_stock_transfers t WHERE {where}", prm);
        var rows = await conn.QueryAsync<dynamic>(
            $@"SELECT t.id, t.transfer_no, t.status, t.from_warehouse_id, fw.code AS from_code, tw.code AS to_code, fb.name AS from_branch, tb.name AS to_branch,
                      rq.request_no, mu.full_name AS maker_name, t.created_at,
                      (SELECT COALESCE(SUM(ti.qty_requested), 0) FROM diab_his_pha_stock_transfer_items ti WHERE ti.transfer_id = t.id) AS total_qty
               FROM diab_his_pha_stock_transfers t
               LEFT JOIN pha_warehouses fw ON fw.id = t.from_warehouse_id
               LEFT JOIN pha_warehouses tw ON tw.id = t.to_warehouse_id
               LEFT JOIN diab_his_sys_branches fb ON fb.id = t.from_branch_id
               LEFT JOIN diab_his_sys_branches tb ON tb.id = t.to_branch_id
               LEFT JOIN diab_his_pha_stock_requests rq ON rq.id = t.request_id AND rq.tenant_id = t.tenant_id
               LEFT JOIN diab_his_sec_users mu ON mu.id = t.requested_by
               WHERE {where} ORDER BY t.created_at DESC LIMIT @limit OFFSET @offset", prm);
        var items = rows.Select(r =>
        {
            bool legacy = r.from_warehouse_id == null;
            return new WhTransferListItemDto((string)r.id, (string)r.transfer_no, (string)r.status,
                legacy ? (string?)r.from_branch : (string?)r.from_code, legacy ? (string?)r.to_branch : (string?)r.to_code, legacy,
                (string?)r.request_no, Convert.ToDecimal(r.total_qty), (string?)r.maker_name, (DateTime)r.created_at);
        }).ToList();
        return Result<PagedResult<WhTransferListItemDto>>.Success(new PagedResult<WhTransferListItemDto>(items, q.Page, q.PageSize, total));
    }
}

public class GetWhTransferHandler : IRequestHandler<GetWhTransferQuery, Result<WhTransferDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public GetWhTransferHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<WhTransferDetailDto>> Handle(GetWhTransferQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var dto = await WhTransferService.LoadAsync(conn, _user.TenantId!.Value, q.Id);
        return dto == null ? Result<WhTransferDetailDto>.Failure(StockTransferErrors.NotFound, "Không tìm thấy phiếu chuyển kho") : Result<WhTransferDetailDto>.Success(dto);
    }
}

public class SaveWhTransferHandler : IRequestHandler<SaveWhTransferCommand, Result<WhTransferDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public SaveWhTransferHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<WhTransferDetailDto>> Handle(SaveWhTransferCommand cmd, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var tenantId = _user.TenantId!.Value;
        var saved = await WhTransferService.SaveDraftAsync(conn, _user, tenantId, cmd.Id, cmd.Request);
        if (!saved.IsSuccess) return Result<WhTransferDetailDto>.Failure(saved.ErrorCode!, saved.ErrorMessage!);
        return Result<WhTransferDetailDto>.Success((await WhTransferService.LoadAsync(conn, tenantId, saved.Value!))!);
    }
}

/// <summary>submit | recall | cancel (Du thao).</summary>
public class WhTransferActionHandler : IRequestHandler<WhTransferActionCommand, Result<WhTransferDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public WhTransferActionHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<WhTransferDetailDto>> Handle(WhTransferActionCommand cmd, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        var userId = _user.UserId?.ToString() ?? "";
        using var conn = (IDbConnection)_db.CreateConnection();
        var d = await WhTransferService.LoadAsync(conn, tenantId, cmd.Id);
        if (d == null) return Result<WhTransferDetailDto>.Failure(StockTransferErrors.NotFound, "Không tìm thấy phiếu chuyển kho");
        if (d.IsLegacy) return Result<WhTransferDetailDto>.Failure(StockTransferErrors.InvalidState, "Phiếu điều chuyển theo chi nhánh (cũ) xử lý ở luồng cũ");
        if (cmd.Action == "submit" && !d.CanSubmit)
            return Result<WhTransferDetailDto>.Failure("STOCK_TRANSFER_LINE_INVALID",
                d.Items.FirstOrDefault(i => i.LineError != null)?.LineError ?? "Phiếu chưa đủ điều kiện gửi duyệt");
        conn.Open();
        using var tx = conn.BeginTransaction();
        try
        {
            switch (cmd.Action)
            {
                case "submit":
                    if (await conn.ExecuteAsync(
                            "UPDATE diab_his_pha_stock_transfers SET status = 'PENDING_APPROVAL', requires_approval = 1, submitted_at = UTC_TIMESTAMP(), requested_at = UTC_TIMESTAMP(), updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId AND status = 'DRAFT'",
                            new { id = cmd.Id, tenantId }, tx) != 1)
                        throw new StockLedgerException(StockTransferErrors.InvalidState, "Phiếu không còn ở Dự thảo");
                    await ApprovalEngine.SubmitAsync(conn, tx, tenantId, ApprovalDocTypes.Transfer, cmd.Id, d.TransferNo, d.FromWarehouseId,
                        $"{d.FromWarehouseCode} → {d.ToWarehouseCode}", d.MakerId ?? userId);
                    break;
                case "recall":
                    if (d.Status != StockTransferStatus.PendingApproval || !ApprovalRules.IsSameUser(d.MakerId, userId))
                        throw new StockLedgerException(StockTransferErrors.InvalidState, "Chỉ người lập thu hồi được phiếu đang Chờ duyệt");
                    await ApprovalEngine.CancelPendingAsync(conn, tx, tenantId, ApprovalDocTypes.Transfer, cmd.Id, userId);
                    await conn.ExecuteAsync("UPDATE diab_his_pha_stock_transfers SET status = 'DRAFT', updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId", new { id = cmd.Id, tenantId }, tx);
                    break;
                case "cancel":
                    if (await conn.ExecuteAsync(
                            "UPDATE diab_his_pha_stock_transfers SET status = 'CANCELLED', updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId AND status = 'DRAFT'",
                            new { id = cmd.Id, tenantId }, tx) != 1)
                        throw new StockLedgerException(StockTransferErrors.InvalidState, "Chỉ hủy được phiếu Dự thảo");
                    await ApprovalEngine.LogAsync(conn, tx, tenantId, null, ApprovalDocTypes.Transfer, cmd.Id, "CANCEL", userId, await ApprovalEngine.UserNameAsync(conn, userId, tx), null, "DRAFT", "CANCELLED");
                    break;
                default:
                    throw new StockLedgerException(StockTransferErrors.InvalidState, "Thao tác không hợp lệ");
            }
            tx.Commit();
        }
        catch (StockLedgerException ex)
        {
            tx.Rollback();
            return Result<WhTransferDetailDto>.Failure(ex.Code, ex.Message);
        }
        return Result<WhTransferDetailDto>.Success((await WhTransferService.LoadAsync(conn, tenantId, cmd.Id))!);
    }
}

/// <summary>
/// Kho den xac nhan nhan (K-303): SL thuc nhan tung dong, lech bat ly do; tang ton kho den theo dung lo/HSD
/// trong mot giao dich; chuyen trang thai co dieu kien IN_TRANSIT -> RECEIVED (khong nhan hai lan).
/// </summary>
public class ReceiveWhTransferHandler : IRequestHandler<ReceiveWhTransferCommand, Result<WhTransferDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public ReceiveWhTransferHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<WhTransferDetailDto>> Handle(ReceiveWhTransferCommand cmd, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        var userId = _user.UserId?.ToString() ?? "";
        using var conn = (IDbConnection)_db.CreateConnection();
        var d = await WhTransferService.LoadAsync(conn, tenantId, cmd.Id);
        if (d == null) return Result<WhTransferDetailDto>.Failure(StockTransferErrors.NotFound, "Không tìm thấy phiếu chuyển kho");
        if (d.IsLegacy || d.Status != StockTransferStatus.InTransit)
            return Result<WhTransferDetailDto>.Failure(StockTransferErrors.InvalidState, "Chỉ xác nhận nhận phiếu đang chuyển");
        conn.Open();
        if (await WarehouseAccess.CheckAsync(conn, _user, tenantId, d.ToWarehouseId!.Value) is { } denied)
            return Result<WhTransferDetailDto>.Failure(StockTransferErrors.WarehouseNotAssigned, denied);

        var input = (cmd.Request.Items ?? Array.Empty<WhReceiveLine>()).ToDictionary(i => i.ItemId);
        foreach (var it in d.Items)
        {
            var qty = input.TryGetValue(it.Id, out var x) ? x.QtyReceived : it.QtyShipped;
            if (qty < 0 || qty > it.QtyShipped)
                return Result<WhTransferDetailDto>.Failure("VALIDATION_ERROR", $"{it.DrugName}: SL thực nhận phải từ 0 đến {it.QtyShipped:0.##}");
            if (qty != it.QtyShipped && string.IsNullOrWhiteSpace(x?.Reason))
                return Result<WhTransferDetailDto>.Failure("VALIDATION_ERROR", $"{it.DrugName}: nhận lệch phải ghi lý do");
        }

        using var tx = conn.BeginTransaction();
        try
        {
            if (await conn.ExecuteAsync(
                    @"UPDATE diab_his_pha_stock_transfers SET status = 'RECEIVED', received_by = @userId, received_at = UTC_TIMESTAMP(), receive_note = @note, updated_at = NOW()
                      WHERE id = @id AND tenant_id = @tenantId AND status = 'IN_TRANSIT'",
                    new { id = cmd.Id, tenantId, userId, note = cmd.Request.Note }, tx) != 1)
                throw new StockLedgerException(ApprovalErrors.AlreadyDecided, "Phiếu đã được xác nhận nhận");
            var to = (await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, d.ToWarehouseId!.Value, tx))!;
            foreach (var g in d.Items.GroupBy(i => (i.DrugId, i.LotNo ?? "")))
            {
                decimal qty = 0;
                foreach (var it in g)
                {
                    var line = input.TryGetValue(it.Id, out var x) ? x : null;
                    var q = line?.QtyReceived ?? it.QtyShipped;
                    qty += q;
                    await conn.ExecuteAsync(
                        "UPDATE diab_his_pha_stock_transfer_items SET qty_received = @q, receive_diff_reason = @reason WHERE id = @itemId AND tenant_id = @tenantId",
                        new { q, reason = q != it.QtyShipped ? line?.Reason : null, itemId = it.Id, tenantId }, tx);
                }
                await WarehouseStockLedger.IncreaseAsync(conn, tx, tenantId, to, g.Key.DrugId, g.Key.Item2, g.First().ExpiryDate, qty, null,
                    "TRANSFER", "TRANSFER_IN", cmd.Id, $"Nhận {d.TransferNo}");
            }
            await ApprovalEngine.LogAsync(conn, tx, tenantId, null, ApprovalDocTypes.Transfer, cmd.Id, "RECEIVE", userId,
                await ApprovalEngine.UserNameAsync(conn, userId, tx), cmd.Request.Note, "IN_TRANSIT", "RECEIVED");
            tx.Commit();
        }
        catch (StockLedgerException ex)
        {
            tx.Rollback();
            return Result<WhTransferDetailDto>.Failure(ex.Code, ex.Message);
        }
        return Result<WhTransferDetailDto>.Success((await WhTransferService.LoadAsync(conn, tenantId, cmd.Id))!);
    }
}

public class ListWarehouseLotsHandler : IRequestHandler<ListWarehouseLotsQuery, Result<IReadOnlyList<WarehouseLotDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public ListWarehouseLotsHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<IReadOnlyList<WarehouseLotDto>>> Handle(ListWarehouseLotsQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var tenantId = _user.TenantId!.Value;
        var wh = await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, q.WarehouseId);
        if (wh == null) return Result<IReadOnlyList<WarehouseLotDto>>.Failure("WAREHOUSE_NOT_FOUND", "Không tìm thấy kho");
        return Result<IReadOnlyList<WarehouseLotDto>>.Success(await WhTransferService.LotsAsync(conn, tenantId, wh, q.DrugId));
    }
}

/// <summary>Duyet phieu chuyen kho (K-303): giam ton kho di theo lo (chan qua han, vuot ton) -> Dang chuyen.</summary>
public class TransferApprovalDocument : IApprovalDocument
{
    public string DocType => ApprovalDocTypes.Transfer;

    public async Task ApplyApprovedAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string docId, string approverId)
    {
        var t = await conn.QueryFirstOrDefaultAsync<dynamic>(
            "SELECT id, transfer_no, status, from_warehouse_id, request_id FROM diab_his_pha_stock_transfers WHERE id = @docId AND tenant_id = @tenantId FOR UPDATE",
            new { docId, tenantId }, tx);
        if (t == null || (string)t.status != StockTransferStatus.PendingApproval)
            throw new StockLedgerException(ApprovalErrors.AlreadyDecided, "Phiếu chuyển không còn ở trạng thái Chờ duyệt");
        var from = await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, (int)t.from_warehouse_id, tx)
                   ?? throw new StockLedgerException("WAREHOUSE_NOT_FOUND", "Không tìm thấy kho đi");
        var lines = await conn.QueryAsync<dynamic>(
            "SELECT drug_id, COALESCE(lot_no, '') AS lot_no, SUM(qty_requested) AS qty FROM diab_his_pha_stock_transfer_items WHERE transfer_id = @docId AND tenant_id = @tenantId GROUP BY drug_id, COALESCE(lot_no, '')",
            new { docId, tenantId }, tx);
        foreach (var l in lines)
        {
            string drugId = l.drug_id, lotNo = l.lot_no, transferNo = t.transfer_no;
            decimal qty = Convert.ToDecimal(l.qty);
            await WarehouseStockLedger.DecreaseAsync(conn, tx, tenantId, from, drugId, lotNo, qty,
                "TRANSFER", "TRANSFER_OUT", docId, blockExpired: true, $"Chuyển đi {transferNo}");
        }
        await conn.ExecuteAsync("UPDATE diab_his_pha_stock_transfer_items SET qty_shipped = qty_requested WHERE transfer_id = @docId AND tenant_id = @tenantId", new { docId, tenantId }, tx);
        await conn.ExecuteAsync(
            @"UPDATE diab_his_pha_stock_transfers SET status = 'IN_TRANSIT', approved_by = @approverId, approved_at = UTC_TIMESTAMP(),
                     shipped_by = @approverId, shipped_at = UTC_TIMESTAMP(), updated_at = NOW()
              WHERE id = @docId AND tenant_id = @tenantId AND status = 'PENDING_APPROVAL'", new { docId, tenantId, approverId }, tx);
        await WhTransferService.RefreshRequestAsync(conn, tx, tenantId, (string?)t.request_id);
    }

    public Task ApplyRejectedAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string docId, string reason) =>
        conn.ExecuteAsync(
            "UPDATE diab_his_pha_stock_transfers SET status = 'DRAFT', rejected_reason = @reason, updated_at = NOW() WHERE id = @docId AND tenant_id = @tenantId AND status = 'PENDING_APPROVAL'",
            new { docId, tenantId, reason }, tx);

    public async Task<IReadOnlyList<StockImpactLine>> GetImpactAsync(IDbConnection conn, int tenantId, string docId)
    {
        var rows = await conn.QueryAsync<dynamic>(
            @"SELECT fw.code AS wh, ti.drug_id, COALESCE(NULLIF(d.name_vi, ''), d.name) AS drug_name, ti.lot_no, ti.expiry_date, ti.qty_requested, d.unit
              FROM diab_his_pha_stock_transfer_items ti
              JOIN diab_his_pha_stock_transfers t ON t.id = ti.transfer_id AND t.tenant_id = ti.tenant_id
              LEFT JOIN pha_warehouses fw ON fw.id = t.from_warehouse_id
              LEFT JOIN diab_his_pha_drugs d ON d.id = ti.drug_id AND d.tenant_id = ti.tenant_id
              WHERE ti.transfer_id = @docId AND ti.tenant_id = @tenantId", new { docId, tenantId });
        return rows.Select(r => new StockImpactLine((string?)r.wh ?? "", (string)r.drug_id, (string?)r.drug_name, (string?)r.lot_no,
            PurchasingShared.ToDateOnly(r.expiry_date), -Convert.ToDecimal(r.qty_requested), (string?)r.unit)).ToList();
    }
}
