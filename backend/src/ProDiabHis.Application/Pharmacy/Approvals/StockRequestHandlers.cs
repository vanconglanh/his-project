using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.Pharmacy.Approvals;

public static class StockRequestRules
{
    /// <summary>Trang thai yeu cau theo SL da chuyen (phieu chuyen da duyet): Da gui / Da chuyen mot phan / Da chuyen du.</summary>
    public static string? StatusFromQuantities(IReadOnlyList<(decimal Requested, decimal Transferred)> lines)
    {
        if (lines.Count == 0 || lines.All(l => l.Transferred <= 0)) return "SUBMITTED";
        return lines.All(l => l.Transferred >= l.Requested) ? "FULFILLED" : "PARTIAL";
    }
}

public record StockRequestLineRequest(string DrugId, decimal QtyRequested, string? Note);
public record StockRequestSaveRequest(int RequestingWarehouseId, DateOnly? NeedBy, string? Note, IReadOnlyList<StockRequestLineRequest> Items);

public record StockRequestLineDto(string Id, string DrugId, string? DrugCode, string? DrugName, string? Unit, string? PackUnit, int PackFactor,
    decimal? MinStock, decimal QtyRequested, decimal QtyTransferred, decimal RequestingStock, decimal SupplyingStock);

public record StockRequestDetailDto(string Id, string RequestNo, string Status, int RequestingWarehouseId, string? RequestingWarehouseCode,
    int SupplyingWarehouseId, string? SupplyingWarehouseCode, DateOnly? NeedBy, string? Note, string? RejectReason,
    string? MakerId, string? MakerName, DateTime CreatedAt, DateTime? SubmittedAt, DateTime? DecidedAt,
    IReadOnlyList<StockRequestLineDto> Items, IReadOnlyList<WhTransferListItemDto> Transfers);

public record StockRequestListItemDto(string Id, string RequestNo, string Status, string? RequestingWarehouseCode, string? SupplyingWarehouseCode,
    string? Summary, decimal QtyRequested, decimal QtyTransferred, DateOnly? NeedBy, string? MakerName, DateTime CreatedAt, string? RejectReason);

public record ListStockRequestsQuery(string? Status, int? WarehouseId, bool CanProcess, int Page, int PageSize) : IRequest<Result<PagedResult<StockRequestListItemDto>>>;
public record GetStockRequestQuery(string Id) : IRequest<Result<StockRequestDetailDto>>;
public record SaveStockRequestCommand(string? Id, StockRequestSaveRequest Request) : IRequest<Result<StockRequestDetailDto>>;
/// <summary>submit | reject (Reason) | create-transfer.</summary>
public record StockRequestActionCommand(string Id, string Action, string? Reason) : IRequest<Result<StockRequestDetailDto>>;
public record CreateTransferFromRequestCommand(string Id) : IRequest<Result<string>>;

