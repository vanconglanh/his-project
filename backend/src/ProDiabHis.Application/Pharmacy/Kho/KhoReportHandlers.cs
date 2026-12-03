using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;
using static ProDiabHis.Application.Pharmacy.Kho.KhoSqlUtil;

namespace ProDiabHis.Application.Pharmacy.Kho;

// Figma "2. Kho" 06.4 Bao cao kho (K-502) + Lark HIS-043 (xuat Excel, PDF).
// Nam bao cao: stock-card (The kho), inout (Xuat nhap ton), below-min (Ton duoi muc toi thieu),
// controlled (Thuoc huong than, gay nghien), in-transit (Hang dang chuyen - khong tinh vao ton kho nao).
// So lieu tinh tu so cai diab_his_pha_stock_movements + ton hien tai diab_his_pha_stock (xem KhoLedger).

public record KhoReportQuery(
    string Type, int? WarehouseId, DateOnly? From, DateOnly? To, string? ItemType, bool ByLot,
    string? Drug, string? Lot) : IRequest<Result<KhoTable>>;

public record KhoReportExportQuery(KhoReportQuery Report, string Format) : IRequest<Result<KhoExportFile>>;

public static class KhoReportTypes
{
    public const string StockCard = "stock-card";
    public const string InOut = "inout";
    public const string BelowMin = "below-min";
    public const string Controlled = "controlled";
    public const string InTransit = "in-transit";
    public static readonly string[] All = { StockCard, InOut, BelowMin, Controlled, InTransit };
}

public class KhoReportHandler : IRequestHandler<KhoReportQuery, Result<KhoTable>>
{
    private readonly IDapperConnectionFactory _db; private readonly ICurrentUser _user;
    private readonly IPermissionChecker _perm; private readonly IBranchProvider _branch;
    public KhoReportHandler(IDapperConnectionFactory db, ICurrentUser user, IPermissionChecker perm, IBranchProvider branch)
    { _db = db; _user = user; _perm = perm; _branch = branch; }

    public async Task<Result<KhoTable>> Handle(KhoReportQuery q, CancellationToken ct)
    {
        var type = (q.Type ?? "").Trim().ToLowerInvariant();
        if (!KhoReportTypes.All.Contains(type))
            return Result<KhoTable>.Failure("KHO_REPORT_TYPE_INVALID", "Loại báo cáo không hợp lệ.");
        var from = q.From ?? new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        var to = q.To ?? DateOnly.FromDateTime(DateTime.Today);
        if (to < from) return Result<KhoTable>.Failure("KHO_REPORT_RANGE_INVALID", "Đến ngày phải sau hoặc bằng Từ ngày.");

        using var conn = (IDbConnection)_db.CreateConnection();
        var sr = await KhoScopeResolver.ResolveAsync(conn, _user, _perm, _branch, q.WarehouseId);
        if (!sr.IsSuccess) return Result<KhoTable>.Failure(sr.ErrorCode!, sr.ErrorMessage!);
        var scope = sr.Value!;
        var tenantId = _user.TenantId!.Value;

        return type switch
        {
            KhoReportTypes.InOut => Result<KhoTable>.Success(await KhoReports.InOutAsync(conn, tenantId, scope, from, to, q.ItemType, q.ByLot, false)),
            KhoReportTypes.Controlled => Result<KhoTable>.Success(await KhoReports.InOutAsync(conn, tenantId, scope, from, to, q.ItemType, q.ByLot, true)),
            KhoReportTypes.BelowMin => Result<KhoTable>.Success(await KhoReports.BelowMinAsync(conn, tenantId, scope, q.ItemType)),
            KhoReportTypes.InTransit => Result<KhoTable>.Success(await KhoReports.InTransitAsync(conn, tenantId, scope, q.ItemType)),
            _ => await KhoReports.StockCardAsync(conn, tenantId, scope, from, to, q.Drug, q.Lot),
        };
    }
}

public class KhoReportExportHandler : IRequestHandler<KhoReportExportQuery, Result<KhoExportFile>>
{
    private readonly IMediator _mediator; private readonly IKhoReportExporter _exporter;
    private readonly IDapperConnectionFactory _db; private readonly ICurrentUser _user;
    public KhoReportExportHandler(IMediator mediator, IKhoReportExporter exporter, IDapperConnectionFactory db, ICurrentUser user)
    { _mediator = mediator; _exporter = exporter; _db = db; _user = user; }

