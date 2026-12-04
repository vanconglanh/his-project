using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.Pharmacy.Approvals;

/// <summary>Trang thai PO theo Figma 03.x (K-202). Nhan mot phan / Da nhan du tu tinh tu GRN da duyet.</summary>
public static class PoStatus
{
    public const string Draft = "DRAFT";
    public const string Pending = "PENDING";
    public const string Approved = "APPROVED";
    public const string Sent = "SENT";
    public const string Partial = "PARTIAL";
    public const string Received = "RECEIVED";
    public const string Cancelled = "CANCELLED";
}

public record GetPoDetailQuery(string Id) : IRequest<Result<PoDetailDto>>;
public record ListPoQuery(string? Status, string? Search, int Page, int PageSize) : IRequest<Result<PagedResult<PoListItemDto>>>;
public record SavePoCommand(string? Id, PoSaveRequest Request) : IRequest<Result<PoDetailDto>>;
public record PoActionCommand(string Id, string Action) : IRequest<Result<PoDetailDto>>;

internal static class PurchasingShared
{
    public static async Task<IReadOnlyList<ApprovalLogDto>> HistoryAsync(IDbConnection conn, int tenantId, string docType, string docId)
    {
        var rows = await conn.QueryAsync<dynamic>(
            @"SELECT action, actor_name, reason, before_status, after_status, created_at FROM diab_his_pha_approval_logs
              WHERE tenant_id = @tenantId AND doc_type = @docType AND doc_id = @docId ORDER BY created_at, id",
            new { tenantId, docType, docId });
        return rows.Select(r => new ApprovalLogDto((string)r.action, (string?)r.actor_name, (string?)r.reason,
            (string?)r.before_status, (string?)r.after_status, (DateTime)r.created_at)).ToList();
    }

    public static Task<string?> PendingRequestIdAsync(IDbConnection conn, int tenantId, string docType, string docId) =>
        conn.ExecuteScalarAsync<string?>(
            "SELECT id FROM diab_his_pha_approval_requests WHERE tenant_id = @tenantId AND doc_type = @docType AND doc_id = @docId AND status = 'PENDING' LIMIT 1",
            new { tenantId, docType, docId });

    public static Task<string?> LastRejectReasonAsync(IDbConnection conn, int tenantId, string docType, string docId) =>
        conn.ExecuteScalarAsync<string?>(
            @"SELECT reject_reason FROM diab_his_pha_approval_requests WHERE tenant_id = @tenantId AND doc_type = @docType AND doc_id = @docId
              ORDER BY created_at DESC LIMIT 1",
            new { tenantId, docType, docId });

    public static DateOnly? ToDateOnly(object? v) => v is DateTime d ? DateOnly.FromDateTime(d) : null;
}

