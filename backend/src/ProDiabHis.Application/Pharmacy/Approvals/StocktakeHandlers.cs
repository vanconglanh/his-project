using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.Pharmacy.Approvals;

// ─── Quy tac thuan (unit test) ───────────────────────────────────────────────
public record StocktakeLineInput(decimal SystemQty, decimal? CountedQty, string? Reason, string? Label = null);

public static class StocktakeStatus
{
    public const string Draft = "DRAFT";
    public const string PendingApproval = "PENDING_APPROVAL";
    public const string Approved = "APPROVED";
    public const string Cancelled = "CANCELLED";
}

public static class StocktakeRules
{
    /// <summary>Chenh lech = dem - he thong; null khi chua dem.</summary>
    public static decimal? Difference(decimal systemQty, decimal? countedQty) => countedQty == null ? null : countedQty.Value - systemQty;

    /// <summary>Loi dong (null = hop le) khi gui duyet: phai dem du, SL nguyen khong am, dong lech bat buoc ly do.</summary>
    public static string? ValidateLine(StocktakeLineInput l)
    {
        var name = string.IsNullOrWhiteSpace(l.Label) ? "Dòng" : l.Label;
        if (l.CountedQty == null) return $"{name}: chưa nhập SL đếm";
        if (l.CountedQty < 0) return $"{name}: SL đếm không được âm";
        if (l.CountedQty != decimal.Truncate(l.CountedQty.Value)) return $"{name}: SL đếm phải là số nguyên (đơn vị dùng)";
        var diff = Difference(l.SystemQty, l.CountedQty)!.Value;
        if (diff != 0 && (string.IsNullOrWhiteSpace(l.Reason) || l.Reason.Trim().Length < 3))
            return $"{name}: lệch {diff:+0.##;-0.##} cần ghi lý do điều chỉnh";
        return null;
    }

    public static string? ValidateForSubmit(IReadOnlyList<StocktakeLineInput> lines)
    {
        if (lines.Count == 0) return "Phiên kiểm kê chưa có dòng hàng";
        foreach (var l in lines)
        {
            var e = ValidateLine(l);
            if (e != null) return e;
        }
        if (lines.All(l => Difference(l.SystemQty, l.CountedQty) == 0))
            return "Không có dòng lệch — không cần phiếu điều chỉnh. Hủy phiên hoặc ghi nhận khớp tồn.";
        return null;
    }
}

// ─── DTO ─────────────────────────────────────────────────────────────────────
public record StocktakeLineDto(
    string Id, string DrugId, string? DrugCode, string? DrugName, string? Unit, string? LotNo, DateOnly? ExpiryDate,
    decimal SystemQty, decimal? CountedQty, decimal? Difference, decimal? UnitCost, string? Reason, string? LineError);

public record StocktakeDetailDto(
    string Id, string Code, string? AdjustNo, string Status, int? WarehouseId, string? WarehouseCode, string? WarehouseName,
    DateOnly StocktakeDate, string? Note, string? MakerId, string? MakerName, DateTime CreatedAt, DateTime? SubmittedAt,
    string? ApprovedByName, DateTime? ApprovedAt, string? RejectReason, string? PendingApprovalId,
    int LineCount, int CountedLines, int DiffLines, decimal DiffValue, bool CanSubmit,
    IReadOnlyList<StocktakeLineDto> Items, IReadOnlyList<ApprovalLogDto> History);

public record StocktakeListItemDto(
    string Id, string Code, string? AdjustNo, string Status, int? WarehouseId, string? WarehouseCode, DateOnly StocktakeDate,
    int LineCount, int DiffLines, decimal DiffValue, string? MakerName, DateTime CreatedAt, DateTime? ApprovedAt, string? Note);

public record StocktakeCreateRequest(int WarehouseId, string? Note);
public record StocktakeCountLine(string ItemId, decimal? CountedQty, string? Reason);
public record StocktakeUpdateRequest(IReadOnlyList<StocktakeCountLine> Items, string? Note);

