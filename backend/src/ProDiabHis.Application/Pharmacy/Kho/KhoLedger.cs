namespace ProDiabHis.Application.Pharmacy.Kho;

// Quy tac tinh so cai ton kho (K-502 Xuat nhap ton, The kho). Thuan tuy, khong I/O -> unit test duoc.
// Bang diab_his_pha_stock_movements luu quantity khong thong nhat dau:
//   IMPORT / RETURN / TRANSFER_IN: so duong = nhap
//   EXPORT / TRANSFER / TRANSFER_OUT / DISPOSE: so duong = xuat (handler phat thuoc, chuyen kho ghi so duong)
//   ADJUST: co dau (+ tang, - giam)
// Vi vay dau duoc suy ra tu movement_type, khong tin dau cua quantity (tru ADJUST).
public static class KhoLedger
{
    private static readonly HashSet<string> OutTypes = new(StringComparer.OrdinalIgnoreCase)
        { "EXPORT", "TRANSFER", "TRANSFER_OUT", "DISPOSE", "DISPENSE" };

    /// <summary>Bien dong co dau (+ nhap, - xuat) theo loai.</summary>
    public static decimal Signed(string? movementType, decimal quantity)
    {
        var t = movementType?.Trim() ?? "";
        if (t.Equals("ADJUST", StringComparison.OrdinalIgnoreCase)) return quantity;
        return OutTypes.Contains(t) ? -Math.Abs(quantity) : Math.Abs(quantity);
    }

    /// <summary>Bieu thuc SQL tuong duong <see cref="Signed"/> (giu dong bo voi ham C#).</summary>
    public static string SignedSql(string alias) =>
        $"(CASE WHEN {alias}.movement_type = 'ADJUST' THEN {alias}.quantity " +
        $"WHEN {alias}.movement_type IN ('EXPORT','TRANSFER','TRANSFER_OUT','DISPOSE','DISPENSE') THEN -ABS({alias}.quantity) " +
        $"ELSE ABS({alias}.quantity) END)";

    /// <summary>
    /// Xuat nhap ton cua mot lo tu ton hien tai (bang ton) + tong bien dong.
    /// netSinceFrom = tong bien dong co dau tu dau ngay From toi nay; netAfterTo = tu sau ngay To toi nay.
    /// Ton dau = hien tai - netSinceFrom; ton cuoi = hien tai - netAfterTo.
    /// </summary>
    public static XntFigures Compute(decimal currentQty, decimal netSinceFrom, decimal netAfterTo, decimal inQty, decimal outQty)
        => new(currentQty - netSinceFrom, inQty, outQty, currentQty - netAfterTo);

    /// <summary>Tinh tu danh sach bien dong (dung cho test va the kho).</summary>
    public static XntFigures ComputeFromMovements(decimal currentQty, IEnumerable<LedgerMovement> movements, DateTime fromInclusive, DateTime toExclusive)
    {
        decimal sinceFrom = 0, afterTo = 0, inQ = 0, outQ = 0;
        foreach (var m in movements)
        {
            var s = Signed(m.Type, m.Quantity);
            if (m.At >= fromInclusive) sinceFrom += s;
            if (m.At >= toExclusive) afterTo += s;
            if (m.At >= fromInclusive && m.At < toExclusive)
            {
                if (s > 0) inQ += s; else outQ += -s;
            }
        }
        return Compute(currentQty, sinceFrom, afterTo, inQ, outQ);
    }

    /// <summary>The kho: dong ton dau + tung bien dong trong khoang kem so du luy ke.</summary>
    public static IReadOnlyList<CardLine> BuildCard(decimal opening, IEnumerable<LedgerMovement> movementsInRange)
    {
        var balance = opening;
        var lines = new List<CardLine>();
        foreach (var m in movementsInRange.OrderBy(x => x.At))
        {
            var s = Signed(m.Type, m.Quantity);
            balance += s;
            lines.Add(new CardLine(m, s > 0 ? s : 0, s < 0 ? -s : 0, balance));
        }
        return lines;
    }

    /// <summary>Hien thi ton theo quy cach: 99 vien, quy cach Hop 30 vien -> "3 hộp 9 viên".</summary>
    public static string FormatPack(decimal qty, int packFactor, string? packUnit, string? unit)
    {
        var u = (unit ?? "").Trim().ToLowerInvariant();
        var sign = qty < 0 ? "-" : "";
        var abs = Math.Abs(qty);
        if (packFactor <= 1 || string.IsNullOrWhiteSpace(packUnit))
            return $"{sign}{Num(abs)} {u}".TrimEnd();
        var pu = packUnit.Trim().ToLowerInvariant();
        var packs = Math.Floor(abs / packFactor);
        var rest = abs - packs * packFactor;
        if (packs == 0) return $"{sign}{Num(rest)} {u}".TrimEnd();
        return rest == 0 ? $"{sign}{Num(packs)} {pu}" : $"{sign}{Num(packs)} {pu} {Num(rest)} {u}".TrimEnd();
    }

    /// <summary>Tinh trang lo: QUA_HAN, HET_HANG, SAP_HET_HAN (&lt;= 60 ngay), TON_THAP, CO_HANG.</summary>
    public static string Status(decimal qty, int daysToExpiry, bool lowStock, int nearDays = 60)
    {
        if (daysToExpiry < 0) return "QUA_HAN";
        if (qty <= 0) return "HET_HANG";
        if (daysToExpiry <= nearDays) return "SAP_HET_HAN";
        return lowStock ? "TON_THAP" : "CO_HANG";
    }

    private static string Num(decimal d) => d == Math.Floor(d) ? ((long)d).ToString() : d.ToString("0.###");
}

public record LedgerMovement(DateTime At, string Type, decimal Quantity, string? RefType = null, string? RefId = null, string? Note = null, string? Lot = null);
public record XntFigures(decimal Opening, decimal In, decimal Out, decimal Closing);
public record CardLine(LedgerMovement Movement, decimal In, decimal Out, decimal Balance);
