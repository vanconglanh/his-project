using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;
using static ProDiabHis.Application.Pharmacy.Kho.KhoSqlUtil;

namespace ProDiabHis.Application.Pharmacy.Kho;

// Figma "2. Kho" 01.1 Tong quan kho (K-503). Moi the: so dem = so dong danh sach (tra kem bang);
// loi mot the khong chan trang (Count = null, Error co noi dung).

public record KhoDashboardQuery(int? WarehouseId) : IRequest<Result<KhoDashboard>>;

public class KhoDashboardHandler : IRequestHandler<KhoDashboardQuery, Result<KhoDashboard>>
{
    private readonly IDapperConnectionFactory _db; private readonly ICurrentUser _user;
    private readonly IPermissionChecker _perm; private readonly IBranchProvider _branch;
    public KhoDashboardHandler(IDapperConnectionFactory db, ICurrentUser user, IPermissionChecker perm, IBranchProvider branch)
    { _db = db; _user = user; _perm = perm; _branch = branch; }

    public async Task<Result<KhoDashboard>> Handle(KhoDashboardQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var sr = await KhoScopeResolver.ResolveAsync(conn, _user, _perm, _branch, q.WarehouseId);
        if (!sr.IsSuccess) return Result<KhoDashboard>.Failure(sr.ErrorCode!, sr.ErrorMessage!);
        var scope = sr.Value!;
        var tenantId = _user.TenantId!.Value;

        var cards = new List<KhoDashboardCard>
        {
            await Card("pending", "Chờ duyệt", "/pharmacy/stock-transfers", () => PendingAsync(conn, tenantId, scope)),
            await Card("requests_waiting", "Yêu cầu chờ lập phiếu", "/pharmacy/requests", () => RequestsWaitingAsync(conn, tenantId, scope)),
            await Card("in_transit", "Hàng đang chuyển", "/pharmacy/reports?type=in-transit", () => InTransitAsync(conn, tenantId, scope)),
            await Card("low_stock", "Tồn thấp", "/pharmacy?tab=stock&status=low", () => KhoReports.BelowMinAsync(conn, tenantId, scope, null)),
            await Card("near_expiry", "Sắp hết hạn (60 ngày)", "/pharmacy?tab=stock&status=near_expiry", () => LotsAsync(conn, tenantId, scope, false)),
            await Card("expired", "Lô quá hạn", "/pharmacy?tab=stock&status=expired", () => LotsAsync(conn, tenantId, scope, true)),
        };
        return Result<KhoDashboard>.Success(new KhoDashboard(scope.Label, cards));
    }

    private static async Task<KhoDashboardCard> Card(string key, string title, string href, Func<Task<KhoTable>> load)
    {
        try
        {
            var t = await load();
            return new KhoDashboardCard(key, title, t.Rows.Count, null, href, t);
        }
        catch (Exception)
        {
            return new KhoDashboardCard(key, title, null, "Không tải được dữ liệu thẻ này.", href, null);
        }
    }