internal static class StockRequestService
{
    public static async Task<StockRequestDetailDto?> LoadAsync(IDbConnection conn, int tenantId, string id)
    {
        var h = await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT r.*, rw.code AS rw_code, sw.code AS sw_code, mu.full_name AS maker_name
              FROM diab_his_pha_stock_requests r
              LEFT JOIN pha_warehouses rw ON rw.id = r.requesting_warehouse_id
              LEFT JOIN pha_warehouses sw ON sw.id = r.supplying_warehouse_id
              LEFT JOIN diab_his_sec_users mu ON mu.id = r.maker_id
              WHERE r.id = @id AND r.tenant_id = @tenantId AND r.deleted_at IS NULL", new { id, tenantId });
        if (h == null) return null;
        var rw = await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, (int)h.requesting_warehouse_id);
        var sw = await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, (int)h.supplying_warehouse_id);
        var rows = await conn.QueryAsync<dynamic>(
            @"SELECT ri.*, d.code AS drug_code, COALESCE(NULLIF(d.name_vi, ''), d.name) AS drug_name, d.unit, d.pack_unit,
                     COALESCE(d.pack_factor, 1) AS pack_factor, d.min_stock
              FROM diab_his_pha_stock_request_items ri LEFT JOIN diab_his_pha_drugs d ON d.id = ri.drug_id AND d.tenant_id = ri.tenant_id
              WHERE ri.request_id = @id AND ri.tenant_id = @tenantId ORDER BY ri.created_at, ri.id", new { id, tenantId });
        var items = new List<StockRequestLineDto>();
        foreach (var r in rows)
        {
            string drugId = r.drug_id;
            items.Add(new StockRequestLineDto((string)r.id, drugId, (string?)r.drug_code, (string?)r.drug_name, (string?)r.unit, (string?)r.pack_unit,
                Convert.ToInt32(r.pack_factor), r.min_stock == null ? null : (decimal?)Convert.ToDecimal(r.min_stock),
                Convert.ToDecimal(r.qty_requested), Convert.ToDecimal(r.qty_transferred),
                rw == null ? 0 : await WhTransferService.DrugQtyAsync(conn, tenantId, rw, drugId),
                sw == null ? 0 : await WhTransferService.DrugQtyAsync(conn, tenantId, sw, drugId)));
        }
        var transfers = (await conn.QueryAsync<dynamic>(
            @"SELECT t.id, t.transfer_no, t.status, fw.code AS from_code, tw.code AS to_code, t.created_at,
                     (SELECT COALESCE(SUM(ti.qty_requested), 0) FROM diab_his_pha_stock_transfer_items ti WHERE ti.transfer_id = t.id) AS qty
              FROM diab_his_pha_stock_transfers t
              LEFT JOIN pha_warehouses fw ON fw.id = t.from_warehouse_id LEFT JOIN pha_warehouses tw ON tw.id = t.to_warehouse_id
              WHERE t.request_id = @id AND t.tenant_id = @tenantId AND t.deleted_at IS NULL ORDER BY t.created_at", new { id, tenantId }))
            .Select(t => new WhTransferListItemDto((string)t.id, (string)t.transfer_no, (string)t.status, (string?)t.from_code, (string?)t.to_code,
                false, (string?)h.request_no, Convert.ToDecimal(t.qty), null, (DateTime)t.created_at)).ToList();

        return new StockRequestDetailDto((string)h.id, (string)h.request_no, (string)h.status, (int)h.requesting_warehouse_id, (string?)h.rw_code,
            (int)h.supplying_warehouse_id, (string?)h.sw_code, PurchasingShared.ToDateOnly(h.need_by), (string?)h.note, (string?)h.reject_reason,
            (string?)h.maker_id, (string?)h.maker_name, (DateTime)h.created_at, (DateTime?)h.submitted_at, (DateTime?)h.decided_at, items, transfers);
    }
}

/// <summary>Danh sach yeu cau xin hang. Nguoi khong co quyen xu ly (chi nhanh) chi thay yeu cau cua kho minh.</summary>
public class ListStockRequestsHandler : IRequestHandler<ListStockRequestsQuery, Result<PagedResult<StockRequestListItemDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    public ListStockRequestsHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch) { _db = db; _user = user; _branch = branch; }

    public async Task<Result<PagedResult<StockRequestListItemDto>>> Handle(ListStockRequestsQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var tenantId = _user.TenantId!.Value;
        var where = "r.tenant_id = @tenantId AND r.deleted_at IS NULL"
            + (string.IsNullOrWhiteSpace(q.Status) ? "" : " AND r.status = @status")
            + (q.WarehouseId is null ? "" : " AND r.requesting_warehouse_id = @wh");
        if (!q.CanProcess)
            where += @" AND (rw.branch_id = @branchId OR EXISTS (SELECT 1 FROM diab_his_pha_warehouse_staff s
                         WHERE s.tenant_id = r.tenant_id AND s.warehouse_id = r.requesting_warehouse_id AND s.user_id = @userId))";
        else
            where += " AND (r.status <> 'DRAFT' OR r.maker_id = @userId OR rw.branch_id = @branchId)";
        var prm = new { tenantId, status = q.Status, wh = q.WarehouseId, branchId = _branch.BranchId, userId = _user.UserId?.ToString(),
                        limit = q.PageSize, offset = (Math.Max(1, q.Page) - 1) * q.PageSize };
        const string from = "FROM diab_his_pha_stock_requests r LEFT JOIN pha_warehouses rw ON rw.id = r.requesting_warehouse_id LEFT JOIN pha_warehouses sw ON sw.id = r.supplying_warehouse_id";
        var total = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) {from} WHERE {where}", prm);
        var rows = await conn.QueryAsync<dynamic>(
            $@"SELECT r.id, r.request_no, r.status, rw.code AS rw_code, sw.code AS sw_code, r.need_by, r.created_at, r.reject_reason, mu.full_name AS maker_name,
                      (SELECT COALESCE(SUM(ri.qty_requested), 0) FROM diab_his_pha_stock_request_items ri WHERE ri.request_id = r.id) AS qreq,
                      (SELECT COALESCE(SUM(ri.qty_transferred), 0) FROM diab_his_pha_stock_request_items ri WHERE ri.request_id = r.id) AS qtr,
                      (SELECT GROUP_CONCAT(COALESCE(NULLIF(d.name_vi, ''), d.name) SEPARATOR ', ') FROM diab_his_pha_stock_request_items ri
                         LEFT JOIN diab_his_pha_drugs d ON d.id = ri.drug_id AND d.tenant_id = ri.tenant_id WHERE ri.request_id = r.id) AS summary
               {from} LEFT JOIN diab_his_sec_users mu ON mu.id = r.maker_id
               WHERE {where} ORDER BY r.created_at DESC LIMIT @limit OFFSET @offset", prm);
        var items = rows.Select(r => new StockRequestListItemDto((string)r.id, (string)r.request_no, (string)r.status, (string?)r.rw_code, (string?)r.sw_code,
            (string?)r.summary, Convert.ToDecimal(r.qreq), Convert.ToDecimal(r.qtr), PurchasingShared.ToDateOnly(r.need_by), (string?)r.maker_name,
            (DateTime)r.created_at, (string?)r.reject_reason)).ToList();
        return Result<PagedResult<StockRequestListItemDto>>.Success(new PagedResult<StockRequestListItemDto>(items, q.Page, q.PageSize, total));
    }
}