public record ListStocktakesQuery(string? Status, int? WarehouseId, int Page, int PageSize) : IRequest<Result<PagedResult<StocktakeListItemDto>>>;
public record GetStocktakeQuery(string Id) : IRequest<Result<StocktakeDetailDto>>;
public record CreateStocktakeCommand(StocktakeCreateRequest Body) : IRequest<Result<StocktakeDetailDto>>;
public record UpdateStocktakeCommand(string Id, StocktakeUpdateRequest Body) : IRequest<Result<StocktakeDetailDto>>;
public record StocktakeActionCommand(string Id, string Action) : IRequest<Result<StocktakeDetailDto>>;

public static class StocktakeErrors
{
    public const string NotFound = "STOCKTAKE_NOT_FOUND";
    public const string InvalidState = "STOCKTAKE_INVALID_STATE";
    public const string LineInvalid = "STOCKTAKE_LINE_INVALID";
    public const string WarehouseForbidden = "WAREHOUSE_ACCESS_DENIED";
    public const string AlreadyOpen = "STOCKTAKE_ALREADY_OPEN";
}

// ─── Service ─────────────────────────────────────────────────────────────────
public static class StocktakeService
{
    public static async Task<StocktakeDetailDto?> LoadAsync(IDbConnection conn, int tenantId, string id)
    {
        var h = await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT st.id, st.code, st.adjust_no, st.status, st.warehouse_id, w.code AS wh_code, w.name AS wh_name, st.stocktake_date, st.note,
                     COALESCE(st.maker_id, st.created_by) AS maker_id, mu.full_name AS maker_name, st.created_at, st.submitted_at,
                     au.full_name AS approver_name, st.approved_at, st.reject_reason
              FROM diab_his_pha_stocktakes st
              LEFT JOIN pha_warehouses w ON w.id = st.warehouse_id AND w.tenant_id = st.tenant_id
              LEFT JOIN diab_his_sec_users mu ON mu.id = COALESCE(st.maker_id, st.created_by)
              LEFT JOIN diab_his_sec_users au ON au.id = st.approved_by
              WHERE st.id = @id AND st.tenant_id = @tenantId AND st.deleted_at IS NULL", new { id, tenantId });
        if (h == null) return null;

        var rows = await conn.QueryAsync<dynamic>(
            @"SELECT i.id, i.drug_id, d.code AS drug_code, COALESCE(NULLIF(d.name_vi, ''), d.name) AS drug_name, d.unit,
                     i.lot_number, i.expiry_date, i.system_qty, i.counted_qty, i.unit_cost, COALESCE(i.reason, i.note) AS reason
              FROM diab_his_pha_stocktake_items i
              LEFT JOIN diab_his_pha_drugs d ON d.id = i.drug_id AND d.tenant_id = i.tenant_id
              WHERE i.stocktake_id = @id AND i.tenant_id = @tenantId AND i.deleted_at IS NULL
              ORDER BY drug_name, i.expiry_date, i.lot_number", new { id, tenantId });

        var items = new List<StocktakeLineDto>();
        foreach (var r in rows)
        {
            decimal sys = Convert.ToDecimal(r.system_qty);
            decimal? counted = r.counted_qty == null ? null : Convert.ToDecimal(r.counted_qty);
            string? reason = r.reason;
            string label = $"{(string?)r.drug_name ?? (string)r.drug_id} lô {(string?)r.lot_number ?? "—"}";
            items.Add(new StocktakeLineDto(r.id.ToString(), (string)r.drug_id, (string?)r.drug_code, (string?)r.drug_name, (string?)r.unit,
                (string?)r.lot_number, PurchasingShared.ToDateOnly(r.expiry_date), sys, counted, StocktakeRules.Difference(sys, counted),
                r.unit_cost == null ? null : Convert.ToDecimal(r.unit_cost), reason,
                StocktakeRules.ValidateLine(new StocktakeLineInput(sys, counted, reason, label))));
        }
        var inputs = items.Select(i => new StocktakeLineInput(i.SystemQty, i.CountedQty, i.Reason)).ToList();
        string status = h.status;
        var canSubmit = status == StocktakeStatus.Draft && StocktakeRules.ValidateForSubmit(inputs) == null;
        var diffLines = items.Count(i => (i.Difference ?? 0) != 0);
        var diffValue = items.Sum(i => (i.Difference ?? 0) * (i.UnitCost ?? 0));

        return new StocktakeDetailDto(
            (string)h.id, (string?)h.code ?? "", (string?)h.adjust_no, status, (int?)h.warehouse_id, (string?)h.wh_code, (string?)h.wh_name,
            DateOnly.FromDateTime((DateTime)h.stocktake_date), (string?)h.note, (string?)h.maker_id, (string?)h.maker_name,
            (DateTime)h.created_at, (DateTime?)h.submitted_at, (string?)h.approver_name, (DateTime?)h.approved_at, (string?)h.reject_reason,
            await PurchasingShared.PendingRequestIdAsync(conn, tenantId, ApprovalDocTypes.Adjustment, id),
            items.Count, items.Count(i => i.CountedQty != null), diffLines, diffValue, canSubmit, items,
            await PurchasingShared.HistoryAsync(conn, tenantId, ApprovalDocTypes.Adjustment, id));
    }

    public static StocktakeLineDto? FirstError(StocktakeDetailDto d) => d.Items.FirstOrDefault(i => i.LineError != null);
}

// ─── Handlers ────────────────────────────────────────────────────────────────
public class ListStocktakesHandler : IRequestHandler<ListStocktakesQuery, Result<PagedResult<StocktakeListItemDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public ListStocktakesHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<PagedResult<StocktakeListItemDto>>> Handle(ListStocktakesQuery q, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.PageSize, 1, 200);
        using var conn = (IDbConnection)_db.CreateConnection();
        const string where = @"st.tenant_id = @tenantId AND st.deleted_at IS NULL
              AND (@status IS NULL OR st.status = @status) AND (@wh IS NULL OR st.warehouse_id = @wh)";
        var p = new { tenantId, status = string.IsNullOrWhiteSpace(q.Status) ? null : q.Status, wh = q.WarehouseId, size, offset = (page - 1) * size };
        var total = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM diab_his_pha_stocktakes st WHERE {where}", p);
        var rows = await conn.QueryAsync<dynamic>(
            $@"SELECT st.id, st.code, st.adjust_no, st.status, st.warehouse_id, w.code AS wh_code, st.stocktake_date, st.note,
                      mu.full_name AS maker_name, st.created_at, st.approved_at,
                      (SELECT COUNT(*) FROM diab_his_pha_stocktake_items i WHERE i.stocktake_id = st.id AND i.tenant_id = st.tenant_id AND i.deleted_at IS NULL) AS line_count,
                      (SELECT COUNT(*) FROM diab_his_pha_stocktake_items i WHERE i.stocktake_id = st.id AND i.tenant_id = st.tenant_id AND i.deleted_at IS NULL
                          AND i.counted_qty IS NOT NULL AND i.counted_qty <> i.system_qty) AS diff_lines,
                      (SELECT COALESCE(SUM((i.counted_qty - i.system_qty) * COALESCE(i.unit_cost, 0)), 0) FROM diab_his_pha_stocktake_items i
                          WHERE i.stocktake_id = st.id AND i.tenant_id = st.tenant_id AND i.deleted_at IS NULL AND i.counted_qty IS NOT NULL) AS diff_value
               FROM diab_his_pha_stocktakes st
               LEFT JOIN pha_warehouses w ON w.id = st.warehouse_id AND w.tenant_id = st.tenant_id
               LEFT JOIN diab_his_sec_users mu ON mu.id = COALESCE(st.maker_id, st.created_by)
               WHERE {where}
               ORDER BY st.created_at DESC LIMIT @size OFFSET @offset", p);
        var items = rows.Select(r => new StocktakeListItemDto((string)r.id, (string?)r.code ?? "", (string?)r.adjust_no, (string)r.status,
            (int?)r.warehouse_id, (string?)r.wh_code, DateOnly.FromDateTime((DateTime)r.stocktake_date), Convert.ToInt32(r.line_count),
            Convert.ToInt32(r.diff_lines), Convert.ToDecimal(r.diff_value), (string?)r.maker_name, (DateTime)r.created_at,
            (DateTime?)r.approved_at, (string?)r.note)).ToList();
        return Result<PagedResult<StocktakeListItemDto>>.Success(new PagedResult<StocktakeListItemDto>(items, page, size, total));
    }
}