    // Phieu chuyen kho cho duyet. Engine duyet PO/GRN (K-207) lam o nhanh khac: neu bang PO co trang thai
    // PENDING_APPROVAL thi tinh them, loi truy van PO duoc bo qua (khong lam hong the).
    private static async Task<KhoTable> PendingAsync(IDbConnection conn, int tenantId, KhoScope scope)
    {
        var p = new DynamicParameters(); p.Add("tenantId", tenantId); scope.AddParams(p);
        var rows = new List<Dictionary<string, object?>>();
        var tr = await conn.QueryAsync(@"
SELECT t.id, t.transfer_no, t.requested_at, t.created_at, bf.name AS from_name, bt.name AS to_name
FROM diab_his_pha_stock_transfers t
LEFT JOIN diab_his_sys_branches bf ON bf.id = t.from_branch_id
LEFT JOIN diab_his_sys_branches bt ON bt.id = t.to_branch_id
WHERE t.tenant_id = @tenantId AND t.deleted_at IS NULL AND t.status = 'PENDING_APPROVAL'
  AND (@allBranches = 1 OR t.from_branch_id IN @scopeBranchIds OR t.to_branch_id IN @scopeBranchIds)
ORDER BY COALESCE(t.requested_at, t.created_at)", p);
        foreach (IDictionary<string, object?> r in tr)
        {
            var at = Dt(r["requested_at"]) ?? Dt(r["created_at"]);
            rows.Add(new()
            {
                ["id"] = S(r["id"]), ["kind"] = "Phiếu chuyển kho", ["code"] = S(r["transfer_no"]),
                ["detail"] = $"{S(r["from_name"])} → {S(r["to_name"])}", ["created_at"] = Vn(at),
                ["overdue"] = at.HasValue && at.Value < DateTime.Now.AddDays(-1) ? "Quá 1 ngày" : "",
                ["href"] = $"/pharmacy/stock-transfers/{S(r["id"])}",
            });
        }
        try
        {
            var po = await conn.QueryAsync(@"
SELECT po.id, po.order_no, po.created_at, s.name AS supplier_name
FROM diab_his_pha_purchase_orders po
LEFT JOIN diab_his_pha_suppliers s ON s.id = po.supplier_id
WHERE po.tenant_id = @tenantId AND po.deleted_at IS NULL AND po.status = 'PENDING_APPROVAL'
  AND (@inclUnassigned = 1 OR po.warehouse_id IN @whIds)
ORDER BY po.created_at", p);
            foreach (IDictionary<string, object?> r in po)
            {
                var at = Dt(r["created_at"]);
                rows.Add(new()
                {
                    ["id"] = S(r["id"]), ["kind"] = "Đơn đặt hàng", ["code"] = S(r["order_no"]),
                    ["detail"] = S(r["supplier_name"]), ["created_at"] = Vn(at),
                    ["overdue"] = at.HasValue && at.Value < DateTime.Now.AddDays(-1) ? "Quá 1 ngày" : "",
                    ["href"] = "/pharmacy/purchase-orders",
                });
            }
        }
        catch (Exception) { /* bang/cot PO chua co trang thai duyet o nhanh nay */ }

        var cols = new List<KhoColumn>
        {
            new("kind", "Loại phiếu"), new("code", "Số phiếu"), new("detail", "Nội dung"),
            new("created_at", "Ngày lập"), new("overdue", "Cảnh báo"),
        };
        return new KhoTable("Chờ duyệt", "Phiếu chờ duyệt", cols, rows);
    }

    // Yeu cau xin hang da gui (SUBMITTED) hoac moi chuyen mot phan (PARTIAL): kho cap can lap phieu chuyen.
    // Pham vi: kho xin hoac kho cap nam trong pham vi kho nguoi dung.
    private static async Task<KhoTable> RequestsWaitingAsync(IDbConnection conn, int tenantId, KhoScope scope)
    {
        var p = new DynamicParameters(); p.Add("tenantId", tenantId); scope.AddParams(p);
        var rs = await conn.QueryAsync(@"
SELECT r.id, r.request_no, r.status, r.need_by, r.submitted_at, r.created_at, rw.name AS rw_name, sw.name AS sw_name
FROM diab_his_pha_stock_requests r
LEFT JOIN pha_warehouses rw ON rw.id = r.requesting_warehouse_id AND rw.tenant_id = r.tenant_id
LEFT JOIN pha_warehouses sw ON sw.id = r.supplying_warehouse_id AND sw.tenant_id = r.tenant_id
WHERE r.tenant_id = @tenantId AND r.status IN ('SUBMITTED', 'PARTIAL') AND r.deleted_at IS NULL
  AND (@inclUnassigned = 1 OR r.requesting_warehouse_id IN @whIds OR r.supplying_warehouse_id IN @whIds)
ORDER BY COALESCE(r.submitted_at, r.created_at)", p);
        var rows = new List<Dictionary<string, object?>>();
        foreach (IDictionary<string, object?> r in rs)
        {
            var at = Dt(r["submitted_at"]) ?? Dt(r["created_at"]);
            rows.Add(new()
            {
                ["id"] = S(r["id"]), ["code"] = S(r["request_no"]),
                ["detail"] = $"{S(r["rw_name"])} ← {S(r["sw_name"])}",
                ["status"] = S(r["status"]) == "PARTIAL" ? "Đã chuyển một phần" : "Chờ lập phiếu",
                ["created_at"] = Vn(at),
                ["need_by"] = r["need_by"] is DateTime nb ? nb.ToString("dd/MM/yyyy") : S(r["need_by"]),
                ["href"] = $"/pharmacy/requests/{S(r["id"])}",
            });
        }
        var cols = new List<KhoColumn>
        {
            new("code", "Số yêu cầu"), new("detail", "Kho xin ← Kho cấp"), new("status", "Trạng thái"),
            new("created_at", "Ngày gửi"), new("need_by", "Cần trước"),
        };
        return new KhoTable("Yêu cầu chờ lập phiếu", "Yêu cầu xin hàng đã gửi, chờ kho cấp lập phiếu chuyển", cols, rows);
    }

    private static async Task<KhoTable> InTransitAsync(IDbConnection conn, int tenantId, KhoScope scope)
    {
        var p = new DynamicParameters(); p.Add("tenantId", tenantId); scope.AddParams(p);
        var tr = await conn.QueryAsync(@"
SELECT t.id, t.transfer_no, t.shipped_at, t.total_value, bf.name AS from_name, bt.name AS to_name
FROM diab_his_pha_stock_transfers t
LEFT JOIN diab_his_sys_branches bf ON bf.id = t.from_branch_id
LEFT JOIN diab_his_sys_branches bt ON bt.id = t.to_branch_id
WHERE t.tenant_id = @tenantId AND t.deleted_at IS NULL AND t.status = 'IN_TRANSIT'
  AND (@allBranches = 1 OR t.from_branch_id IN @scopeBranchIds OR t.to_branch_id IN @scopeBranchIds)
ORDER BY t.shipped_at", p);
        var rows = new List<Dictionary<string, object?>>();
        foreach (IDictionary<string, object?> r in tr)
            rows.Add(new()
            {
                ["id"] = S(r["id"]), ["code"] = S(r["transfer_no"]),
                ["detail"] = $"{S(r["from_name"])} → {S(r["to_name"])}", ["shipped_at"] = Vn(Dt(r["shipped_at"])),
                ["amount"] = D(r["total_value"]), ["href"] = $"/pharmacy/stock-transfers/{S(r["id"])}",
            });
        var cols = new List<KhoColumn>
        {
            new("code", "Số phiếu"), new("detail", "Từ → Đến"), new("shipped_at", "Ngày chuyển"), new("amount", "Giá trị", true),
        };
        return new KhoTable("Hàng đang chuyển", "Phiếu đang chuyển, chờ bên nhận xác nhận", cols, rows);
    }

    private static async Task<KhoTable> LotsAsync(IDbConnection conn, int tenantId, KhoScope scope, bool expired)
    {
        var rows = await KhoStockHandler.LoadAsync(conn, tenantId, scope, null, null, null, null);
        var pick = rows.Where(r => expired ? r.IsExpired && r.Quantity > 0 : r.IsNearExpiry).OrderBy(r => r.ExpiryDate).ToList();
        var outRows = pick.Select(r => new Dictionary<string, object?>
        {
            ["drug_id"] = r.DrugId, ["drug_code"] = r.DrugCode, ["drug_name"] = r.DrugName, ["warehouse"] = r.WarehouseName,
            ["lot"] = r.Lot, ["expiry"] = r.ExpiryDate?.ToString("dd/MM/yyyy"), ["days"] = r.DaysToExpiry, ["qty_pack"] = r.QtyPackText,
        }).ToList();
        var cols = new List<KhoColumn>
        {
            new("drug_code", "Mã"), new("drug_name", "Tên hàng"), new("warehouse", "Kho"), new("lot", "Số lô"),
            new("expiry", "HSD"), new("days", "Còn (ngày)", true), new("qty_pack", "Tồn (quy cách)"),
        };
        return new KhoTable(expired ? "Lô quá hạn" : "Sắp hết hạn", expired ? "Lô đã quá hạn, không được phát" : "Lô hết hạn trong 60 ngày", cols, outRows);
    }
}