public class GetStockRequestHandler : IRequestHandler<GetStockRequestQuery, Result<StockRequestDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public GetStockRequestHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<StockRequestDetailDto>> Handle(GetStockRequestQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var d = await StockRequestService.LoadAsync(conn, _user.TenantId!.Value, q.Id);
        return d == null ? Result<StockRequestDetailDto>.Failure("STOCK_REQUEST_NOT_FOUND", "Không tìm thấy yêu cầu xin hàng") : Result<StockRequestDetailDto>.Success(d);
    }
}

public class SaveStockRequestHandler : IRequestHandler<SaveStockRequestCommand, Result<StockRequestDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public SaveStockRequestHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<StockRequestDetailDto>> Handle(SaveStockRequestCommand cmd, CancellationToken ct)
    {
        var r = cmd.Request;
        if (r.Items == null || r.Items.Count == 0 || r.Items.Any(i => i.QtyRequested <= 0))
            return Result<StockRequestDetailDto>.Failure("VALIDATION_ERROR", "Cần ít nhất một mặt hàng, SL yêu cầu lớn hơn 0");
        var tenantId = _user.TenantId!.Value;
        using var conn = (IDbConnection)_db.CreateConnection();
        conn.Open();
        var rw = await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, r.RequestingWarehouseId);
        if (rw == null || rw.IsCentral) return Result<StockRequestDetailDto>.Failure("VALIDATION_ERROR", "Kho yêu cầu phải là kho chi nhánh");
        var central = await WarehouseStockLedger.GetCentralAsync(conn, tenantId, null, rw.BranchId);
        if (central == null) return Result<StockRequestDetailDto>.Failure("WAREHOUSE_CENTRAL_REQUIRED", "Chưa cấu hình kho tổng");
        if (await WarehouseAccess.CheckAsync(conn, _user, tenantId, rw.Id) is { } denied)
            return Result<StockRequestDetailDto>.Failure("WAREHOUSE_NOT_ASSIGNED", denied);
        foreach (var it in r.Items.Select(i => i.DrugId).Distinct())
            if (await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM diab_his_pha_drugs WHERE id = @it AND tenant_id = @tenantId", new { it, tenantId }) == 0)
                return Result<StockRequestDetailDto>.Failure("PHARMACY_DRUG_NOT_FOUND", "Hàng phải có trong Danh mục hàng hóa");

        using var tx = conn.BeginTransaction();
        var id = cmd.Id;
        if (id == null)
        {
            id = Guid.NewGuid().ToString();
            var no = await WarehouseStockLedger.NextDocNoAsync(conn, tx, tenantId, "YC");
            await conn.ExecuteAsync(
                @"INSERT INTO diab_his_pha_stock_requests (id, tenant_id, request_no, requesting_warehouse_id, supplying_warehouse_id, status, need_by, note, maker_id, created_at, updated_at)
                  VALUES (@id, @tenantId, @no, @rw, @sw, 'DRAFT', @needBy, @note, @userId, NOW(), NOW())",
                new { id, tenantId, no, rw = rw.Id, sw = central.Id, needBy = r.NeedBy?.ToDateTime(TimeOnly.MinValue), note = r.Note, userId = _user.UserId?.ToString() }, tx);
        }
        else
        {
            if (await conn.ExecuteAsync(
                    "UPDATE diab_his_pha_stock_requests SET requesting_warehouse_id = @rw, need_by = @needBy, note = @note, updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId AND status = 'DRAFT'",
                    new { id, tenantId, rw = rw.Id, needBy = r.NeedBy?.ToDateTime(TimeOnly.MinValue), note = r.Note }, tx) == 0)
            { tx.Rollback(); return Result<StockRequestDetailDto>.Failure(ApprovalErrors.InvalidState, "Yêu cầu đã gửi không sửa được ở chi nhánh"); }
            await conn.ExecuteAsync("DELETE FROM diab_his_pha_stock_request_items WHERE request_id = @id AND tenant_id = @tenantId", new { id, tenantId }, tx);
        }
        foreach (var it in r.Items)
            await conn.ExecuteAsync(
                "INSERT INTO diab_his_pha_stock_request_items (id, tenant_id, request_id, drug_id, qty_requested, note, created_at) VALUES (UUID(), @tenantId, @id, @drugId, @qty, @note, NOW())",
                new { tenantId, id, drugId = it.DrugId, qty = it.QtyRequested, note = it.Note }, tx);
        tx.Commit();
        return Result<StockRequestDetailDto>.Success((await StockRequestService.LoadAsync(conn, tenantId, id))!);
    }
}

