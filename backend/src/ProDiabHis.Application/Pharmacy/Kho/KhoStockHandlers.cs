using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;
using static ProDiabHis.Application.Pharmacy.Kho.KhoSqlUtil;

namespace ProDiabHis.Application.Pharmacy.Kho;

// Figma "2. Kho" 06.1 Ton kho (K-401 phan doc) + Lark HIS-051 (tim ten/ma/hoat chat), HIS-052 (SL nhap/xuat trong khoang ngay).

public record ListKhoWarehousesQuery : IRequest<Result<IReadOnlyList<KhoWarehouseDto>>>;

public record KhoStockQuery(
    int? WarehouseId, string? Search, string? ItemType, string? Lot, string? Status,
    DateOnly? From, DateOnly? To) : IRequest<Result<KhoStockPage>>;

public class ListKhoWarehousesHandler : IRequestHandler<ListKhoWarehousesQuery, Result<IReadOnlyList<KhoWarehouseDto>>>
{
    private readonly IDapperConnectionFactory _db; private readonly ICurrentUser _user;
    private readonly IPermissionChecker _perm; private readonly IBranchProvider _branch;
    public ListKhoWarehousesHandler(IDapperConnectionFactory db, ICurrentUser user, IPermissionChecker perm, IBranchProvider branch)
    { _db = db; _user = user; _perm = perm; _branch = branch; }

    public async Task<Result<IReadOnlyList<KhoWarehouseDto>>> Handle(ListKhoWarehousesQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var scope = await KhoScopeResolver.ResolveAsync(conn, _user, _perm, _branch, null);
        return Result<IReadOnlyList<KhoWarehouseDto>>.Success(scope.Value!.Warehouses);
    }
}

public class KhoStockHandler : IRequestHandler<KhoStockQuery, Result<KhoStockPage>>
{
    public const int NearExpiryDays = 60;
    private const int MaxRows = 5000;
    private readonly IDapperConnectionFactory _db; private readonly ICurrentUser _user;
    private readonly IPermissionChecker _perm; private readonly IBranchProvider _branch;
    public KhoStockHandler(IDapperConnectionFactory db, ICurrentUser user, IPermissionChecker perm, IBranchProvider branch)
    { _db = db; _user = user; _perm = perm; _branch = branch; }

    public async Task<Result<KhoStockPage>> Handle(KhoStockQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var sr = await KhoScopeResolver.ResolveAsync(conn, _user, _perm, _branch, q.WarehouseId);
        if (!sr.IsSuccess) return Result<KhoStockPage>.Failure(sr.ErrorCode!, sr.ErrorMessage!);
        var scope = sr.Value!;
        var rows = await LoadAsync(conn, _user.TenantId!.Value, scope, q.Search, q.ItemType, q.From, q.To);

        var lots = rows.Select(r => r.Lot).Where(l => l != "").Distinct().OrderBy(l => l).ToList();
        IEnumerable<KhoStockRow> filtered = rows;
        if (!string.IsNullOrWhiteSpace(q.Lot)) filtered = filtered.Where(r => r.Lot == q.Lot.Trim());
        var baseRows = filtered.ToList();
        var summary = new KhoStockSummary(
            baseRows.Count(r => r.IsLow), baseRows.Count(r => r.IsNearExpiry), baseRows.Count(r => r.IsExpired));

        filtered = (q.Status ?? "").ToLowerInvariant() switch
        {
            "low" => baseRows.Where(r => r.IsLow),
            "near_expiry" => baseRows.Where(r => r.IsNearExpiry),
            "expired" => baseRows.Where(r => r.IsExpired),
            _ => baseRows,
        };
        var items = filtered.ToList();
        return Result<KhoStockPage>.Success(new KhoStockPage(scope.Label, scope.Warehouses, summary, lots, items, items.Count));
    }