public class GetStocktakeHandler : IRequestHandler<GetStocktakeQuery, Result<StocktakeDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public GetStocktakeHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<StocktakeDetailDto>> Handle(GetStocktakeQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var d = await StocktakeService.LoadAsync(conn, _user.TenantId!.Value, q.Id);
        return d == null ? Result<StocktakeDetailDto>.Failure(StocktakeErrors.NotFound, "Không tìm thấy phiên kiểm kê") : Result<StocktakeDetailDto>.Success(d);
    }
}

/// <summary>Mo phien kiem ke: chup ton he thong theo lo cua kho tai thoi diem mo (dong co ton &gt; 0).</summary>
public class CreateStocktakeHandler : IRequestHandler<CreateStocktakeCommand, Result<StocktakeDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public CreateStocktakeHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<StocktakeDetailDto>> Handle(CreateStocktakeCommand cmd, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        var userId = _user.UserId?.ToString() ?? "";
        using var conn = (IDbConnection)_db.CreateConnection();
        var wh = await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, cmd.Body.WarehouseId);
        if (wh == null) return Result<StocktakeDetailDto>.Failure("WAREHOUSE_NOT_FOUND", "Không tìm thấy kho");
        var deny = await WarehouseAccess.CheckAsync(conn, _user, tenantId, wh.Id);
        if (deny != null) return Result<StocktakeDetailDto>.Failure(StocktakeErrors.WarehouseForbidden, deny);

        var open = await conn.ExecuteScalarAsync<string?>(
            "SELECT code FROM diab_his_pha_stocktakes WHERE tenant_id = @tenantId AND warehouse_id = @whId AND status IN ('DRAFT','PENDING_APPROVAL') AND deleted_at IS NULL LIMIT 1",
            new { tenantId, whId = wh.Id });
        if (open != null) return Result<StocktakeDetailDto>.Failure(StocktakeErrors.AlreadyOpen, $"Kho {wh.Code} đang có phiên kiểm kê {open} chưa xong");

        conn.Open();
        using var tx = conn.BeginTransaction();
        var id = Guid.NewGuid().ToString();
        var code = await WarehouseStockLedger.NextDocNoAsync(conn, tx, tenantId, "KK");
        await conn.ExecuteAsync(
            @"INSERT INTO diab_his_pha_stocktakes (id, tenant_id, code, stocktake_date, location, status, note, warehouse_id, maker_id, created_by, created_at, updated_at)
              VALUES (@id, @tenantId, @code, CURDATE(), @loc, 'DRAFT', @note, @whId, @userId, @userId, NOW(3), NOW(3))",
            new { id, tenantId, code, loc = wh.Code, note = cmd.Body.Note, whId = wh.Id, userId }, tx);
        await conn.ExecuteAsync(
            $@"INSERT INTO diab_his_pha_stocktake_items (id, tenant_id, stocktake_id, drug_id, lot_number, expiry_date, system_qty, counted_qty, difference, unit_cost, created_by, created_at, updated_at)
               SELECT UUID(), @tenantId, @id, s.drug_id, NULLIF(COALESCE(s.lot_number, ''), ''), MIN(DATE(s.exp_date)), CAST(SUM(s.quantity) AS SIGNED), NULL, NULL,
                      MAX(s.import_price), @userId, NOW(3), NOW(3)
               FROM diab_his_pha_stock s
               WHERE s.tenant_id = @tenantId AND {WarehouseStockLedger.InWarehouse} AND s.deleted_at IS NULL
               GROUP BY s.drug_id, COALESCE(s.lot_number, '')
               HAVING SUM(s.quantity) > 0",
            new { tenantId, id, userId, whId = wh.Id, whBranchId = wh.BranchId }, tx);
        await ApprovalEngine.LogAsync(conn, tx, tenantId, null, ApprovalDocTypes.Adjustment, id, "CREATE", userId,
            await ApprovalEngine.UserNameAsync(conn, userId, tx), null, null, StocktakeStatus.Draft);
        tx.Commit();
        return Result<StocktakeDetailDto>.Success((await StocktakeService.LoadAsync(conn, tenantId, id))!);
    }
}