public class StockRequestActionHandler : IRequestHandler<StockRequestActionCommand, Result<StockRequestDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public StockRequestActionHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<StockRequestDetailDto>> Handle(StockRequestActionCommand cmd, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        var userId = _user.UserId?.ToString();
        using var conn = (IDbConnection)_db.CreateConnection();
        var d = await StockRequestService.LoadAsync(conn, tenantId, cmd.Id);
        if (d == null) return Result<StockRequestDetailDto>.Failure("STOCK_REQUEST_NOT_FOUND", "Không tìm thấy yêu cầu xin hàng");
        conn.Open();
        int rows;
        switch (cmd.Action)
        {
            case "submit":
                if (await WarehouseAccess.CheckAsync(conn, _user, tenantId, d.RequestingWarehouseId) is { } denied)
                    return Result<StockRequestDetailDto>.Failure("WAREHOUSE_NOT_ASSIGNED", denied);
                rows = await conn.ExecuteAsync(
                    "UPDATE diab_his_pha_stock_requests SET status = 'SUBMITTED', submitted_at = UTC_TIMESTAMP(), updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId AND status = 'DRAFT'",
                    new { id = cmd.Id, tenantId });
                break;
            case "reject":
                if (string.IsNullOrWhiteSpace(cmd.Reason) || cmd.Reason.Trim().Length < 3)
                    return Result<StockRequestDetailDto>.Failure(ApprovalErrors.ReasonRequired, "Từ chối bắt buộc ghi lý do");
                if (await WarehouseAccess.CheckAsync(conn, _user, tenantId, d.SupplyingWarehouseId) is { } denied2)
                    return Result<StockRequestDetailDto>.Failure("WAREHOUSE_NOT_ASSIGNED", denied2);
                rows = await conn.ExecuteAsync(
                    @"UPDATE diab_his_pha_stock_requests SET status = 'REJECTED', reject_reason = @reason, decided_by = @userId, decided_at = UTC_TIMESTAMP(), updated_at = NOW()
                      WHERE id = @id AND tenant_id = @tenantId AND status IN ('SUBMITTED', 'PARTIAL')",
                    new { id = cmd.Id, tenantId, reason = cmd.Reason.Trim(), userId });
                break;
            default:
                return Result<StockRequestDetailDto>.Failure(ApprovalErrors.InvalidState, "Thao tác không hợp lệ");
        }
        if (rows != 1) return Result<StockRequestDetailDto>.Failure(ApprovalErrors.InvalidState, "Yêu cầu không ở trạng thái phù hợp");
        return Result<StockRequestDetailDto>.Success((await StockRequestService.LoadAsync(conn, tenantId, cmd.Id))!);
    }
}