public class GetPoDetailHandler : IRequestHandler<GetPoDetailQuery, Result<PoDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public GetPoDetailHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<PoDetailDto>> Handle(GetPoDetailQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var dto = await LoadAsync(conn, _user.TenantId!.Value, q.Id);
        return dto == null ? Result<PoDetailDto>.Failure("PURCHASE_ORDER_NOT_FOUND", "Không tìm thấy đơn đặt hàng") : Result<PoDetailDto>.Success(dto);
    }

    public static async Task<PoDetailDto?> LoadAsync(IDbConnection conn, int tenantId, string id)
    {
        var h = await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT po.id, po.order_no, po.supplier_id, s.name AS supplier_name, po.warehouse_id, w.code AS warehouse_code,
                     po.status, po.contract_no, po.expected_delivery, po.note, po.total_amount, po.maker_id,
                     mu.full_name AS maker_name, po.created_at, po.submitted_at, au.full_name AS approved_by_name, po.approved_at, po.sent_at
              FROM diab_his_pha_purchase_orders po
              LEFT JOIN diab_his_pha_suppliers s ON s.id = po.supplier_id
              LEFT JOIN pha_warehouses w ON w.id = po.warehouse_id
              LEFT JOIN diab_his_sec_users mu ON mu.id = po.maker_id
              LEFT JOIN diab_his_sec_users au ON au.id = po.approved_by
              WHERE po.id = @id AND po.tenant_id = @tenantId AND po.deleted_at IS NULL",
            new { id, tenantId });
        if (h == null) return null;

        var items = (await conn.QueryAsync<dynamic>(
            @"SELECT i.id, i.drug_id, d.code AS drug_code, COALESCE(NULLIF(d.name_vi, ''), d.name) AS drug_name, d.unit,
                     COALESCE(i.pack_unit, d.pack_unit) AS pack_unit, COALESCE(i.pack_factor, d.pack_factor, 1) AS pack_factor,
                     i.quantity_ordered, i.quantity_received, i.unit_price
              FROM diab_his_pha_purchase_order_items i
              LEFT JOIN diab_his_pha_drugs d ON d.id = i.drug_id AND d.tenant_id = i.tenant_id
              WHERE i.purchase_order_id = @id AND i.tenant_id = @tenantId AND i.deleted_at IS NULL
              ORDER BY i.created_at", new { id, tenantId }))
            .Select(r => new PoLineDto((string)r.id, r.drug_id.ToString(), (string?)r.drug_code, (string?)r.drug_name, (string?)r.unit,
                (string?)r.pack_unit, Convert.ToInt32(r.pack_factor), (decimal)r.quantity_ordered, (decimal)r.quantity_received,
                (decimal)r.unit_price, Math.Round((decimal)r.quantity_ordered * (decimal)r.unit_price, 2))).ToList();

        var grns = (await conn.QueryAsync<dynamic>(
            @"SELECT g.id, g.grn_no, g.status, g.approved_at, g.received_at,
                     (SELECT COALESCE(SUM(gi.base_quantity), 0) FROM diab_his_pha_grn_items gi WHERE gi.grn_id = g.id AND gi.tenant_id = g.tenant_id) AS qty
              FROM diab_his_pha_grn g WHERE g.purchase_order_id = @id AND g.tenant_id = @tenantId AND g.deleted_at IS NULL
              ORDER BY g.created_at", new { id, tenantId }))
            .Select(r => new LinkedDocDto((string)r.id, (string?)r.grn_no ?? "", (string)r.status, (DateTime?)r.approved_at ?? (DateTime?)r.received_at, (decimal?)r.qty))
            .ToList();

        string status = h.status;
        return new PoDetailDto((string)h.id, (string?)h.order_no, (string)h.supplier_id, (string?)h.supplier_name, (int)h.warehouse_id,
            (string?)h.warehouse_code, status, (string?)h.contract_no, PurchasingShared.ToDateOnly(h.expected_delivery), (string?)h.note,
            (decimal)h.total_amount, (string?)h.maker_id, (string?)h.maker_name, (DateTime)h.created_at, (DateTime?)h.submitted_at,
            (string?)h.approved_by_name, (DateTime?)h.approved_at, (DateTime?)h.sent_at,
            status == PoStatus.Draft ? await PurchasingShared.LastRejectReasonAsync(conn, tenantId, ApprovalDocTypes.PurchaseOrder, id) : null,
            items, grns, await PurchasingShared.HistoryAsync(conn, tenantId, ApprovalDocTypes.PurchaseOrder, id),
            await PurchasingShared.PendingRequestIdAsync(conn, tenantId, ApprovalDocTypes.PurchaseOrder, id));
    }
}

public class ListPoHandler : IRequestHandler<ListPoQuery, Result<PagedResult<PoListItemDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public ListPoHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<PagedResult<PoListItemDto>>> Handle(ListPoQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var tenantId = _user.TenantId!.Value;
        var where = "po.tenant_id = @tenantId AND po.deleted_at IS NULL"
            + (string.IsNullOrWhiteSpace(q.Status) ? "" : " AND po.status = @status")
            + (string.IsNullOrWhiteSpace(q.Search) ? "" : " AND (po.order_no LIKE @search OR s.name LIKE @search)");
        var prm = new { tenantId, status = q.Status, search = $"%{q.Search}%", limit = q.PageSize, offset = (Math.Max(1, q.Page) - 1) * q.PageSize };
        var total = await conn.ExecuteScalarAsync<int>(
            $"SELECT COUNT(*) FROM diab_his_pha_purchase_orders po LEFT JOIN diab_his_pha_suppliers s ON s.id = po.supplier_id WHERE {where}", prm);
        var rows = await conn.QueryAsync<dynamic>(
            $@"SELECT po.id, po.order_no, s.name AS supplier_name, w.code AS warehouse_code, po.status, po.total_amount,
                      po.expected_delivery, mu.full_name AS maker_name, po.created_at
               FROM diab_his_pha_purchase_orders po
               LEFT JOIN diab_his_pha_suppliers s ON s.id = po.supplier_id
               LEFT JOIN pha_warehouses w ON w.id = po.warehouse_id
               LEFT JOIN diab_his_sec_users mu ON mu.id = po.maker_id
               WHERE {where} ORDER BY po.created_at DESC LIMIT @limit OFFSET @offset", prm);
        var items = rows.Select(r => new PoListItemDto((string)r.id, (string?)r.order_no, (string?)r.supplier_name, (string?)r.warehouse_code,
            (string)r.status, (decimal)r.total_amount, PurchasingShared.ToDateOnly(r.expected_delivery), (string?)r.maker_name, (DateTime)r.created_at)).ToList();
        return Result<PagedResult<PoListItemDto>>.Success(new PagedResult<PoListItemDto>(items, q.Page, q.PageSize, total));
    }
}

/// <summary>Tao/sua PO Du thao. Kho nhan luon la kho tong (khong tin input client). Hang phai co trong danh muc.</summary>
public class SavePoHandler : IRequestHandler<SavePoCommand, Result<PoDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public SavePoHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<PoDetailDto>> Handle(SavePoCommand cmd, CancellationToken ct)
    {
        var r = cmd.Request;
        if (string.IsNullOrWhiteSpace(r.SupplierId))
            return Result<PoDetailDto>.Failure("VALIDATION_ERROR", "Chọn nhà cung cấp");
        if (r.Items == null || r.Items.Count == 0)
            return Result<PoDetailDto>.Failure("VALIDATION_ERROR", "PO cần ít nhất một dòng hàng");
        if (r.Items.Any(i => i.QuantityOrdered <= 0 || i.UnitPrice < 0))
            return Result<PoDetailDto>.Failure("VALIDATION_ERROR", "Số lượng đặt phải lớn hơn 0, đơn giá không âm");

        var tenantId = _user.TenantId!.Value;
        var userId = _user.UserId?.ToString();
        using var conn = (IDbConnection)_db.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var central = await WarehouseStockLedger.GetCentralAsync(conn, tenantId, tx);
        if (central == null)
        {
            tx.Rollback();
            return Result<PoDetailDto>.Failure("WAREHOUSE_CENTRAL_REQUIRED", "Chưa cấu hình kho tổng (Cấu hình kho)");
        }
        var supplierOk = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM diab_his_pha_suppliers WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
            new { id = r.SupplierId, tenantId }, tx);
        if (supplierOk == 0) { tx.Rollback(); return Result<PoDetailDto>.Failure("SUPPLIER_NOT_FOUND", "Không tìm thấy nhà cung cấp"); }

        var drugs = new Dictionary<string, (string? PackUnit, int Factor)>();
        foreach (var it in r.Items)
        {
            if (drugs.ContainsKey(it.DrugId)) continue;
            var d = await conn.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT pack_unit, COALESCE(pack_factor, 1) AS pack_factor FROM diab_his_pha_drugs WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
                new { id = it.DrugId, tenantId }, tx);
            if (d == null) { tx.Rollback(); return Result<PoDetailDto>.Failure("PHARMACY_DRUG_NOT_FOUND", "Hàng phải có sẵn trong Danh mục hàng hóa"); }
            drugs[it.DrugId] = ((string?)d.pack_unit, Math.Max(1, Convert.ToInt32(d.pack_factor)));
        }

        var total = r.Items.Sum(i => Math.Round(i.QuantityOrdered * i.UnitPrice, 2));
        var id = cmd.Id;
        if (id == null)
        {
            id = Guid.NewGuid().ToString();
            var no = await WarehouseStockLedger.NextDocNoAsync(conn, tx, tenantId, "PO");
            await conn.ExecuteAsync(
                @"INSERT INTO diab_his_pha_purchase_orders (id, tenant_id, branch_id, supplier_id, warehouse_id, order_no, ordered_at, expected_delivery,
                    status, total_amount, note, contract_no, maker_id, created_at, updated_at)
                  VALUES (@id, @tenantId, NULL, @supplierId, @wh, @no, NOW(), @exp, 'DRAFT', @total, @note, @contract, @userId, NOW(), NOW())",
                new { id, tenantId, supplierId = r.SupplierId, wh = central.Id, no, exp = r.ExpectedDelivery?.ToDateTime(TimeOnly.MinValue),
                      total, note = r.Note, contract = r.ContractNo, userId }, tx);
        }
        else
        {
            var rows = await conn.ExecuteAsync(
                @"UPDATE diab_his_pha_purchase_orders SET supplier_id = @supplierId, expected_delivery = @exp, total_amount = @total, note = @note,
                         contract_no = @contract, updated_at = NOW()
                  WHERE id = @id AND tenant_id = @tenantId AND status = 'DRAFT' AND deleted_at IS NULL",
                new { id, tenantId, supplierId = r.SupplierId, exp = r.ExpectedDelivery?.ToDateTime(TimeOnly.MinValue), total, note = r.Note, contract = r.ContractNo }, tx);
            if (rows == 0) { tx.Rollback(); return Result<PoDetailDto>.Failure(ApprovalErrors.InvalidState, "Chỉ sửa được PO ở trạng thái Dự thảo"); }
            await conn.ExecuteAsync("DELETE FROM diab_his_pha_purchase_order_items WHERE purchase_order_id = @id AND tenant_id = @tenantId", new { id, tenantId }, tx);
        }

        foreach (var it in r.Items)
        {
            var (packUnit, factor) = drugs[it.DrugId];
            await conn.ExecuteAsync(
                @"INSERT INTO diab_his_pha_purchase_order_items (id, tenant_id, purchase_order_id, drug_id, quantity_ordered, quantity_received, unit_price, pack_unit, pack_factor, created_at, updated_at)
                  VALUES (UUID(), @tenantId, @poId, @drugId, @qty, 0, @price, @packUnit, @factor, NOW(), NOW())",
                new { tenantId, poId = id, drugId = it.DrugId, qty = it.QuantityOrdered, price = it.UnitPrice, packUnit, factor }, tx);
        }
        tx.Commit();
        return Result<PoDetailDto>.Success((await GetPoDetailHandler.LoadAsync(conn, tenantId, id))!);
    }
}