    private async Task<byte[]> PdfAsync(KhoTable table)
    {
        using var conn = _db.CreateConnection();
        var lh = await KhoLetterhead.LoadAsync(conn, _user.TenantId!.Value);
        return _exporter.ToPdf(table, lh);
    }

    public async Task<Result<KhoExportFile>> Handle(KhoReportExportQuery q, CancellationToken ct)
    {
        var r = await _mediator.Send(q.Report, ct);
        if (!r.IsSuccess) return Result<KhoExportFile>.Failure(r.ErrorCode!, r.ErrorMessage!);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmm");
        var name = $"bao-cao-kho-{q.Report.Type}-{stamp}";
        return (q.Format ?? "").ToLowerInvariant() switch
        {
            "pdf" => Result<KhoExportFile>.Success(new KhoExportFile(await PdfAsync(r.Value!), "application/pdf", name + ".pdf")),
            "xlsx" or "excel" => Result<KhoExportFile>.Success(new KhoExportFile(_exporter.ToExcel(r.Value!),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name + ".xlsx")),
            _ => Result<KhoExportFile>.Failure("KHO_EXPORT_FORMAT_INVALID", "Định dạng xuất phải là xlsx hoặc pdf."),
        };
    }
}

internal static class KhoReports
{
    private static string Range(DateOnly from, DateOnly to) => $"{from:dd/MM/yyyy} đến {to:dd/MM/yyyy}";