/// <summary>Nhap SL dem + ly do lech (chi khi Du thao). Ton chua doi.</summary>
public class UpdateStocktakeHandler : IRequestHandler<UpdateStocktakeCommand, Result<StocktakeDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public UpdateStocktakeHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<StocktakeDetailDto>> Handle(UpdateStocktakeCommand cmd, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        var userId = _user.UserId?.ToString();
        using var conn = (IDbConnection)_db.CreateConnection();
        var d = await StocktakeService.LoadAsync(conn, tenantId, cmd.Id);
        if (d == null) return Result<StocktakeDetailDto>.Failure(StocktakeErrors.NotFound, "Không tìm thấy phiên kiểm kê");
        if (d.Status != StocktakeStatus.Draft) return Result<StocktakeDetailDto>.Failure(StocktakeErrors.InvalidState, "Chỉ sửa được phiên Dự thảo");
        if (d.WarehouseId is int whId)
        {
            var deny = await WarehouseAccess.CheckAsync(conn, _user, tenantId, whId);
            if (deny != null) return Result<StocktakeDetailDto>.Failure(StocktakeErrors.WarehouseForbidden, deny);
        }
        var known = d.Items.ToDictionary(i => i.Id, i => i.SystemQty);
        foreach (var l in cmd.Body.Items)
        {
            if (!known.ContainsKey(l.ItemId)) return Result<StocktakeDetailDto>.Failure(StocktakeErrors.LineInvalid, "Dòng kiểm kê không thuộc phiên này");
            if (l.CountedQty is < 0) return Result<StocktakeDetailDto>.Failure(StocktakeErrors.LineInvalid, "SL đếm không được âm");
            if (l.CountedQty is decimal c && c != decimal.Truncate(c))
                return Result<StocktakeDetailDto>.Failure(StocktakeErrors.LineInvalid, "SL đếm phải là số nguyên (đơn vị dùng)");
        }
        conn.Open();
        using var tx = conn.BeginTransaction();
        foreach (var l in cmd.Body.Items)
        {
            int? counted = l.CountedQty == null ? null : (int)l.CountedQty.Value;
            int? diff = counted == null ? null : counted - (int)known[l.ItemId];
            await conn.ExecuteAsync(
                @"UPDATE diab_his_pha_stocktake_items SET counted_qty = @counted, difference = @diff, reason = @reason, updated_by = @userId, updated_at = NOW(3)
                  WHERE id = @itemId AND stocktake_id = @id AND tenant_id = @tenantId",
                new { counted, diff, reason = string.IsNullOrWhiteSpace(l.Reason) ? null : l.Reason.Trim(), userId, itemId = l.ItemId, id = cmd.Id, tenantId }, tx);
        }
        await conn.ExecuteAsync(
            "UPDATE diab_his_pha_stocktakes SET note = @note, updated_by = @userId, updated_at = NOW(3) WHERE id = @id AND tenant_id = @tenantId AND status = 'DRAFT'",
            new { note = cmd.Body.Note, userId, id = cmd.Id, tenantId }, tx);
        tx.Commit();
        return Result<StocktakeDetailDto>.Success((await StocktakeService.LoadAsync(conn, tenantId, cmd.Id))!);
    }
}

