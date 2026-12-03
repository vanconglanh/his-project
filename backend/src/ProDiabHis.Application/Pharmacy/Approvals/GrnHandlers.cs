using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.Pharmacy.Approvals;

public static class GrnStatus
{
    public const string Draft = "DRAFT";
    public const string Pending = "PENDING";
    public const string Approved = "APPROVED";
}

public record ListGrnQuery(string? Status, string? Search, string? PurchaseOrderId, int Page, int PageSize) : IRequest<Result<PagedResult<GrnListItemDto>>>;
public record GetGrnDetailQuery(string Id) : IRequest<Result<GrnDetailDto>>;
public record SaveGrnCommand(string? Id, GrnSaveRequest Request) : IRequest<Result<GrnDetailDto>>;
public record GrnActionCommand(string Id, string Action) : IRequest<Result<GrnDetailDto>>;
public record GetLotSuggestionsQuery(string DrugId, int? WarehouseId) : IRequest<Result<IReadOnlyList<LotSuggestionDto>>>;

/// <summary>
/// Phieu nhap (GRN) theo Figma 04.x (K-203..K-206, Lark HIS-039/HIS-055). Luu Du thao, gui duyet qua engine;
/// TON CHI TANG KHI DUYET (GrnApprovalDocument). GRN chi vao kho tong; da duyet khong sua.
/// </summary>
public static class GrnService
{
    public static async Task<Result<string>> SaveDraftAsync(IDbConnection conn, int tenantId, string? userId, string? id, GrnSaveRequest r)
    {
        if (r.Items == null || r.Items.Count == 0)
            return Result<string>.Failure("VALIDATION_ERROR", "Cần ít nhất một dòng hàng");
        var hasPo = !string.IsNullOrWhiteSpace(r.PurchaseOrderId);
        if (!hasPo && string.IsNullOrWhiteSpace(r.OutsidePoReason))
            return Result<string>.Failure("VALIDATION_ERROR", "Nhập ngoài PO bắt buộc ghi lý do");
        if (r.Items.Any(i => i.Quantity <= 0))
            return Result<string>.Failure("VALIDATION_ERROR", "Số lượng thực nhận phải lớn hơn 0");

        if (conn.State != ConnectionState.Open) conn.Open();
        using var tx = conn.BeginTransaction();
        WarehouseInfo? wh;
        string? supplierId = r.SupplierId;
        if (hasPo)
        {
            var po = await conn.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT id, warehouse_id, status, supplier_id FROM diab_his_pha_purchase_orders WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
                new { id = r.PurchaseOrderId, tenantId }, tx);
            if (po == null) { tx.Rollback(); return Result<string>.Failure("PURCHASE_ORDER_NOT_FOUND", "Không tìm thấy đơn đặt hàng"); }
            if ((string)po.status is not (PoStatus.Approved or PoStatus.Sent or PoStatus.Partial))
            { tx.Rollback(); return Result<string>.Failure(ApprovalErrors.InvalidState, "Chỉ nhập kho theo PO đã duyệt"); }
            wh = await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, (int)po.warehouse_id, tx);
            supplierId = (string)po.supplier_id;
        }
        else wh = await WarehouseStockLedger.GetCentralAsync(conn, tenantId, tx);
        if (wh == null) { tx.Rollback(); return Result<string>.Failure("WAREHOUSE_CENTRAL_REQUIRED", "Chưa cấu hình kho tổng (Cấu hình kho)"); }

        // Hang chi chon tu danh muc; lay he so quy cach hien hanh.
        var drugs = new Dictionary<string, (int Factor, string? PackUnit, string? Unit)>();
        foreach (var it in r.Items)
        {
            if (drugs.ContainsKey(it.DrugId)) continue;
            var d = await conn.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT COALESCE(pack_factor, 1) AS pack_factor, pack_unit, unit FROM diab_his_pha_drugs WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
                new { id = it.DrugId, tenantId }, tx);
            if (d == null) { tx.Rollback(); return Result<string>.Failure("PHARMACY_DRUG_NOT_FOUND", "Hàng phải có sẵn trong Danh mục hàng hóa"); }
            drugs[it.DrugId] = (Math.Max(1, Convert.ToInt32(d.pack_factor)), (string?)d.pack_unit, (string?)d.unit);
        }

        if (id == null)
        {
            id = Guid.NewGuid().ToString();
            var no = await WarehouseStockLedger.NextDocNoAsync(conn, tx, tenantId, "GRN");
            await conn.ExecuteAsync(
                @"INSERT INTO diab_his_pha_grn (id, tenant_id, branch_id, grn_no, status, purchase_order_id, warehouse_id, supplier_id, received_at,
                    invoice_no, invoice_series, invoice_date, contract_no, outside_po_reason, note, maker_id, created_at, updated_at)
                  VALUES (@id, @tenantId, @branchId, @no, 'DRAFT', @poId, @wh, @supplierId, @receivedAt,
                    @invoiceNo, @invoiceSeries, @invoiceDate, @contractNo, @outside, @note, @userId, NOW(), NOW())",
                new { id, tenantId, branchId = wh.BranchId, no, poId = hasPo ? r.PurchaseOrderId : null, wh = wh.Id, supplierId,
                      receivedAt = (r.ReceivedDate ?? DateOnly.FromDateTime(DateTime.Today)).ToDateTime(TimeOnly.MinValue),
                      invoiceNo = r.InvoiceNo, invoiceSeries = r.InvoiceSeries, invoiceDate = r.InvoiceDate?.ToDateTime(TimeOnly.MinValue),
                      contractNo = r.ContractNo, outside = hasPo ? null : r.OutsidePoReason, note = r.Note, userId }, tx);
        }
        else
        {
            var rows = await conn.ExecuteAsync(
                @"UPDATE diab_his_pha_grn SET supplier_id = @supplierId, received_at = @receivedAt, invoice_no = @invoiceNo, invoice_series = @invoiceSeries,
                         invoice_date = @invoiceDate, contract_no = @contractNo, outside_po_reason = @outside, note = @note, updated_at = NOW()
                  WHERE id = @id AND tenant_id = @tenantId AND status = 'DRAFT' AND deleted_at IS NULL",
                new { id, tenantId, supplierId, receivedAt = (r.ReceivedDate ?? DateOnly.FromDateTime(DateTime.Today)).ToDateTime(TimeOnly.MinValue),
                      invoiceNo = r.InvoiceNo, invoiceSeries = r.InvoiceSeries, invoiceDate = r.InvoiceDate?.ToDateTime(TimeOnly.MinValue),
                      contractNo = r.ContractNo, outside = hasPo ? null : r.OutsidePoReason, note = r.Note }, tx);
            if (rows == 0) { tx.Rollback(); return Result<string>.Failure(ApprovalErrors.InvalidState, "Chỉ sửa được phiếu nhập ở trạng thái Dự thảo; phiếu đã duyệt không sửa được"); }
            await conn.ExecuteAsync("DELETE FROM diab_his_pha_grn_items WHERE grn_id = @id AND tenant_id = @tenantId", new { id, tenantId }, tx);
        }

        decimal sumAmount = 0, sumVat = 0;
        var lineNo = 0;
        foreach (var it in r.Items)
        {
            var (packFactor, packUnit, unit) = drugs[it.DrugId];
            var isBase = string.Equals(it.UnitKind, "BASE", StringComparison.OrdinalIgnoreCase);
            var factor = isBase ? 1 : packFactor;
            var calc = GrnLineCalculator.Calculate(new GrnLineInput(it.Quantity, factor, it.UnitPrice, it.VatPercent));
            sumAmount += calc.Amount; sumVat += calc.VatAmount;
            await conn.ExecuteAsync(
                @"INSERT INTO diab_his_pha_grn_items (id, tenant_id, grn_id, line_no, drug_id, po_item_id, unit_kind, unit_name, pack_factor, quantity, base_quantity,
                    lot_no, mfg_date, expiry_date, unit_price, vat_percent, amount, vat_amount, total_amount, sale_price, diff_reason, note, created_at, updated_at)
                  VALUES (UUID(), @tenantId, @id, @lineNo, @drugId, @poItemId, @kind, @unitName, @factor, @qty, @baseQty,
                    @lot, @mfg, @exp, @price, @vat, @amount, @vatAmount, @total, @salePrice, @diffReason, @note, NOW(), NOW())",
                new { tenantId, id, lineNo = ++lineNo, drugId = it.DrugId, poItemId = hasPo ? it.PoItemId : null, kind = isBase ? "BASE" : "PACK",
                      unitName = isBase ? unit : (packUnit ?? unit), factor, qty = it.Quantity, baseQty = calc.BaseQuantity,
                      lot = string.IsNullOrWhiteSpace(it.LotNo) ? null : it.LotNo.Trim(),
                      mfg = it.ManufactureDate?.ToDateTime(TimeOnly.MinValue), exp = it.ExpiryDate?.ToDateTime(TimeOnly.MinValue),
                      price = it.UnitPrice, vat = it.VatPercent, amount = calc.Amount, vatAmount = calc.VatAmount, total = calc.TotalAmount,
                      salePrice = it.SalePrice, diffReason = it.DiffReason, note = it.Note }, tx);
        }
        await conn.ExecuteAsync(
            "UPDATE diab_his_pha_grn SET amount = @a, vat_amount = @v, total_amount = @t WHERE id = @id AND tenant_id = @tenantId",
            new { a = sumAmount, v = sumVat, t = sumAmount + sumVat, id, tenantId }, tx);
        tx.Commit();
        return Result<string>.Success(id);
    }

    public static async Task<GrnDetailDto?> LoadAsync(IDbConnection conn, int tenantId, string id)
    {
        var h = await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT g.id, g.grn_no, g.status, g.warehouse_id, w.code AS warehouse_code, g.purchase_order_id, po.order_no AS po_no,
                     COALESCE(g.supplier_id, po.supplier_id) AS supplier_id, s.name AS supplier_name, g.received_at, g.invoice_no, g.invoice_series,
                     g.invoice_date, g.contract_no, g.outside_po_reason, g.note, g.amount, g.vat_amount, g.total_amount, g.maker_id,
                     mu.full_name AS maker_name, g.created_at, g.submitted_at, au.full_name AS approved_by_name, g.approved_at, g.printed_at
              FROM diab_his_pha_grn g
              LEFT JOIN diab_his_pha_purchase_orders po ON po.id = g.purchase_order_id AND po.tenant_id = g.tenant_id
              LEFT JOIN diab_his_pha_suppliers s ON s.id = COALESCE(g.supplier_id, po.supplier_id)
              LEFT JOIN pha_warehouses w ON w.id = g.warehouse_id
              LEFT JOIN diab_his_sec_users mu ON mu.id = g.maker_id
              LEFT JOIN diab_his_sec_users au ON au.id = g.approved_by
              WHERE g.id = @id AND g.tenant_id = @tenantId AND g.deleted_at IS NULL", new { id, tenantId });
        if (h == null) return null;
        string status = h.status;
        string? poId = h.purchase_order_id;

        var lines = (await conn.QueryAsync<dynamic>(
            @"SELECT gi.*, d.code AS drug_code, COALESCE(NULLIF(d.name_vi, ''), d.name) AS drug_name, d.unit AS drug_unit, d.pack_unit AS drug_pack_unit,
                     COALESCE(d.track_lot, 1) AS track_lot, poi.quantity_ordered AS po_qty
              FROM diab_his_pha_grn_items gi
              LEFT JOIN diab_his_pha_drugs d ON d.id = gi.drug_id AND d.tenant_id = gi.tenant_id
              LEFT JOIN diab_his_pha_purchase_order_items poi ON poi.id = gi.po_item_id AND poi.tenant_id = gi.tenant_id
              WHERE gi.grn_id = @id AND gi.tenant_id = @tenantId ORDER BY gi.line_no", new { id, tenantId })).ToList();

        // Da nhan truoc (quy cach) = tong SL dong GRN DA DUYET khac cung dong PO.
        var before = new Dictionary<string, decimal>();
        if (poId != null)
        {
            var rows = await conn.QueryAsync<dynamic>(
                @"SELECT gi.po_item_id, SUM(gi.base_quantity / GREATEST(COALESCE(poi.pack_factor, 1), 1)) AS qty
                  FROM diab_his_pha_grn_items gi
                  JOIN diab_his_pha_grn g ON g.id = gi.grn_id AND g.tenant_id = gi.tenant_id
                  JOIN diab_his_pha_purchase_order_items poi ON poi.id = gi.po_item_id AND poi.tenant_id = gi.tenant_id
                  WHERE g.purchase_order_id = @poId AND g.tenant_id = @tenantId AND g.status = 'APPROVED' AND g.id <> @id AND g.deleted_at IS NULL
                  GROUP BY gi.po_item_id", new { poId, tenantId, id });
            foreach (var r in rows) before[(string)r.po_item_id] = Convert.ToDecimal(r.qty);
        }

        // Canh bao trung lo khac HSD (lo da co cua hang).
        var existingLots = (await conn.QueryAsync<dynamic>(
            @"SELECT drug_id, lot_number, exp_date FROM diab_his_pha_stock
              WHERE tenant_id = @tenantId AND drug_id IN @drugIds AND lot_number IS NOT NULL AND deleted_at IS NULL",
            new { tenantId, drugIds = lines.Select(l => (string)l.drug_id.ToString()).DefaultIfEmpty("-").ToList() })).ToList();

        var items = new List<GrnLineDto>();
        var canSubmit = status == GrnStatus.Draft && lines.Count > 0;
        foreach (var l in lines)
        {
            string? poItemId = l.po_item_id;
            decimal? poQty = l.po_qty == null ? null : (decimal?)Convert.ToDecimal(l.po_qty);
            var recvBefore = poItemId != null && before.TryGetValue(poItemId, out var b) ? b : 0m;
            GrnLineInput input = new GrnLineInput(Convert.ToDecimal(l.quantity), Convert.ToInt32(l.pack_factor), Convert.ToDecimal(l.unit_price),
                Convert.ToDecimal(l.vat_percent), poQty, recvBefore, (string?)l.lot_no, PurchasingShared.ToDateOnly(l.expiry_date),
                (string?)l.diff_reason, Convert.ToInt32(l.track_lot) == 1);
            var calc = GrnLineCalculator.Calculate(input);
            string? err = status == GrnStatus.Draft ? GrnLineCalculator.ValidateForSubmit(input) : null;
            if (err != null) canSubmit = false;
            string? lotWarn = null;
            DateOnly? exp = PurchasingShared.ToDateOnly(l.expiry_date);
            if (!string.IsNullOrWhiteSpace((string?)l.lot_no) && exp != null)
            {
                var dupDiff = existingLots.Any(e => e.drug_id.ToString() == l.drug_id.ToString()
                    && string.Equals((string)e.lot_number, (string)l.lot_no, StringComparison.OrdinalIgnoreCase)
                    && e.exp_date != null && DateOnly.FromDateTime((DateTime)e.exp_date) != exp);
                if (dupDiff) lotWarn = "Số lô đã có trong kho với HSD khác";
            }
            items.Add(new GrnLineDto((string)l.id, Convert.ToInt32(l.line_no), l.drug_id.ToString(), (string?)l.drug_code, (string?)l.drug_name,
                (string?)l.drug_unit, (string?)l.drug_pack_unit, (string)l.unit_kind, Convert.ToInt32(l.pack_factor), poItemId, poQty, recvBefore,
                Convert.ToDecimal(l.quantity), Convert.ToDecimal(l.base_quantity), (string?)l.lot_no, PurchasingShared.ToDateOnly(l.mfg_date), exp,
                Convert.ToDecimal(l.unit_price), Convert.ToDecimal(l.vat_percent), calc.Amount, calc.VatAmount, calc.TotalAmount,
                calc.Difference, (string?)l.diff_reason, (decimal?)l.sale_price, (string?)l.note, err, lotWarn));
        }

        return new GrnDetailDto((string)h.id, (string?)h.grn_no, status, (int?)h.warehouse_id, (string?)h.warehouse_code, poId, (string?)h.po_no,
            (string?)h.supplier_id, (string?)h.supplier_name, PurchasingShared.ToDateOnly(h.received_at), (string?)h.invoice_no, (string?)h.invoice_series,
            PurchasingShared.ToDateOnly(h.invoice_date), (string?)h.contract_no, (string?)h.outside_po_reason, (string?)h.note,
            (decimal?)h.amount ?? 0, (decimal?)h.vat_amount ?? 0, (decimal?)h.total_amount ?? 0, (string?)h.maker_id, (string?)h.maker_name,
            (DateTime)h.created_at, (DateTime?)h.submitted_at, (string?)h.approved_by_name, (DateTime?)h.approved_at, (DateTime?)h.printed_at,
            status == GrnStatus.Draft ? await PurchasingShared.LastRejectReasonAsync(conn, tenantId, ApprovalDocTypes.Grn, id) : null,
            items, await PurchasingShared.HistoryAsync(conn, tenantId, ApprovalDocTypes.Grn, id),
            await PurchasingShared.PendingRequestIdAsync(conn, tenantId, ApprovalDocTypes.Grn, id), canSubmit);
    }
}

public class ListGrnHandler : IRequestHandler<ListGrnQuery, Result<PagedResult<GrnListItemDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public ListGrnHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<PagedResult<GrnListItemDto>>> Handle(ListGrnQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var tenantId = _user.TenantId!.Value;
        var where = "g.tenant_id = @tenantId AND g.deleted_at IS NULL"
            + (string.IsNullOrWhiteSpace(q.Status) ? "" : " AND g.status = @status")
            + (string.IsNullOrWhiteSpace(q.PurchaseOrderId) ? "" : " AND g.purchase_order_id = @poId")
            + (string.IsNullOrWhiteSpace(q.Search) ? "" : " AND (g.grn_no LIKE @search OR g.invoice_no LIKE @search OR s.name LIKE @search OR po.order_no LIKE @search)");
        const string from = @"FROM diab_his_pha_grn g
               LEFT JOIN diab_his_pha_purchase_orders po ON po.id = g.purchase_order_id AND po.tenant_id = g.tenant_id
               LEFT JOIN diab_his_pha_suppliers s ON s.id = COALESCE(g.supplier_id, po.supplier_id)";
        var prm = new { tenantId, status = q.Status, poId = q.PurchaseOrderId, search = $"%{q.Search}%", limit = q.PageSize, offset = (Math.Max(1, q.Page) - 1) * q.PageSize };
        var total = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) {from} WHERE {where}", prm);
        var rows = await conn.QueryAsync<dynamic>(
            $@"SELECT g.id, g.grn_no, g.status, w.code AS warehouse_code, po.order_no AS po_no, s.name AS supplier_name, g.received_at,
                      g.invoice_no, COALESCE(g.total_amount, 0) AS total_amount, mu.full_name AS maker_name, g.created_at, g.purchase_order_id,
                      (SELECT COUNT(*) FROM diab_his_pha_grn_items gi WHERE gi.grn_id = g.id AND gi.tenant_id = g.tenant_id) AS line_count
               {from}
               LEFT JOIN pha_warehouses w ON w.id = g.warehouse_id
               LEFT JOIN diab_his_sec_users mu ON mu.id = g.maker_id
               WHERE {where} ORDER BY g.created_at DESC LIMIT @limit OFFSET @offset", prm);
        var items = rows.Select(r => new GrnListItemDto((string)r.id, (string?)r.grn_no, (string)r.status, (string?)r.warehouse_code, (string?)r.po_no,
            (string?)r.supplier_name, PurchasingShared.ToDateOnly(r.received_at), (string?)r.invoice_no, Convert.ToDecimal(r.total_amount),
            Convert.ToInt32(r.line_count), (string?)r.maker_name, (DateTime)r.created_at, r.purchase_order_id == null)).ToList();
        return Result<PagedResult<GrnListItemDto>>.Success(new PagedResult<GrnListItemDto>(items, q.Page, q.PageSize, total));
    }
}

public class GetGrnDetailHandler : IRequestHandler<GetGrnDetailQuery, Result<GrnDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public GetGrnDetailHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<GrnDetailDto>> Handle(GetGrnDetailQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var dto = await GrnService.LoadAsync(conn, _user.TenantId!.Value, q.Id);
        return dto == null ? Result<GrnDetailDto>.Failure("GRN_NOT_FOUND", "Không tìm thấy phiếu nhập") : Result<GrnDetailDto>.Success(dto);
    }
}