/// <summary>Gui duyet / thu hoi / danh dau da gui NCC / huy PO.</summary>
public class PoActionHandler : IRequestHandler<PoActionCommand, Result<PoDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public PoActionHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<PoDetailDto>> Handle(PoActionCommand cmd, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        var userId = _user.UserId?.ToString() ?? "";
        using var conn = (IDbConnection)_db.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();
        var po = await conn.QueryFirstOrDefaultAsync<dynamic>(
            "SELECT id, order_no, status, warehouse_id FROM diab_his_pha_purchase_orders WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL FOR UPDATE",
            new { id = cmd.Id, tenantId }, tx);
        if (po == null) { tx.Rollback(); return Result<PoDetailDto>.Failure("PURCHASE_ORDER_NOT_FOUND", "Không tìm thấy đơn đặt hàng"); }
        string status = po.status;
        try
        {
            switch (cmd.Action)
            {
                case "submit":
                    if (status != PoStatus.Draft) return Fail(tx, "Chỉ gửi duyệt PO Dự thảo");
                    var count = await conn.ExecuteScalarAsync<int>(
                        "SELECT COUNT(*) FROM diab_his_pha_purchase_order_items WHERE purchase_order_id = @id AND tenant_id = @tenantId", new { id = cmd.Id, tenantId }, tx);
                    if (count == 0) return Fail(tx, "PO chưa có dòng hàng");
                    var wh = await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, (int)po.warehouse_id, tx);
                    await conn.ExecuteAsync(
                        "UPDATE diab_his_pha_purchase_orders SET status = 'PENDING', maker_id = COALESCE(maker_id, @userId), submitted_at = UTC_TIMESTAMP(), updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId",
                        new { id = cmd.Id, tenantId, userId }, tx);
                    var maker = await conn.ExecuteScalarAsync<string?>("SELECT maker_id FROM diab_his_pha_purchase_orders WHERE id = @id AND tenant_id = @tenantId", new { id = cmd.Id, tenantId }, tx);
                    await ApprovalEngine.SubmitAsync(conn, tx, tenantId, ApprovalDocTypes.PurchaseOrder, cmd.Id, (string?)po.order_no ?? "", wh?.Id, wh?.Code, maker ?? userId);
                    break;
                case "recall":
                    if (status != PoStatus.Pending) return Fail(tx, "Chỉ thu hồi PO đang Chờ duyệt");
                    await ApprovalEngine.CancelPendingAsync(conn, tx, tenantId, ApprovalDocTypes.PurchaseOrder, cmd.Id, userId);
                    await conn.ExecuteAsync("UPDATE diab_his_pha_purchase_orders SET status = 'DRAFT', updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId", new { id = cmd.Id, tenantId }, tx);
                    break;
                case "mark-sent":
                    if (status != PoStatus.Approved) return Fail(tx, "Chỉ đánh dấu Đã gửi NCC khi PO đã duyệt");
                    await conn.ExecuteAsync("UPDATE diab_his_pha_purchase_orders SET status = 'SENT', sent_at = UTC_TIMESTAMP(), updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId", new { id = cmd.Id, tenantId }, tx);
                    await ApprovalEngine.LogAsync(conn, tx, tenantId, null, ApprovalDocTypes.PurchaseOrder, cmd.Id, "MARK_SENT", userId, await ApprovalEngine.UserNameAsync(conn, userId, tx), null, status, PoStatus.Sent);
                    break;
                case "cancel":
                    if (status is not (PoStatus.Draft or PoStatus.Approved or PoStatus.Sent)) return Fail(tx, "Không hủy được PO ở trạng thái này");
                    var hasGrn = await conn.ExecuteScalarAsync<int>(
                        "SELECT COUNT(*) FROM diab_his_pha_grn WHERE purchase_order_id = @id AND tenant_id = @tenantId AND deleted_at IS NULL", new { id = cmd.Id, tenantId }, tx);
                    if (hasGrn > 0) return Fail(tx, "PO đã có phiếu nhập, không hủy được");
                    await conn.ExecuteAsync("UPDATE diab_his_pha_purchase_orders SET status = 'CANCELLED', updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId", new { id = cmd.Id, tenantId }, tx);
                    await ApprovalEngine.LogAsync(conn, tx, tenantId, null, ApprovalDocTypes.PurchaseOrder, cmd.Id, "CANCEL", userId, await ApprovalEngine.UserNameAsync(conn, userId, tx), null, status, PoStatus.Cancelled);
                    break;
                default:
                    return Fail(tx, "Thao tác không hợp lệ");
            }
        }
        catch (StockLedgerException ex)
        {
            tx.Rollback();
            return Result<PoDetailDto>.Failure(ex.Code, ex.Message);
        }
        tx.Commit();
        return Result<PoDetailDto>.Success((await GetPoDetailHandler.LoadAsync(conn, tenantId, cmd.Id))!);
    }

    private static Result<PoDetailDto> Fail(IDbTransaction tx, string message)
    {
        tx.Rollback();
        return Result<PoDetailDto>.Failure(ApprovalErrors.InvalidState, message);
    }
}