/// <summary>Gui duyet phieu dieu chinh / thu hoi / huy phien.</summary>
public class StocktakeActionHandler : IRequestHandler<StocktakeActionCommand, Result<StocktakeDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public StocktakeActionHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<StocktakeDetailDto>> Handle(StocktakeActionCommand cmd, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        var userId = _user.UserId?.ToString() ?? "";
        using var conn = (IDbConnection)_db.CreateConnection();
        var d = await StocktakeService.LoadAsync(conn, tenantId, cmd.Id);
        if (d == null) return Result<StocktakeDetailDto>.Failure(StocktakeErrors.NotFound, "Không tìm thấy phiên kiểm kê");
        if (d.WarehouseId == null) return Result<StocktakeDetailDto>.Failure(StocktakeErrors.InvalidState, "Phiên kiểm kê cũ (không gắn kho) chỉ xem");
        var deny = await WarehouseAccess.CheckAsync(conn, _user, tenantId, d.WarehouseId.Value);
        if (deny != null) return Result<StocktakeDetailDto>.Failure(StocktakeErrors.WarehouseForbidden, deny);
        if (cmd.Action == "submit" && d.Status == StocktakeStatus.Draft)
        {
            var err = StocktakeRules.ValidateForSubmit(d.Items.Select(i => new StocktakeLineInput(i.SystemQty, i.CountedQty, i.Reason,
                $"{i.DrugName ?? i.DrugId} lô {i.LotNo ?? "—"}")).ToList());
            if (err != null) return Result<StocktakeDetailDto>.Failure(StocktakeErrors.LineInvalid, err);
        }
        conn.Open();
        using var tx = conn.BeginTransaction();
        try
        {
            var userName = await ApprovalEngine.UserNameAsync(conn, userId, tx);
            switch (cmd.Action)
            {
                case "submit":
                    if (await conn.ExecuteAsync(
                            "UPDATE diab_his_pha_stocktakes SET status = 'PENDING_APPROVAL', submitted_at = UTC_TIMESTAMP(), reject_reason = NULL, updated_at = NOW(3) WHERE id = @id AND tenant_id = @tenantId AND status = 'DRAFT'",
                            new { id = cmd.Id, tenantId }, tx) != 1)
                        throw new StockLedgerException(StocktakeErrors.InvalidState, "Phiên không còn ở Dự thảo");
                    await ApprovalEngine.SubmitAsync(conn, tx, tenantId, ApprovalDocTypes.Adjustment, cmd.Id, d.Code, d.WarehouseId,
                        $"{d.WarehouseCode} · {d.DiffLines} dòng lệch", d.MakerId ?? userId);
                    break;
                case "recall":
                    if (d.Status != StocktakeStatus.PendingApproval || !ApprovalRules.IsSameUser(d.MakerId, userId))
                        throw new StockLedgerException(StocktakeErrors.InvalidState, "Chỉ người lập thu hồi được phiếu đang Chờ duyệt");
                    await ApprovalEngine.CancelPendingAsync(conn, tx, tenantId, ApprovalDocTypes.Adjustment, cmd.Id, userId);
                    await conn.ExecuteAsync("UPDATE diab_his_pha_stocktakes SET status = 'DRAFT', updated_at = NOW(3) WHERE id = @id AND tenant_id = @tenantId", new { id = cmd.Id, tenantId }, tx);
                    break;
                case "cancel":
                    if (await conn.ExecuteAsync(
                            "UPDATE diab_his_pha_stocktakes SET status = 'CANCELLED', updated_at = NOW(3) WHERE id = @id AND tenant_id = @tenantId AND status = 'DRAFT'",
                            new { id = cmd.Id, tenantId }, tx) != 1)
                        throw new StockLedgerException(StocktakeErrors.InvalidState, "Chỉ hủy được phiên Dự thảo");
                    await ApprovalEngine.LogAsync(conn, tx, tenantId, null, ApprovalDocTypes.Adjustment, cmd.Id, "CANCEL", userId, userName, null, "DRAFT", "CANCELLED");
                    break;
                default:
                    throw new StockLedgerException(StocktakeErrors.InvalidState, "Thao tác không hợp lệ");
            }
            tx.Commit();
        }
        catch (StockLedgerException ex)
        {
            tx.Rollback();
            return Result<StocktakeDetailDto>.Failure(ex.Code, ex.Message);
        }
        return Result<StocktakeDetailDto>.Success((await StocktakeService.LoadAsync(conn, tenantId, cmd.Id))!);
    }
}