public class SaveGrnHandler : IRequestHandler<SaveGrnCommand, Result<GrnDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public SaveGrnHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<GrnDetailDto>> Handle(SaveGrnCommand cmd, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var tenantId = _user.TenantId!.Value;
        var saved = await GrnService.SaveDraftAsync(conn, tenantId, _user.UserId?.ToString(), cmd.Id, cmd.Request);
        if (!saved.IsSuccess) return Result<GrnDetailDto>.Failure(saved.ErrorCode!, saved.ErrorMessage!);
        return Result<GrnDetailDto>.Success((await GrnService.LoadAsync(conn, tenantId, saved.Value!))!);
    }
}

/// <summary>submit (chan khi thieu lo/HSD/ly do lech), recall, mark-printed, delete (Du thao).</summary>
public class GrnActionHandler : IRequestHandler<GrnActionCommand, Result<GrnDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public GrnActionHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<GrnDetailDto>> Handle(GrnActionCommand cmd, CancellationToken ct)
    {
        var tenantId = _user.TenantId!.Value;
        var userId = _user.UserId?.ToString() ?? "";
        using var conn = (IDbConnection)_db.CreateConnection();
        var detail = await GrnService.LoadAsync(conn, tenantId, cmd.Id);
        if (detail == null) return Result<GrnDetailDto>.Failure("GRN_NOT_FOUND", "Không tìm thấy phiếu nhập");

        if (cmd.Action == "submit")
        {
            if (detail.Status != GrnStatus.Draft) return Result<GrnDetailDto>.Failure(ApprovalErrors.InvalidState, "Chỉ gửi duyệt phiếu Dự thảo");
            if (!detail.CanSubmit)
            {
                var errs = detail.Items.Where(i => i.LineError != null).Select(i => $"Dòng {i.LineNo}: {i.LineError}").ToList();
                return Result<GrnDetailDto>.Failure("GRN_LINES_INVALID", errs.Count > 0 ? string.Join("; ", errs) : "Phiếu chưa đủ dữ liệu để gửi duyệt", errs);
            }
        }

        conn.Open();
        using var tx = conn.BeginTransaction();
        try
        {
            switch (cmd.Action)
            {
                case "submit":
                    var rows = await conn.ExecuteAsync(
                        "UPDATE diab_his_pha_grn SET status = 'PENDING', maker_id = COALESCE(maker_id, @userId), submitted_at = UTC_TIMESTAMP(), updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId AND status = 'DRAFT'",
                        new { id = cmd.Id, tenantId, userId }, tx);
                    if (rows != 1) throw new StockLedgerException(ApprovalErrors.InvalidState, "Phiếu không còn ở Dự thảo");
                    await ApprovalEngine.SubmitAsync(conn, tx, tenantId, ApprovalDocTypes.Grn, cmd.Id, detail.GrnNo ?? "", detail.WarehouseId,
                        detail.WarehouseCode, detail.MakerId ?? userId);
                    break;
                case "recall":
                    if (detail.Status != GrnStatus.Pending) throw new StockLedgerException(ApprovalErrors.InvalidState, "Chỉ thu hồi phiếu đang Chờ duyệt");
                    if (!ApprovalRules.IsSameUser(detail.MakerId, userId)) throw new StockLedgerException(ApprovalErrors.InvalidState, "Chỉ người lập được thu hồi phiếu");
                    await ApprovalEngine.CancelPendingAsync(conn, tx, tenantId, ApprovalDocTypes.Grn, cmd.Id, userId);
                    await conn.ExecuteAsync("UPDATE diab_his_pha_grn SET status = 'DRAFT', updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId AND status = 'PENDING'", new { id = cmd.Id, tenantId }, tx);
                    break;
                case "mark-printed":
                    await conn.ExecuteAsync("UPDATE diab_his_pha_grn SET printed_at = UTC_TIMESTAMP(), updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId", new { id = cmd.Id, tenantId }, tx);
                    break;
                case "delete":
                    if (detail.Status != GrnStatus.Draft) throw new StockLedgerException(ApprovalErrors.InvalidState, "Chỉ xóa được phiếu Dự thảo");
                    await conn.ExecuteAsync("UPDATE diab_his_pha_grn SET deleted_at = NOW() WHERE id = @id AND tenant_id = @tenantId AND status = 'DRAFT'", new { id = cmd.Id, tenantId }, tx);
                    break;
                default:
                    throw new StockLedgerException(ApprovalErrors.InvalidState, "Thao tác không hợp lệ");
            }
            tx.Commit();
        }
        catch (StockLedgerException ex)
        {
            tx.Rollback();
            return Result<GrnDetailDto>.Failure(ex.Code, ex.Message);
        }
        var after = await GrnService.LoadAsync(conn, tenantId, cmd.Id);
        return after == null ? Result<GrnDetailDto>.Success(detail) : Result<GrnDetailDto>.Success(after);
    }
}