/// <summary>Kho tong lap phieu chuyen (Du thao) tu yeu cau: SL con thieu, lo goi y FEFO (bo lo qua han), gioi han theo ton kho tong.</summary>
public class CreateTransferFromRequestHandler : IRequestHandler<CreateTransferFromRequestCommand, Result<string>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public CreateTransferFromRequestHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<string>> Handle(CreateTransferFromRequestCommand cmd, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        using var conn = (IDbConnection)_db.CreateConnection();
        var d = await StockRequestService.LoadAsync(conn, tenantId, cmd.Id);
        if (d == null) return Result<string>.Failure("STOCK_REQUEST_NOT_FOUND", "Không tìm thấy yêu cầu xin hàng");
        if (d.Status is not ("SUBMITTED" or "PARTIAL"))
            return Result<string>.Failure(ApprovalErrors.InvalidState, "Chỉ lập phiếu chuyển từ yêu cầu Đã gửi / Đã chuyển một phần");
        var sw = (await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, d.SupplyingWarehouseId))!;
        // Tru SL dang nam tren phieu chuyen Du thao / Cho duyet cua yeu cau nay de khong lap trung.
        var planned = (await conn.QueryAsync<dynamic>(
            @"SELECT ti.drug_id, SUM(ti.qty_requested) AS qty FROM diab_his_pha_stock_transfer_items ti
              JOIN diab_his_pha_stock_transfers t ON t.id = ti.transfer_id AND t.tenant_id = ti.tenant_id
              WHERE t.request_id = @id AND t.tenant_id = @tenantId AND t.status IN ('DRAFT','PENDING_APPROVAL') AND t.deleted_at IS NULL
              GROUP BY ti.drug_id", new { id = cmd.Id, tenantId })).ToDictionary(r => (string)r.drug_id, r => Convert.ToDecimal((object?)r.qty));
        var lines = new List<WhTransferLineRequest>();
        foreach (var it in d.Items)
        {
            decimal remain = Convert.ToDecimal((object?)it.QtyRequested) - Convert.ToDecimal((object?)it.QtyTransferred) - planned.GetValueOrDefault((string)it.DrugId);
            if (remain <= 0) continue;
            foreach (var lot in (await WhTransferService.LotsAsync(conn, tenantId, sw, it.DrugId)).Where(l => !l.IsExpired && l.Quantity > 0))
            {
                decimal take = Math.Min(remain, Convert.ToDecimal(lot.Quantity));
                lines.Add(new WhTransferLineRequest(it.DrugId, lot.LotNo, take, null));
                remain -= take;
                if (remain <= 0) break;
            }
        }
        if (lines.Count == 0) return Result<string>.Failure("INSUFFICIENT_STOCK", $"{sw.Code} không còn lô dùng được cho các mặt hàng còn thiếu");
        return await WhTransferService.SaveDraftAsync(conn, _user, tenantId, null,
            new WhTransferSaveRequest(sw.Id, d.RequestingWarehouseId, $"Theo yêu cầu {d.RequestNo}", d.Id, lines));
    }
}
