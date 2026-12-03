using System.Data;
using Dapper;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Pharmacy.Approvals;
using ProDiabHis.Application.Pharmacy.Dispensing;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.Billing;

// K-407: hoa don ban le (khong gan luot kham, so BL-...) khi THU DU tien thi tru ton kho chi nhanh theo lo FEFO;
// huy hoa don / hoan het tien thi cong lai DUNG lo da tru. Moi lan tru ghi diab_his_bil_retail_stock_moves
// (migration 9295) -> bam lai / goi lai khong tru hai lan. Toan bo trong 1 transaction, khoa dong hoa don FOR UPDATE.

public enum RetailStockAction { None, Deduct, Restore }

/// <summary>Quy tac thuan (unit test duoc) cho tru kho ban le.</summary>
public static class RetailStockRules
{
    public const string RefType = "RETAIL_INVOICE";

    /// <summary>Hoa don ban le: khong gan luot kham va so hoa don BL-.</summary>
    public static bool IsRetail(Guid? encounterId, string? billNo) =>
        encounterId == null && billNo != null && billNo.StartsWith("BL-", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// PAID va chua tru -> Tru. VOID hoac da hoan het tien (da thu &lt;= 0) ma dang co tru -> Cong lai.
    /// Thu mot phan / hoan mot phan: giu nguyen.
    /// </summary>
    public static RetailStockAction Decide(string status, decimal paidAmount, bool hasActiveDeduction)
    {
        if (status == BillingStatus.Paid && paidAmount > 0)
            return hasActiveDeduction ? RetailStockAction.None : RetailStockAction.Deduct;
        if ((status == BillingStatus.Void || paidAmount <= 0) && hasActiveDeduction)
            return RetailStockAction.Restore;
        return RetailStockAction.None;
    }

    /// <summary>So don vi co ban can tru: so quy cach x he so quy cach.</summary>
    public static decimal UnitsFromPacks(decimal packs, int packFactor) => packs * Math.Max(packFactor, 1);

    /// <summary>Chon lo FEFO (bo lo qua han / het ton). Loi tieng Viet neu khong du ton.</summary>
    public static (IReadOnlyList<LotPick> Picks, string? Error) Allocate(string drugName, string warehouseName,
        IEnumerable<LotOption> lots, decimal units, DateOnly today)
    {
        var list = lots.ToList();
        var (picks, shortage) = KhoDispenseRules.Suggest(list, units, today);
        if (shortage > 0)
        {
            var available = units - shortage;
            return (picks, $"Không đủ tồn kho để bán \"{drugName}\" tại {warehouseName}: còn {available:0.##} (lô còn hạn), cần {units:0.##}.");
        }
        return (picks, null);
    }
}

public sealed class RetailStockError : Exception
{
    public string Code { get; }
    public RetailStockError(string code, string message) : base(message) { Code = code; }
}

public static class RetailStockService
{
    private sealed class RetailLine
    {
        public string DrugId { get; set; } = "";
        public string? DrugName { get; set; }
        public decimal Packs { get; set; }
        public int PackFactor { get; set; }
    }

    private sealed class MoveRow
    {
        public string Id { get; set; } = "";
        public string? StockId { get; set; }
        public string DrugId { get; set; } = "";
        public string LotNumber { get; set; } = "";
        public DateTime? ExpDate { get; set; }
        public int WarehouseId { get; set; }
        public decimal Quantity { get; set; }
        public decimal? UnitCost { get; set; }
    }

    private sealed class LotRow
    {
        public string Id { get; set; } = "";
        public string? LotNumber { get; set; }
        public DateTime ExpDate { get; set; }
        public decimal Quantity { get; set; }
        public decimal? ImportPrice { get; set; }
    }

    public static async Task<bool> HasActiveDeductionAsync(IDbConnection conn, int tenantId, Guid billingId, IDbTransaction? tx = null) =>
        await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM diab_his_bil_retail_stock_moves WHERE tenant_id = @tenantId AND billing_id = @billingId AND restored_at IS NULL",
            new { tenantId, billingId = billingId.ToString() }, tx) > 0;

