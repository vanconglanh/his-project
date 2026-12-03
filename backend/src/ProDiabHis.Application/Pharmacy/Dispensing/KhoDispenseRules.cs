namespace ProDiabHis.Application.Pharmacy.Dispensing;

/// <summary>Mot lo ton cua kho chi nhanh dang chon (dong diab_his_pha_stock).</summary>
public record LotOption(string StockId, string BatchNo, DateOnly ExpiryDate, decimal Available, decimal UnitCost);

/// <summary>Lo hien thi o man Phat thuoc: co the bi khoa kem ly do.</summary>
public record LotView(string StockId, string BatchNo, DateOnly ExpiryDate, decimal Available, decimal UnitCost,
    bool Locked, string? LockReason);

public record LotPick(string StockId, string BatchNo, decimal Quantity);

/// <summary>
/// K-406: quy tac chon lo khi phat thuoc (thuan tuy, khong DB -> unit test duoc).
///  - Goi y lo het han som nhat truoc (FEFO), chi lay lo con han va con ton.
///  - Lo qua han (HSD &lt;= hom nay) bi khoa kem ly do; server chan ca khi client co gui len.
/// </summary>
public static class KhoDispenseRules
{
    public const string ExpiredCode = "PHARMACY_BATCH_EXPIRED";

    public static bool IsExpired(DateOnly expiry, DateOnly today) => expiry <= today;

    public static string? LockReason(DateOnly expiry, decimal available, DateOnly today)
    {
        if (IsExpired(expiry, today)) return $"Lô đã quá hạn dùng (HSD {expiry:dd/MM/yyyy}), không được phát.";
        if (available <= 0) return "Lô đã hết tồn.";
        return null;
    }

    public static IReadOnlyList<LotView> Evaluate(IEnumerable<LotOption> lots, DateOnly today) =>
        lots.OrderBy(l => l.ExpiryDate).ThenBy(l => l.BatchNo, StringComparer.Ordinal)
            .Select(l =>
            {
                var reason = LockReason(l.ExpiryDate, l.Available, today);
                return new LotView(l.StockId, l.BatchNo, l.ExpiryDate, l.Available, l.UnitCost, reason != null, reason);
            }).ToList();

    /// <summary>Goi y lo theo HSD som nhat. Tra ve danh sach pick + so luong con thieu (0 neu du).</summary>
    public static (IReadOnlyList<LotPick> Picks, decimal Shortage) Suggest(IEnumerable<LotOption> lots, decimal needed, DateOnly today)
    {
        var picks = new List<LotPick>();
        var remaining = needed;
        foreach (var lot in Evaluate(lots, today).Where(l => !l.Locked))
        {
            if (remaining <= 0) break;
            var take = Math.Min(remaining, lot.Available);
            picks.Add(new LotPick(lot.StockId, lot.BatchNo, take));
            remaining -= take;
        }
        return (picks, Math.Max(remaining, 0));
    }

    /// <summary>Kiem tra 1 lo nguoi dung chon. Tra ve (code, message) neu khong hop le, null neu hop le.</summary>
    public static (string Code, string Message)? ValidatePick(string drugName, string batchNo, DateOnly expiry,
        decimal available, decimal qty, DateOnly today)
    {
        if (qty <= 0)
            return ("VALIDATION_ERROR", $"Số lượng phát lô {batchNo} của \"{drugName}\" phải lớn hơn 0.");
        if (IsExpired(expiry, today))
            return (ExpiredCode, $"Lô {batchNo} của \"{drugName}\" đã quá hạn dùng (HSD {expiry:dd/MM/yyyy}), không được phát.");
        if (available < qty)
            return ("PHARMACY_STOCK_INSUFFICIENT", $"Không đủ tồn kho để phát \"{drugName}\" (lô {batchNo}): còn {available}, cần {qty}.");
        return null;
    }
}

/// <summary>Nhan tinh trang kho cua 1 mat hang khi ke don / tren hoa don (K-401, K-402, K-404).</summary>
public static class StockLabels
{
    public const string InStock = "CO_TRONG_KHO";
    public const string Low = "SAP_HET";
    public const string Out = "HET_HANG";
    public const string Unknown = "CHUA_RO";
    public const string OffCatalog = "NGOAI_KHO";

    /// <param name="onHand">Ton con han cua kho chi nhanh; null = khong lay duoc ton.</param>
    /// <param name="minStock">Ton toi thieu cua mat hang; null thi coi nguong Sap het = 0.</param>
    public static string Classify(bool inCatalog, decimal? onHand, int? minStock)
    {
        if (!inCatalog) return OffCatalog;
        if (onHand is null) return Unknown;
        if (onHand <= 0) return Out;
        if (minStock is > 0 && onHand <= minStock) return Low;
        return InStock;
    }

    /// <summary>Dong Het hang va Ngoai kho mac dinh Khong thu tren hoa don (K-404).</summary>
    public static bool DefaultNoCharge(string label) => label == Out || label == OffCatalog;
}