/// <summary>Duyet PO chi doi trang thai (khong dong ton).</summary>
public class PurchaseOrderApprovalDocument : IApprovalDocument
{
    public string DocType => ApprovalDocTypes.PurchaseOrder;

    public async Task ApplyApprovedAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string docId, string approverId)
    {
        var rows = await conn.ExecuteAsync(
            "UPDATE diab_his_pha_purchase_orders SET status = 'APPROVED', approved_by = @approverId, approved_at = UTC_TIMESTAMP(), updated_at = NOW() WHERE id = @docId AND tenant_id = @tenantId AND status = 'PENDING'",
            new { docId, tenantId, approverId }, tx);
        if (rows != 1) throw new StockLedgerException(ApprovalErrors.AlreadyDecided, "PO không còn ở trạng thái Chờ duyệt");
    }

    public async Task ApplyRejectedAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string docId, string reason)
    {
        await conn.ExecuteAsync(
            "UPDATE diab_his_pha_purchase_orders SET status = 'DRAFT', updated_at = NOW() WHERE id = @docId AND tenant_id = @tenantId AND status = 'PENDING'",
            new { docId, tenantId }, tx);
    }

    public Task<IReadOnlyList<StockImpactLine>> GetImpactAsync(IDbConnection conn, int tenantId, string docId) =>
        Task.FromResult<IReadOnlyList<StockImpactLine>>(Array.Empty<StockImpactLine>());
}