    /// <summary>Kho cua chi nhanh (khong phai kho tong). Null neu chi nhanh chua cau hinh kho.</summary>
    public static async Task<WarehouseInfo?> BranchWarehouseAsync(IDbConnection conn, int tenantId, int? branchId, IDbTransaction? tx = null)
    {
        if (branchId is null or <= 0) return null;
        var id = await conn.ExecuteScalarAsync<int?>(
            @"SELECT id FROM pha_warehouses
              WHERE tenant_id = @tenantId AND branch_id = @branchId AND deleted_at IS NULL AND COALESCE(is_central, 0) = 0
              ORDER BY id LIMIT 1",
            new { tenantId, branchId }, tx);
        return id == null ? null : await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, id.Value, tx);
    }

    /// <summary>
    /// Tru ton cho hoa don ban le (idempotent). Nem RetailStockError neu khong du ton / chua co kho; khi do khong tru gi.
    /// </summary>
    public static async Task DeductAsync(IDapperConnectionFactory db, int tenantId, Guid billingId, int? branchId, string? userId)
    {
        using var conn = (IDbConnection)db.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();
        try
        {
            // Khoa hoa don: hai yeu cau thu tien dong thoi chi mot ben duoc tru.
            await conn.ExecuteScalarAsync<string?>(
                "SELECT id FROM diab_his_bil_billing WHERE id = @id AND tenant_id = @tenantId FOR UPDATE",
                new { id = billingId.ToString(), tenantId }, tx);
            if (await HasActiveDeductionAsync(conn, tenantId, billingId, tx)) { tx.Commit(); return; }

            var wh = await BranchWarehouseAsync(conn, tenantId, branchId, tx)
                ?? throw new RetailStockError("WAREHOUSE_NOT_FOUND", "Chi nhánh đang làm việc chưa có kho, không trừ tồn được cho hoá đơn bán lẻ.");

            var lines = (await conn.QueryAsync<RetailLine>(
                @"SELECT CAST(bi.ref_id AS CHAR) AS DrugId, d.name AS DrugName, SUM(bi.quantity) AS Packs, COALESCE(d.pack_factor, 1) AS PackFactor
                  FROM diab_his_bil_billing_items bi
                  INNER JOIN diab_his_pha_drugs d ON d.id = bi.ref_id AND d.tenant_id = bi.tenant_id
                  WHERE bi.tenant_id = @tenantId AND bi.billing_id = @billingId AND bi.item_type = 'DRUG' AND bi.ref_id IS NOT NULL
                  GROUP BY bi.ref_id, d.name, d.pack_factor",
                new { tenantId, billingId = billingId.ToString() }, tx)).ToList();

            var today = DateOnly.FromDateTime(DateTime.Now);
            foreach (var line in lines)
            {
                var units = RetailStockRules.UnitsFromPacks(line.Packs, line.PackFactor);
                if (units <= 0) continue;
                var lots = (await conn.QueryAsync<LotRow>(
                    $@"SELECT CAST(s.id AS CHAR) AS Id, s.lot_number AS LotNumber, s.exp_date AS ExpDate, s.quantity AS Quantity, s.import_price AS ImportPrice
                       FROM diab_his_pha_stock s
                       WHERE s.tenant_id = @tenantId AND s.drug_id = @drugId AND s.quantity > 0 AND s.deleted_at IS NULL
                         AND {WarehouseStockLedger.InWarehouse}
                       FOR UPDATE",
                    new { tenantId, drugId = line.DrugId, whId = wh.Id, whBranchId = wh.BranchId }, tx)).ToList();
                var name = line.DrugName ?? line.DrugId;
                var (picks, error) = RetailStockRules.Allocate(name, wh.Name,
                    lots.Select(l => new LotOption(l.Id, l.LotNumber ?? "", DateOnly.FromDateTime(l.ExpDate), l.Quantity, l.ImportPrice ?? 0m)),
                    units, today);
                if (error != null) throw new RetailStockError("PHARMACY_STOCK_INSUFFICIENT", error);

                foreach (var pick in picks)
                {
                    var lot = lots.First(l => l.Id == pick.StockId);
                    // Tru dung dong ton (lo) da khoa FOR UPDATE; dieu kien quantity >= @qty chan ton am.
                    var n = await conn.ExecuteAsync(
                        @"UPDATE diab_his_pha_stock SET quantity = quantity - @qty, warehouse_id = @whId, updated_at = NOW()
                          WHERE id = @id AND tenant_id = @tenantId AND quantity >= @qty",
                        new { qty = pick.Quantity, whId = wh.Id, id = pick.StockId, tenantId }, tx);
                    if (n == 0)
                        throw new RetailStockError("PHARMACY_STOCK_INSUFFICIENT",
                            $"Không đủ tồn kho để bán \"{name}\" (lô {pick.BatchNo}).");
                    await InsertMovementAsync(conn, tx, tenantId, wh, pick.StockId, "EXPORT", -pick.Quantity, lot.ImportPrice,
                        billingId, "Bán lẻ");
                    await conn.ExecuteAsync(
                        @"INSERT INTO diab_his_bil_retail_stock_moves
                            (id, tenant_id, billing_id, drug_id, warehouse_id, stock_id, lot_number, exp_date, quantity, unit_cost, created_by, created_at)
                          VALUES (@id, @tenantId, @billingId, @drugId, @whId, @stockId, @lot, @exp, @qty, @cost, @userId, NOW())",
                        new
                        {
                            id = Guid.NewGuid().ToString(), tenantId, billingId = billingId.ToString(), drugId = line.DrugId,
                            whId = wh.Id, stockId = pick.StockId, lot = pick.BatchNo, exp = lot.ExpDate, qty = pick.Quantity,
                            cost = lot.ImportPrice, userId
                        }, tx);
                }
            }
            tx.Commit();
        }
        catch (StockLedgerException ex)
        {
            tx.Rollback();
            throw new RetailStockError(ex.Code, ex.Message);
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    private static Task InsertMovementAsync(IDbConnection conn, IDbTransaction tx, int tenantId, WarehouseInfo wh, string stockId,
        string movementType, decimal signedQty, decimal? unitCost, Guid billingId, string reason) =>
        conn.ExecuteAsync(
            @"INSERT INTO diab_his_pha_stock_movements (tenant_id, branch_id, stock_id, warehouse_id, movement_type, quantity, unit_price, reason, reference_type, reference_id, movement_at, created_at, updated_at)
              VALUES (@tenantId, @branchId, @stockId, @wh, @movementType, @signedQty, @unitCost, @reason, @refType, @refId, NOW(), NOW(), NOW())",
            new { tenantId, branchId = wh.BranchId, stockId, wh = wh.Id.ToString(), movementType, signedQty, unitCost, reason,
                  refType = RetailStockRules.RefType, refId = billingId.ToString() }, tx);

    /// <summary>Cong lai dung lo da tru (idempotent: chi dong chua restored).</summary>
    public static async Task RestoreAsync(IDapperConnectionFactory db, int tenantId, Guid billingId)
    {
        using var conn = (IDbConnection)db.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();
        try
        {
            await conn.ExecuteScalarAsync<string?>(
                "SELECT id FROM diab_his_bil_billing WHERE id = @id AND tenant_id = @tenantId FOR UPDATE",
                new { id = billingId.ToString(), tenantId }, tx);
            var moves = (await conn.QueryAsync<MoveRow>(
                @"SELECT id AS Id, stock_id AS StockId, drug_id AS DrugId, lot_number AS LotNumber, exp_date AS ExpDate, warehouse_id AS WarehouseId,
                         quantity AS Quantity, unit_cost AS UnitCost
                  FROM diab_his_bil_retail_stock_moves
                  WHERE tenant_id = @tenantId AND billing_id = @billingId AND restored_at IS NULL FOR UPDATE",
                new { tenantId, billingId = billingId.ToString() }, tx)).ToList();
            foreach (var m in moves)
            {
                var wh = await WarehouseStockLedger.GetWarehouseAsync(conn, tenantId, m.WarehouseId, tx)
                    ?? throw new RetailStockError("WAREHOUSE_NOT_FOUND", "Không tìm thấy kho đã trừ tồn của hoá đơn bán lẻ.");
                // Cong lai dung dong ton da tru; dong do mat (hiem) thi cong theo lo trong kho qua so cai kho.
                var n = string.IsNullOrEmpty(m.StockId) ? 0 : await conn.ExecuteAsync(
                    "UPDATE diab_his_pha_stock SET quantity = quantity + @qty, updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId",
                    new { qty = m.Quantity, id = m.StockId, tenantId }, tx);
                if (n > 0)
                    await InsertMovementAsync(conn, tx, tenantId, wh, m.StockId!, "RETURN", m.Quantity, m.UnitCost,
                        billingId, "Huỷ/hoàn hoá đơn bán lẻ");
                else
                    await WarehouseStockLedger.IncreaseAsync(conn, tx, tenantId, wh, m.DrugId, m.LotNumber,
                        m.ExpDate.HasValue ? DateOnly.FromDateTime(m.ExpDate.Value) : null, m.Quantity, m.UnitCost,
                        "RETURN", RetailStockRules.RefType, billingId.ToString(), "Huỷ/hoàn hoá đơn bán lẻ");
            }
            if (moves.Count > 0)
                await conn.ExecuteAsync(
                    "UPDATE diab_his_bil_retail_stock_moves SET restored_at = NOW() WHERE tenant_id = @tenantId AND billing_id = @billingId AND restored_at IS NULL",
                    new { tenantId, billingId = billingId.ToString() }, tx);
            tx.Commit();
        }
        catch (StockLedgerException ex)
        {
            tx.Rollback();
            throw new RetailStockError(ex.Code, ex.Message);
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    /// <summary>Dong bo ton theo trang thai hoa don (sau khi da luu). Khong phai ban le -> bo qua.</summary>
    public static async Task SyncAsync(IDapperConnectionFactory db, Domain.Entities.Billing billing, int? branchId, string? userId)
    {
        if (!RetailStockRules.IsRetail(billing.EncounterId, billing.BillNo)) return;
        bool active;
        using (var conn = (IDbConnection)db.CreateConnection())
            active = await HasActiveDeductionAsync(conn, billing.TenantId, billing.Id);
        switch (RetailStockRules.Decide(billing.Status, billing.PaidAmount, active))
        {
            case RetailStockAction.Deduct:
                await DeductAsync(db, billing.TenantId, billing.Id, billing.BranchId ?? branchId, userId);
                break;
            case RetailStockAction.Restore:
                await RestoreAsync(db, billing.TenantId, billing.Id);
                break;
        }
    }
}
