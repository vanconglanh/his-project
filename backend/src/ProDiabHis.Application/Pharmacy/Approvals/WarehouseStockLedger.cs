using System.Data;
using Dapper;

namespace ProDiabHis.Application.Pharmacy.Approvals;

public record WarehouseInfo(int Id, string Code, string Name, int? BranchId, bool IsCentral);

public class StockLedgerException : Exception
{
    public string Code { get; }
    public StockLedgerException(string code, string message) : base(message) { Code = code; }
}

/// <summary>
/// Ghi ton theo kho + lo (K-107 phan dung chung cho dot 3-5). Ton luu o diab_his_pha_stock (them cot warehouse_id, migration 9275);
/// dong cu chua co warehouse_id duoc coi thuoc kho cua chi nhanh (branch_id) — kho tong co branch_id NULL.
/// Moi thay doi ghi them mot dong diab_his_pha_stock_movements trong CUNG giao dich; khong cho ton am.
/// </summary>
public static class WarehouseStockLedger
{
    public static async Task<WarehouseInfo?> GetWarehouseAsync(IDbConnection conn, int tenantId, int warehouseId, IDbTransaction? tx = null)
    {
        var r = await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT id, code, name, branch_id, COALESCE(is_central, 0) AS is_central FROM pha_warehouses
              WHERE id = @warehouseId AND tenant_id = @tenantId AND deleted_at IS NULL",
            new { tenantId, warehouseId }, tx);
        if (r == null) return null;
        return new WarehouseInfo((int)r.id, (string)r.code, (string)r.name, (int?)r.branch_id, Convert.ToInt32(r.is_central) == 1);
    }

    /// <summary>
    /// Kho tong theo phap nhan (9301): phap nhan cua chi nhanh (branchId) -> phap nhan chinh -> kho tong bat ky cua tenant.
    /// Chi 1 phap nhan thi ket qua y nhu truoc (kho tong duy nhat).
    /// </summary>
    public static async Task<WarehouseInfo?> GetCentralAsync(IDbConnection conn, int tenantId, IDbTransaction? tx = null, int? branchId = null)
    {
        var id = await conn.ExecuteScalarAsync<int?>(
            @"SELECT w.id FROM pha_warehouses w
              LEFT JOIN diab_his_sys_branches b ON b.id = @branchId AND b.tenant_id = w.tenant_id
              LEFT JOIN diab_his_sys_clinics pc ON pc.tenant_id = w.tenant_id AND pc.is_primary = 1 AND pc.deleted_at IS NULL
              WHERE w.tenant_id = @tenantId AND w.is_central = 1 AND w.deleted_at IS NULL
              ORDER BY (w.legal_entity_id <=> b.clinic_id AND b.clinic_id IS NOT NULL) DESC,
                       (w.legal_entity_id <=> pc.id AND pc.id IS NOT NULL) DESC, w.id
              LIMIT 1",
            new { tenantId, branchId }, tx);
        return id == null ? null : await GetWarehouseAsync(conn, tenantId, id.Value, tx);
    }

    /// <summary>Dieu kien dong ton thuoc kho (alias s). Tham so: @whId, @whBranchId.</summary>
    public const string InWarehouse =
        "(s.warehouse_id = @whId OR (s.warehouse_id IS NULL AND s.branch_id <=> @whBranchId))";

    /// <summary>Cap so phieu tang dan theo tenant + tien to (PO-0001, GRN-0001, CK-0001, YC-0001, DC-0001).</summary>
    public static async Task<string> NextDocNoAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string prefix)
    {
        await conn.ExecuteAsync(
            @"INSERT INTO diab_his_pha_doc_counters (tenant_id, prefix, last_no) VALUES (@tenantId, @prefix, 0)
              ON DUPLICATE KEY UPDATE last_no = last_no", new { tenantId, prefix }, tx);
        await conn.ExecuteAsync(
            "UPDATE diab_his_pha_doc_counters SET last_no = last_no + 1 WHERE tenant_id = @tenantId AND prefix = @prefix",
            new { tenantId, prefix }, tx);
        var no = await conn.ExecuteScalarAsync<long>(
            "SELECT last_no FROM diab_his_pha_doc_counters WHERE tenant_id = @tenantId AND prefix = @prefix",
            new { tenantId, prefix }, tx);
        return $"{prefix}-{no:D4}";
    }

    /// <summary>Tang ton lo trong kho (GRN duyet, nhan chuyen kho, dieu chinh +).</summary>
    public static async Task<decimal> IncreaseAsync(IDbConnection conn, IDbTransaction tx, int tenantId, WarehouseInfo wh,
        string drugId, string? lotNo, DateOnly? expiry, decimal qty, decimal? unitCost,
        string movementType, string refType, string refId, string? reason = null)
    {
        if (qty <= 0) return 0;
        var lot = string.IsNullOrWhiteSpace(lotNo) ? "" : lotNo.Trim();
        var row = await conn.QueryFirstOrDefaultAsync<dynamic>(
            $@"SELECT s.id, s.quantity, s.exp_date FROM diab_his_pha_stock s
               WHERE s.tenant_id = @tenantId AND s.drug_id = @drugId AND COALESCE(s.lot_number, '') = @lot
                 AND {InWarehouse}
               ORDER BY s.warehouse_id IS NULL, s.created_at LIMIT 1 FOR UPDATE",
            new { tenantId, drugId, lot, whId = wh.Id, whBranchId = wh.BranchId }, tx);
        string stockId;
        decimal after;
        if (row != null)
        {
            stockId = row.id.ToString();
            after = Convert.ToDecimal(row.quantity) + qty;
            await conn.ExecuteAsync(
                @"UPDATE diab_his_pha_stock SET quantity = quantity + @qty, warehouse_id = @whId,
                         exp_date = COALESCE(exp_date, @exp), import_price = COALESCE(@unitCost, import_price), updated_at = NOW()
                  WHERE id = @id AND tenant_id = @tenantId",
                new { qty, whId = wh.Id, exp = expiry?.ToDateTime(TimeOnly.MinValue), unitCost, id = stockId, tenantId }, tx);
        }
        else
        {
            stockId = Guid.NewGuid().ToString();
            after = qty;
            await conn.ExecuteAsync(
                @"INSERT INTO diab_his_pha_stock (id, tenant_id, branch_id, warehouse_id, drug_id, lot_number, exp_date, quantity, import_price, created_at, updated_at)
                  VALUES (@id, @tenantId, @branchId, @whId, @drugId, @lot, @exp, @qty, @unitCost, NOW(), NOW())",
                new { id = stockId, tenantId, branchId = wh.BranchId, whId = wh.Id, drugId, lot,
                      exp = expiry?.ToDateTime(TimeOnly.MinValue), qty, unitCost = unitCost ?? 0 }, tx);
        }
        await InsertMovementAsync(conn, tx, tenantId, wh, stockId, movementType, qty, unitCost, refType, refId, reason);
        return after;
    }

    /// <summary>Giam ton lo trong kho (duyet chuyen kho, dieu chinh -). Chan ton am; chanExpired = chan lo qua han.</summary>
    public static async Task<decimal> DecreaseAsync(IDbConnection conn, IDbTransaction tx, int tenantId, WarehouseInfo wh,
        string drugId, string? lotNo, decimal qty, string movementType, string refType, string refId,
        bool blockExpired, string? reason = null)
    {
        if (qty <= 0) return 0;
        var lot = string.IsNullOrWhiteSpace(lotNo) ? "" : lotNo.Trim();
        var row = await conn.QueryFirstOrDefaultAsync<dynamic>(
            $@"SELECT s.id, s.quantity, s.exp_date, s.import_price FROM diab_his_pha_stock s
               WHERE s.tenant_id = @tenantId AND s.drug_id = @drugId AND COALESCE(s.lot_number, '') = @lot
                 AND {InWarehouse}
               ORDER BY s.warehouse_id IS NULL, s.created_at LIMIT 1 FOR UPDATE",
            new { tenantId, drugId, lot, whId = wh.Id, whBranchId = wh.BranchId }, tx);
        if (row == null)
            throw new StockLedgerException("INSUFFICIENT_STOCK", $"Không có lô {lot} trong {wh.Code}");
        var current = Convert.ToDecimal(row.quantity);
        if (current < qty)
            throw new StockLedgerException("INSUFFICIENT_STOCK", $"Lô {lot} ở {wh.Code} chỉ còn {current:0.##}, không đủ {qty:0.##}");
        if (blockExpired && row.exp_date is DateTime exp && exp.Date < DateTime.Today)
            throw new StockLedgerException("LOT_EXPIRED", $"Lô {lot} đã quá hạn, không xuất được");
        string stockId = row.id.ToString();
        await conn.ExecuteAsync(
            "UPDATE diab_his_pha_stock SET quantity = quantity - @qty, warehouse_id = @whId, updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId",
            new { qty, whId = wh.Id, id = stockId, tenantId }, tx);
        await InsertMovementAsync(conn, tx, tenantId, wh, stockId, movementType, -qty, (decimal?)row.import_price, refType, refId, reason);
        return current - qty;
    }

    private static async Task InsertMovementAsync(IDbConnection conn, IDbTransaction tx, int tenantId, WarehouseInfo wh, string stockId,
        string movementType, decimal signedQty, decimal? unitCost, string refType, string refId, string? reason)
    {
        // Chong ghi trung: cung chung tu + lo + loai bien dong + chieu (+/-) chi ghi mot lan.
        var dup = await conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(*) FROM diab_his_pha_stock_movements
              WHERE tenant_id = @tenantId AND stock_id = @stockId AND reference_type = @refType AND reference_id = @refId
                AND movement_type = @movementType AND SIGN(quantity) = SIGN(@signedQty)",
            new { tenantId, stockId, refType, refId, movementType, signedQty }, tx);
        if (dup > 0)
            throw new StockLedgerException(ApprovalErrors.AlreadyDecided, "Chứng từ này đã được ghi sổ kho, không ghi lần hai");
        await conn.ExecuteAsync(
            @"INSERT INTO diab_his_pha_stock_movements (tenant_id, branch_id, stock_id, warehouse_id, movement_type, quantity, unit_price, reason, reference_type, reference_id, movement_at, created_at, updated_at)
              VALUES (@tenantId, @branchId, @stockId, @wh, @movementType, @signedQty, @unitCost, @reason, @refType, @refId, NOW(), NOW(), NOW())",
            new { tenantId, branchId = wh.BranchId, stockId, wh = wh.Id.ToString(), movementType, signedQty, unitCost, reason, refType, refId }, tx);
    }
}