    // ─── Xuat nhap ton (va Thuoc huong than / gay nghien) ─────────────────────
    public static async Task<KhoTable> InOutAsync(IDbConnection conn, int tenantId, KhoScope scope,
        DateOnly from, DateOnly to, string? itemType, bool byLot, bool controlledOnly)
    {
        var p = new DynamicParameters();
        p.Add("tenantId", tenantId);
        p.Add("from", from.ToDateTime(TimeOnly.MinValue));
        p.Add("toNext", to.AddDays(1).ToDateTime(TimeOnly.MinValue));
        scope.AddParams(p);
        var sg = KhoLedger.SignedSql("m");
        var where = new List<string> { "s.tenant_id = @tenantId", KhoScope.StockCondition("s") };
        if (!string.IsNullOrWhiteSpace(itemType)) { where.Add("d.item_type = @itemType"); p.Add("itemType", itemType.Trim().ToUpperInvariant()); }
        if (controlledOnly) where.Add("(COALESCE(d.is_controlled,0) = 1 OR COALESCE(d.is_narcotic,0) = 1 OR COALESCE(d.is_psychotropic,0) = 1)");

        var rows = await conn.QueryAsync($@"
SELECT s.id, s.drug_id, d.code AS drug_code, {DrugName} AS drug_name, d.unit, d.item_type,
       COALESCE(d.is_narcotic,0) AS is_narcotic, COALESCE(d.is_psychotropic,0) AS is_psychotropic,
       s.lot_number, s.exp_date, s.quantity, s.import_price,
       COALESCE(a.since_from, 0) AS since_from, COALESCE(a.after_to, 0) AS after_to,
       COALESCE(a.in_qty, 0) AS in_qty, COALESCE(a.out_qty, 0) AS out_qty
FROM diab_his_pha_stock s
JOIN diab_his_pha_drugs d ON d.id = s.drug_id AND d.tenant_id = s.tenant_id
LEFT JOIN (
  SELECT m.stock_id,
         SUM({sg}) AS since_from,
         SUM(CASE WHEN m.movement_at >= @toNext THEN {sg} ELSE 0 END) AS after_to,
         SUM(CASE WHEN m.movement_at < @toNext THEN GREATEST({sg}, 0) ELSE 0 END) AS in_qty,
         SUM(CASE WHEN m.movement_at < @toNext THEN GREATEST(-{sg}, 0) ELSE 0 END) AS out_qty
  FROM diab_his_pha_stock_movements m
  WHERE m.tenant_id = @tenantId AND m.deleted_at IS NULL AND m.movement_at >= @from
  GROUP BY m.stock_id) a ON a.stock_id = s.id
WHERE {string.Join(" AND ", where)}
ORDER BY drug_name, s.exp_date", p);

        var lines = new List<InOutLine>();
        foreach (IDictionary<string, object?> r in rows)
        {
            var f = KhoLedger.Compute(D(r["quantity"]), D(r["since_from"]), D(r["after_to"]), D(r["in_qty"]), D(r["out_qty"]));
            lines.Add(new InOutLine(S(r["drug_id"])!, S(r["drug_code"]), S(r["drug_name"]) ?? "", S(r["unit"]), S(r["item_type"]),
                S(r["lot_number"]), Do(r["exp_date"]), f, D(r["import_price"]),
                I(r["is_narcotic"]) == 1 ? "Gây nghiện" : I(r["is_psychotropic"]) == 1 ? "Hướng thần" : "Kiểm soát"));
        }
        var result = KhoInOutAggregator.Aggregate(lines, byLot);

        var cols = new List<KhoColumn> { new("drug_code", "Mã"), new("drug_name", "Tên hàng") };
        if (controlledOnly) cols.Add(new("group", "Nhóm"));
        if (byLot) { cols.Add(new("lot", "Số lô")); cols.Add(new("expiry", "HSD")); }
        cols.AddRange(new KhoColumn[]
        {
            new("unit", "ĐV dùng"), new("opening", "Tồn đầu (ĐV dùng)", true), new("in_qty", "Nhập (ĐV dùng)", true),
            new("out_qty", "Xuất (ĐV dùng)", true), new("closing", "Tồn cuối (ĐV dùng)", true),
            new("unit_cost", "Giá vốn / ĐV dùng", true), new("amount", "Thành tiền tồn cuối", true),
        });
        var outRows = result.Select(x => new Dictionary<string, object?>
        {
            ["drug_id"] = x.DrugId, ["drug_code"] = x.DrugCode, ["drug_name"] = x.DrugName, ["group"] = x.Group,
            ["lot"] = x.Lot, ["expiry"] = Vn(x.Expiry?.ToDateTime(TimeOnly.MinValue)), ["unit"] = x.Unit,
            ["opening"] = x.Figures.Opening, ["in_qty"] = x.Figures.In, ["out_qty"] = x.Figures.Out,
            ["closing"] = x.Figures.Closing, ["unit_cost"] = Math.Round(x.UnitCost, 0), ["amount"] = Math.Round(x.Amount, 0),
        }).ToList();
        var totals = new Dictionary<string, object?>
        {
            ["drug_name"] = "Tổng cộng",
            ["amount"] = Math.Round(result.Sum(x => x.Amount), 0),
        };
        var title = controlledOnly ? "Thuốc hướng thần, gây nghiện" : "Xuất nhập tồn";
        return new KhoTable(title, $"{title} · {Range(from, to)} · {scope.Label}", cols, outRows, totals);
    }

    // ─── Ton duoi muc toi thieu ────────────────────────────────────────────────
    public static async Task<KhoTable> BelowMinAsync(IDbConnection conn, int tenantId, KhoScope scope, string? itemType)
    {
        var p = new DynamicParameters();
        p.Add("tenantId", tenantId);
        scope.AddParams(p);
        var extra = "";
        if (!string.IsNullOrWhiteSpace(itemType)) { extra = " AND d.item_type = @itemType"; p.Add("itemType", itemType.Trim().ToUpperInvariant()); }
        // Chi xet hang da tung co lo trong pham vi kho, hoac hang co dat ton toi thieu rieng (min_stock).
        var rows = await conn.QueryAsync($@"
SELECT d.id, d.code, {DrugName} AS drug_name, d.unit, d.pack_unit, d.pack_factor, d.item_type,
       COALESCE(d.min_stock, d.reorder_level, 0) AS min_stock, COALESCE(t.qty, 0) AS qty
FROM diab_his_pha_drugs d
LEFT JOIN (SELECT s.drug_id, SUM(CASE WHEN s.exp_date >= CURDATE() THEN s.quantity ELSE 0 END) AS qty
           FROM diab_his_pha_stock s
           WHERE s.tenant_id = @tenantId AND {KhoScope.StockCondition("s")}
           GROUP BY s.drug_id) t ON t.drug_id = d.id
WHERE d.tenant_id = @tenantId AND d.deleted_at IS NULL AND COALESCE(d.is_active, 1) = 1{extra}
  AND (d.min_stock IS NOT NULL OR t.drug_id IS NOT NULL)
  AND COALESCE(d.min_stock, d.reorder_level, 0) > 0
  AND COALESCE(t.qty, 0) < COALESCE(d.min_stock, d.reorder_level, 0)
ORDER BY (COALESCE(t.qty, 0) / COALESCE(d.min_stock, d.reorder_level, 1)), drug_name", p);

        var outRows = new List<Dictionary<string, object?>>();
        foreach (IDictionary<string, object?> r in rows)
        {
            var qty = D(r["qty"]); var min = D(r["min_stock"]);
            outRows.Add(new()
            {
                ["drug_id"] = S(r["id"]), ["drug_code"] = S(r["code"]), ["drug_name"] = S(r["drug_name"]),
                ["item_type"] = ItemTypeLabel(S(r["item_type"])), ["unit"] = S(r["unit"]),
                ["qty"] = qty, ["qty_pack"] = KhoLedger.FormatPack(qty, I(r["pack_factor"], 1), S(r["pack_unit"]), S(r["unit"])),
                ["min_stock"] = min, ["shortage"] = min - qty,
                ["status"] = qty <= 0 ? "Hết hàng" : "Sắp hết",
            });
        }
        var cols = new List<KhoColumn>
        {
            new("drug_code", "Mã"), new("drug_name", "Tên hàng"), new("item_type", "Loại hàng"), new("unit", "ĐV dùng"),
            new("qty", "Tồn (ĐV dùng)", true), new("qty_pack", "Tồn (quy cách)"), new("min_stock", "Tồn tối thiểu", true),
            new("shortage", "Thiếu", true), new("status", "Tình trạng"),
        };
        return new KhoTable("Tồn dưới mức tối thiểu", $"Tồn dưới mức tối thiểu · {DateTime.Today:dd/MM/yyyy} · {scope.Label}", cols, outRows);
    }

    // ─── Hang dang chuyen ──────────────────────────────────────────────────────
    public static async Task<KhoTable> InTransitAsync(IDbConnection conn, int tenantId, KhoScope scope, string? itemType)
    {
        var p = new DynamicParameters();
        p.Add("tenantId", tenantId);
        scope.AddParams(p);
        var extra = "";
        if (!string.IsNullOrWhiteSpace(itemType)) { extra = " AND d.item_type = @itemType"; p.Add("itemType", itemType.Trim().ToUpperInvariant()); }
        var rows = await conn.QueryAsync($@"
SELECT t.id AS transfer_id, t.transfer_no, t.shipped_at, bf.name AS from_name, bt.name AS to_name,
       d.code AS drug_code, {DrugName} AS drug_name, d.unit, i.lot_no, i.expiry_date,
       CASE WHEN i.qty_shipped > 0 THEN i.qty_shipped ELSE i.qty_requested END AS qty, i.unit_cost
FROM diab_his_pha_stock_transfers t
JOIN diab_his_pha_stock_transfer_items i ON i.transfer_id = t.id AND i.tenant_id = t.tenant_id
LEFT JOIN diab_his_pha_drugs d ON d.id = i.drug_id AND d.tenant_id = t.tenant_id
LEFT JOIN diab_his_sys_branches bf ON bf.id = t.from_branch_id
LEFT JOIN diab_his_sys_branches bt ON bt.id = t.to_branch_id
WHERE t.tenant_id = @tenantId AND t.deleted_at IS NULL AND t.status = 'IN_TRANSIT'
  AND (@allBranches = 1 OR t.from_branch_id IN @scopeBranchIds OR t.to_branch_id IN @scopeBranchIds){extra}
ORDER BY t.shipped_at, t.transfer_no, drug_name", p);

        var outRows = new List<Dictionary<string, object?>>();
        foreach (IDictionary<string, object?> r in rows)
        {
            var qty = D(r["qty"]); var cost = D(r["unit_cost"]);
            outRows.Add(new()
            {
                ["transfer_id"] = S(r["transfer_id"]), ["transfer_no"] = S(r["transfer_no"]),
                ["route"] = $"{S(r["from_name"]) ?? "?"} → {S(r["to_name"]) ?? "?"}", ["shipped_at"] = Vn(Dt(r["shipped_at"])),
                ["drug_code"] = S(r["drug_code"]), ["drug_name"] = S(r["drug_name"]), ["unit"] = S(r["unit"]),
                ["lot"] = S(r["lot_no"]), ["expiry"] = Vn(Dt(r["expiry_date"])), ["qty"] = qty, ["amount"] = Math.Round(qty * cost, 0),
            });
        }
        var cols = new List<KhoColumn>
        {
            new("transfer_no", "Số phiếu"), new("route", "Từ → Đến"), new("shipped_at", "Ngày chuyển"),
            new("drug_code", "Mã"), new("drug_name", "Tên hàng"), new("unit", "ĐV dùng"), new("lot", "Số lô"),
            new("expiry", "HSD"), new("qty", "SL đang chuyển", true), new("amount", "Thành tiền", true),
        };
        var totals = new Dictionary<string, object?> { ["drug_name"] = "Tổng cộng", ["amount"] = outRows.Sum(x => (decimal)x["amount"]!) };
        return new KhoTable("Hàng đang chuyển", $"Hàng đang chuyển (không tính vào tồn kho nào) · {scope.Label}", cols, outRows, totals);
    }

    // ─── The kho ───────────────────────────────────────────────────────────────
    public static async Task<Result<KhoTable>> StockCardAsync(IDbConnection conn, int tenantId, KhoScope scope,
        DateOnly from, DateOnly to, string? drug, string? lot)
    {
        if (string.IsNullOrWhiteSpace(drug))
            return Result<KhoTable>.Failure("KHO_DRUG_REQUIRED", "Chọn mặt hàng để xem thẻ kho.");
        var d = await conn.QueryFirstOrDefaultAsync(
            $@"SELECT d.id, d.code, {DrugName} AS drug_name, d.unit FROM diab_his_pha_drugs d
               WHERE d.tenant_id = @tenantId AND d.deleted_at IS NULL AND (d.id = @drug OR d.code = @drug) LIMIT 1",
            new { tenantId, drug = drug.Trim() });
        if (d == null) return Result<KhoTable>.Failure("KHO_DRUG_NOT_FOUND", "Không tìm thấy mặt hàng.");
        var drugRow = (IDictionary<string, object?>)d;
        var drugId = S(drugRow["id"])!;

        var p = new DynamicParameters();
        p.Add("tenantId", tenantId); p.Add("drugId", drugId);
        p.Add("from", from.ToDateTime(TimeOnly.MinValue));
        p.Add("toNext", to.AddDays(1).ToDateTime(TimeOnly.MinValue));
        scope.AddParams(p);
        var lotCond = "";
        if (!string.IsNullOrWhiteSpace(lot)) { lotCond = " AND s.lot_number = @lot"; p.Add("lot", lot.Trim()); }

        var current = await conn.ExecuteScalarAsync<decimal?>(
            $"SELECT SUM(s.quantity) FROM diab_his_pha_stock s WHERE s.tenant_id = @tenantId AND s.drug_id = @drugId AND {KhoScope.StockCondition("s")}{lotCond}", p) ?? 0m;

        var mv = await conn.QueryAsync($@"
SELECT m.movement_at, m.movement_type, m.quantity, m.reference_type, m.reference_id, m.reason, s.lot_number
FROM diab_his_pha_stock_movements m
JOIN diab_his_pha_stock s ON s.id = m.stock_id AND s.tenant_id = m.tenant_id
WHERE m.tenant_id = @tenantId AND m.deleted_at IS NULL AND m.movement_at >= @from
  AND s.drug_id = @drugId AND {KhoScope.StockCondition("s")}{lotCond}
ORDER BY m.movement_at, m.id", p);

        var all = new List<LedgerMovement>();
        foreach (IDictionary<string, object?> r in mv)
            all.Add(new LedgerMovement(Dt(r["movement_at"]) ?? DateTime.MinValue, S(r["movement_type"]) ?? "", D(r["quantity"]),
                S(r["reference_type"]), S(r["reference_id"]), S(r["reason"]), S(r["lot_number"])));

        var toNext = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var fig = KhoLedger.ComputeFromMovements(current, all, from.ToDateTime(TimeOnly.MinValue), toNext);
        var card = KhoLedger.BuildCard(fig.Opening, all.Where(m => m.At < toNext));

        var rows = new List<Dictionary<string, object?>>
        {
            new() { ["date"] = $"{from:dd/MM/yyyy}", ["voucher"] = "Tồn đầu kỳ", ["balance"] = fig.Opening },
        };
        rows.AddRange(card.Select(c => new Dictionary<string, object?>
        {
            ["date"] = c.Movement.At.ToString("dd/MM/yyyy HH:mm"),
            ["voucher"] = RefLabel(c.Movement.RefType, c.Movement.RefId),
            ["voucher_ref_type"] = c.Movement.RefType, ["voucher_ref_id"] = c.Movement.RefId,
            ["type"] = MovementLabel(c.Movement.Type), ["lot"] = c.Movement.Lot,
            ["in_qty"] = c.In, ["out_qty"] = c.Out, ["balance"] = c.Balance, ["note"] = c.Movement.Note,
        }));
        var cols = new List<KhoColumn>
        {
            new("date", "Ngày"), new("voucher", "Chứng từ"), new("type", "Loại"), new("lot", "Số lô"),
            new("in_qty", "Nhập", true), new("out_qty", "Xuất", true), new("balance", "Tồn", true), new("note", "Ghi chú"),
        };
        var totals = new Dictionary<string, object?>
        {
            ["voucher"] = "Cộng phát sinh / tồn cuối", ["in_qty"] = fig.In, ["out_qty"] = fig.Out, ["balance"] = fig.Closing,
        };
        var name = $"{S(drugRow["code"])} {S(drugRow["drug_name"])} ({S(drugRow["unit"])})";
        var lotText = string.IsNullOrWhiteSpace(lot) ? "" : $" · Lô {lot.Trim()}";
        return Result<KhoTable>.Success(new KhoTable("Thẻ kho", $"Thẻ kho · {name}{lotText} · {Range(from, to)} · {scope.Label}", cols, rows, totals));
    }
}

public record InOutLine(string DrugId, string? DrugCode, string DrugName, string? Unit, string? ItemType,
    string? Lot, DateOnly? Expiry, XntFigures Figures, decimal UnitCost, string Group);

public record InOutResult(string DrugId, string? DrugCode, string DrugName, string? Unit, string? Lot, DateOnly? Expiry,
    XntFigures Figures, decimal UnitCost, decimal Amount, string Group);

/// <summary>Gop dong XNT theo lo hoac theo mat hang; bo dong khong co so lieu. Thuan tuy -> unit test.</summary>
public static class KhoInOutAggregator
{
    public static IReadOnlyList<InOutResult> Aggregate(IEnumerable<InOutLine> lines, bool byLot)
    {
        var nonEmpty = lines.Where(l => l.Figures.Opening != 0 || l.Figures.In != 0 || l.Figures.Out != 0 || l.Figures.Closing != 0);
        if (byLot)
            return nonEmpty.Select(l => new InOutResult(l.DrugId, l.DrugCode, l.DrugName, l.Unit, l.Lot, l.Expiry,
                l.Figures, l.UnitCost, l.Figures.Closing * l.UnitCost, l.Group)).ToList();

        return nonEmpty.GroupBy(l => l.DrugId).Select(g =>
        {
            var f = new XntFigures(g.Sum(x => x.Figures.Opening), g.Sum(x => x.Figures.In), g.Sum(x => x.Figures.Out), g.Sum(x => x.Figures.Closing));
            var amount = g.Sum(x => x.Figures.Closing * x.UnitCost);
            // Gia von binh quan theo ton cuoi; khong con ton thi lay binh quan gia lo.
            var cost = f.Closing != 0 ? amount / f.Closing : g.Average(x => x.UnitCost);
            var first = g.First();
            return new InOutResult(first.DrugId, first.DrugCode, first.DrugName, first.Unit, null, null, f, cost, amount, first.Group);
        }).OrderBy(x => x.DrugName).ToList();
    }
}