    /// <summary>Ton theo lo trong pham vi kho. Lo het so luong chi hien khi co bien dong trong khoang ngay.</summary>
    internal static async Task<List<KhoStockRow>> LoadAsync(
        IDbConnection conn, int tenantId, KhoScope scope, string? search, string? itemType, DateOnly? from, DateOnly? to)
    {
        var p = new DynamicParameters();
        p.Add("tenantId", tenantId);
        scope.AddParams(p);
        var where = new List<string> { "s.tenant_id = @tenantId", KhoScope.StockCondition("s") };
        if (!string.IsNullOrWhiteSpace(search))
        {
            where.Add("(d.code LIKE @q OR d.name LIKE @q OR d.name_vi LIKE @q OR d.generic_name LIKE @q OR d.brand_name LIKE @q)");
            p.Add("q", "%" + search.Trim() + "%");
        }
        if (!string.IsNullOrWhiteSpace(itemType)) { where.Add("d.item_type = @itemType"); p.Add("itemType", itemType.Trim().ToUpperInvariant()); }

        var hasRange = from.HasValue || to.HasValue;
        string rangeSelect = "NULL AS in_qty, NULL AS out_qty", rangeJoin = "";
        if (hasRange)
        {
            var f = (from ?? DateOnly.MinValue.AddYears(1999)).ToDateTime(TimeOnly.MinValue);
            var t = (to ?? DateOnly.FromDateTime(DateTime.Today)).AddDays(1).ToDateTime(TimeOnly.MinValue);
            p.Add("from", f); p.Add("toNext", t);
            var sg = KhoLedger.SignedSql("m");
            rangeSelect = "COALESCE(r.in_qty, 0) AS in_qty, COALESCE(r.out_qty, 0) AS out_qty";
            rangeJoin = $@"LEFT JOIN (SELECT m.stock_id, SUM(GREATEST({sg}, 0)) AS in_qty, SUM(GREATEST(-{sg}, 0)) AS out_qty
                                     FROM diab_his_pha_stock_movements m
                                     WHERE m.tenant_id = @tenantId AND m.deleted_at IS NULL
                                       AND m.movement_at >= @from AND m.movement_at < @toNext
                                     GROUP BY m.stock_id) r ON r.stock_id = s.id";
            where.Add("(s.quantity <> 0 OR r.stock_id IS NOT NULL)");
        }
        else where.Add("s.quantity <> 0");

        var sql = $@"
SELECT s.id, s.drug_id, s.warehouse_id, w.code AS wh_code, w.name AS wh_name,
       d.code AS drug_code, {DrugName} AS drug_name, d.generic_name, d.strength, d.item_type, d.unit,
       d.pack_unit, d.pack_factor, COALESCE(d.min_stock, d.reorder_level, 0) AS min_stock,
       s.lot_number, s.exp_date, s.quantity, s.import_price, DATEDIFF(s.exp_date, CURDATE()) AS dte,
       COALESCE(t.total_qty, 0) AS total_qty, {rangeSelect}
FROM diab_his_pha_stock s
JOIN diab_his_pha_drugs d ON d.id = s.drug_id AND d.tenant_id = s.tenant_id
LEFT JOIN pha_warehouses w ON w.id = s.warehouse_id AND w.tenant_id = s.tenant_id
LEFT JOIN (SELECT s2.drug_id, SUM(CASE WHEN s2.exp_date >= CURDATE() THEN s2.quantity ELSE 0 END) AS total_qty
           FROM diab_his_pha_stock s2
           WHERE s2.tenant_id = @tenantId AND {KhoScope.StockCondition("s2")}
           GROUP BY s2.drug_id) t ON t.drug_id = s.drug_id
{rangeJoin}
WHERE {string.Join(" AND ", where)}
ORDER BY drug_name, s.exp_date
LIMIT {MaxRows}";

        var raw = await conn.QueryAsync(sql, p);
        var list = new List<KhoStockRow>();
        foreach (IDictionary<string, object?> r in raw)
        {
            var qty = D(r["quantity"]);
            var dte = I(r["dte"], 9999);
            var min = D(r["min_stock"]);
            var total = D(r["total_qty"]);
            var expired = dte < 0;
            var low = !expired && min > 0 && total < min;
            var near = !expired && qty > 0 && dte <= NearExpiryDays;
            var packFactor = I(r["pack_factor"], 1);
            list.Add(new KhoStockRow(
                S(r["id"])!, S(r["drug_id"])!, S(r["drug_code"]), S(r["drug_name"]) ?? "", S(r["generic_name"]), S(r["strength"]),
                S(r["item_type"]) ?? "THUOC", S(r["unit"]), S(r["pack_unit"]), packFactor,
                KhoLedger.FormatPack(qty, packFactor, S(r["pack_unit"]), S(r["unit"])),
                qty, 0m, IN(r["warehouse_id"]), S(r["wh_code"]), S(r["wh_name"]),
                S(r["lot_number"]) ?? "", Do(r["exp_date"]), dte, min, total,
                low, near, expired, KhoLedger.Status(qty, dte, low, NearExpiryDays), D(r["import_price"]),
                DN(r["in_qty"]), DN(r["out_qty"])));
        }
        return list;
    }
}