/// <summary>Goi y lo da co cua hang (chon lo tu dien HSD) — K-204.</summary>
public class GetLotSuggestionsHandler : IRequestHandler<GetLotSuggestionsQuery, Result<IReadOnlyList<LotSuggestionDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public GetLotSuggestionsHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<IReadOnlyList<LotSuggestionDto>>> Handle(GetLotSuggestionsQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var tenantId = _user.TenantId!.Value;
        WarehouseInfo? wh = q.WarehouseId is int w ? await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, w) : null;
        var rows = await conn.QueryAsync<dynamic>(
            $@"SELECT s.lot_number, s.exp_date, s.quantity, w.code AS warehouse_code
               FROM diab_his_pha_stock s
               LEFT JOIN pha_warehouses w ON w.id = s.warehouse_id
               WHERE s.tenant_id = @tenantId AND s.drug_id = @drugId AND s.lot_number IS NOT NULL AND s.lot_number <> '' AND s.deleted_at IS NULL
                 {(wh != null ? "AND " + WarehouseStockLedger.InWarehouse : "")}
               ORDER BY s.exp_date IS NULL, s.exp_date ASC LIMIT 50",
            new { tenantId, drugId = q.DrugId, whId = wh?.Id, whBranchId = wh?.BranchId });
        var list = rows.Select(r => new LotSuggestionDto((string)r.lot_number, PurchasingShared.ToDateOnly(r.exp_date), Convert.ToDecimal(r.quantity),
            (string?)r.warehouse_code ?? wh?.Code)).ToList();
        return Result<IReadOnlyList<LotSuggestionDto>>.Success(list);
    }
}