// ─── Engine: phieu dieu chinh ton ────────────────────────────────────────────
/// <summary>Duyet phieu dieu chinh: ghi chenh lech tung lo (+ tang, - giam, loai ADJUST) trong cung giao dich chot duyet.</summary>
public class StocktakeApprovalDocument : IApprovalDocument
{
    public string DocType => ApprovalDocTypes.Adjustment;

    public async Task ApplyApprovedAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string docId, string approverId)
    {
        var st = await conn.QueryFirstOrDefaultAsync<dynamic>(
            "SELECT id, code, status, warehouse_id FROM diab_his_pha_stocktakes WHERE id = @docId AND tenant_id = @tenantId FOR UPDATE",
            new { docId, tenantId }, tx);
        if (st == null || (string)st.status != StocktakeStatus.PendingApproval)
            throw new StockLedgerException(ApprovalErrors.AlreadyDecided, "Phiếu điều chỉnh không còn ở trạng thái Chờ duyệt");
        var wh = await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, (int)st.warehouse_id, tx)
                 ?? throw new StockLedgerException("WAREHOUSE_NOT_FOUND", "Không tìm thấy kho kiểm kê");
        var lines = await conn.QueryAsync<dynamic>(
            @"SELECT drug_id, lot_number, expiry_date, system_qty, counted_qty, unit_cost, reason FROM diab_his_pha_stocktake_items
              WHERE stocktake_id = @docId AND tenant_id = @tenantId AND deleted_at IS NULL AND counted_qty IS NOT NULL AND counted_qty <> system_qty",
            new { docId, tenantId }, tx);
        string code = st.code;
        foreach (var l in lines)
        {
            string drugId = l.drug_id;
            string? lot = l.lot_number;
            decimal diff = Convert.ToDecimal(l.counted_qty) - Convert.ToDecimal(l.system_qty);
            string reason = $"Kiểm kê {code}: {(string?)l.reason}";
            if (diff > 0)
            {
                DateOnly? exp = PurchasingShared.ToDateOnly(l.expiry_date);
                decimal? cost = l.unit_cost == null ? null : Convert.ToDecimal(l.unit_cost);
                await WarehouseStockLedger.IncreaseAsync(conn, tx, tenantId, wh, drugId, lot, exp, diff, cost, "ADJUST", "ADJUSTMENT", docId, reason);
            }
            else
            {
                await WarehouseStockLedger.DecreaseAsync(conn, tx, tenantId, wh, drugId, lot, -diff, "ADJUST", "ADJUSTMENT", docId, blockExpired: false, reason);
            }
        }
        var adjustNo = await WarehouseStockLedger.NextDocNoAsync(conn, tx, tenantId, "DC");
        await conn.ExecuteAsync(
            @"UPDATE diab_his_pha_stocktakes SET status = 'APPROVED', adjust_no = @adjustNo, approved_by = @approverId, approved_at = UTC_TIMESTAMP(), updated_at = NOW(3)
              WHERE id = @docId AND tenant_id = @tenantId AND status = 'PENDING_APPROVAL'",
            new { adjustNo, approverId, docId, tenantId }, tx);
    }

    public Task ApplyRejectedAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string docId, string reason) =>
        conn.ExecuteAsync(
            "UPDATE diab_his_pha_stocktakes SET status = 'DRAFT', reject_reason = @reason, updated_at = NOW(3) WHERE id = @docId AND tenant_id = @tenantId AND status = 'PENDING_APPROVAL'",
            new { docId, tenantId, reason }, tx);

    public async Task<IReadOnlyList<StockImpactLine>> GetImpactAsync(IDbConnection conn, int tenantId, string docId)
    {
        var rows = await conn.QueryAsync<dynamic>(
            @"SELECT w.code AS wh, i.drug_id, COALESCE(NULLIF(d.name_vi, ''), d.name) AS drug_name, i.lot_number, i.expiry_date,
                     (i.counted_qty - i.system_qty) AS diff, d.unit
              FROM diab_his_pha_stocktake_items i
              JOIN diab_his_pha_stocktakes st ON st.id = i.stocktake_id AND st.tenant_id = i.tenant_id
              LEFT JOIN pha_warehouses w ON w.id = st.warehouse_id
              LEFT JOIN diab_his_pha_drugs d ON d.id = i.drug_id AND d.tenant_id = i.tenant_id
              WHERE i.stocktake_id = @docId AND i.tenant_id = @tenantId AND i.deleted_at IS NULL
                AND i.counted_qty IS NOT NULL AND i.counted_qty <> i.system_qty", new { docId, tenantId });
        return rows.Select(r => new StockImpactLine((string?)r.wh ?? "", (string)r.drug_id, (string?)r.drug_name, (string?)r.lot_number,
            PurchasingShared.ToDateOnly(r.expiry_date), Convert.ToDecimal(r.diff), (string?)r.unit)).ToList();
    }
}