/// <summary>
/// Duyet GRN (K-205): mot giao dich — doi trang thai co dieu kien, tang ton theo lo (SL quy doi DV dung),
/// ghi so cai IMPORT (chong trung theo chung tu), cap nhat SL da nhan + trang thai PO.
/// </summary>
public class GrnApprovalDocument : IApprovalDocument
{
    public string DocType => ApprovalDocTypes.Grn;

    public async Task ApplyApprovedAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string docId, string approverId)
    {
        var g = await conn.QueryFirstOrDefaultAsync<dynamic>(
            "SELECT id, grn_no, status, warehouse_id, purchase_order_id FROM diab_his_pha_grn WHERE id = @docId AND tenant_id = @tenantId FOR UPDATE",
            new { docId, tenantId }, tx);
        if (g == null || (string)g.status != GrnStatus.Pending)
            throw new StockLedgerException(ApprovalErrors.AlreadyDecided, "Phiếu nhập không còn ở trạng thái Chờ duyệt");
        var wh = await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, (int)g.warehouse_id, tx)
                 ?? throw new StockLedgerException("WAREHOUSE_NOT_FOUND", "Không tìm thấy kho nhập");

        var lines = (await conn.QueryAsync<dynamic>(
            @"SELECT drug_id, COALESCE(lot_no, '') AS lot_no, MIN(expiry_date) AS expiry_date, SUM(base_quantity) AS qty,
                     SUM(amount) / NULLIF(SUM(base_quantity), 0) AS unit_cost
              FROM diab_his_pha_grn_items WHERE grn_id = @docId AND tenant_id = @tenantId
              GROUP BY drug_id, COALESCE(lot_no, '')", new { docId, tenantId }, tx)).ToList();
        foreach (var l in lines)
        {
            await WarehouseStockLedger.IncreaseAsync(conn, tx, tenantId, wh, l.drug_id.ToString(), (string)l.lot_no,
                PurchasingShared.ToDateOnly(l.expiry_date), Convert.ToDecimal(l.qty), l.unit_cost == null ? null : Math.Round(Convert.ToDecimal(l.unit_cost), 2),
                "IMPORT", "GRN", docId, $"Duyệt {(string?)g.grn_no}");
        }

        var rows = await conn.ExecuteAsync(
            "UPDATE diab_his_pha_grn SET status = 'APPROVED', approved_by = @approverId, approved_at = UTC_TIMESTAMP(), updated_at = NOW() WHERE id = @docId AND tenant_id = @tenantId AND status = 'PENDING'",
            new { docId, tenantId, approverId }, tx);
        if (rows != 1) throw new StockLedgerException(ApprovalErrors.AlreadyDecided, "Phiếu nhập đã được duyệt");

        string? poId = g.purchase_order_id;
        if (poId != null)
        {
            await conn.ExecuteAsync(
                @"UPDATE diab_his_pha_purchase_order_items poi
                  SET quantity_received = (
                      SELECT COALESCE(SUM(gi.base_quantity), 0) / GREATEST(COALESCE(poi.pack_factor, 1), 1)
                      FROM diab_his_pha_grn_items gi JOIN diab_his_pha_grn gg ON gg.id = gi.grn_id AND gg.tenant_id = gi.tenant_id
                      WHERE gi.po_item_id = poi.id AND gi.tenant_id = poi.tenant_id AND gg.status = 'APPROVED' AND gg.deleted_at IS NULL),
                      updated_at = NOW()
                  WHERE poi.purchase_order_id = @poId AND poi.tenant_id = @tenantId", new { poId, tenantId }, tx);
            var poLines = (await conn.QueryAsync<dynamic>(
                "SELECT quantity_ordered, quantity_received FROM diab_his_pha_purchase_order_items WHERE purchase_order_id = @poId AND tenant_id = @tenantId",
                new { poId, tenantId }, tx)).Select(x => ((decimal)Convert.ToDecimal(x.quantity_ordered), (decimal)Convert.ToDecimal(x.quantity_received))).ToList();
            var curStatus = await conn.ExecuteScalarAsync<string>("SELECT status FROM diab_his_pha_purchase_orders WHERE id = @poId AND tenant_id = @tenantId", new { poId, tenantId }, tx);
            var next = GrnLineCalculator.PoReceiveStatus(poLines, curStatus);
            if (next != curStatus)
                await conn.ExecuteAsync("UPDATE diab_his_pha_purchase_orders SET status = @next, updated_at = NOW() WHERE id = @poId AND tenant_id = @tenantId", new { next, poId, tenantId }, tx);
        }
    }

    public Task ApplyRejectedAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string docId, string reason) =>
        conn.ExecuteAsync(
            "UPDATE diab_his_pha_grn SET status = 'DRAFT', updated_at = NOW() WHERE id = @docId AND tenant_id = @tenantId AND status = 'PENDING'",
            new { docId, tenantId }, tx);

    public async Task<IReadOnlyList<StockImpactLine>> GetImpactAsync(IDbConnection conn, int tenantId, string docId)
    {
        var rows = await conn.QueryAsync<dynamic>(
            @"SELECT w.code AS wh, gi.drug_id, COALESCE(NULLIF(d.name_vi, ''), d.name) AS drug_name, gi.lot_no, gi.expiry_date, gi.base_quantity, d.unit
              FROM diab_his_pha_grn_items gi
              JOIN diab_his_pha_grn g ON g.id = gi.grn_id AND g.tenant_id = gi.tenant_id
              LEFT JOIN pha_warehouses w ON w.id = g.warehouse_id
              LEFT JOIN diab_his_pha_drugs d ON d.id = gi.drug_id AND d.tenant_id = gi.tenant_id
              WHERE gi.grn_id = @docId AND gi.tenant_id = @tenantId ORDER BY gi.line_no", new { docId, tenantId });
        return rows.Select(r => new StockImpactLine((string?)r.wh ?? "", r.drug_id.ToString(), (string?)r.drug_name, (string?)r.lot_no,
            PurchasingShared.ToDateOnly(r.expiry_date), Convert.ToDecimal(r.base_quantity), (string?)r.unit)).ToList();
    }
}
