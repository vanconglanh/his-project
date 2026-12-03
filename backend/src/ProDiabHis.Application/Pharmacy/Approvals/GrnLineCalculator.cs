namespace ProDiabHis.Application.Pharmacy.Approvals;

/// <summary>Dau vao mot dong GRN (K-204). SL va don gia theo don vi nhap (quy cach hoac DV dung).</summary>
public record GrnLineInput(
    decimal Quantity,
    int PackFactor,
    decimal UnitPrice,
    decimal VatPercent,
    decimal? PoQuantity = null,
    decimal ReceivedBefore = 0,
    string? LotNo = null,
    DateOnly? ExpiryDate = null,
    string? DiffReason = null,
    bool TrackLot = true);

public record GrnLineResult(
    decimal BaseQuantity,
    decimal UnitCostBase,
    decimal Amount,
    decimal VatAmount,
    decimal TotalAmount,
    decimal? Difference);

/// <summary>
/// Quy doi dong GRN: SL thuc nhan (quy cach) x he so = SL theo DV dung; thanh tien = SL x don gia;
/// VAT tinh tren thanh tien; chenh lech = SL thuc nhan - (SL PO - da nhan truoc) (chi khi co PO).
/// </summary>
public static class GrnLineCalculator
{
    public static GrnLineResult Calculate(GrnLineInput i)
    {
        var factor = i.PackFactor <= 0 ? 1 : i.PackFactor;
        var baseQty = Math.Round(i.Quantity * factor, 3);
        var amount = Math.Round(i.Quantity * i.UnitPrice, 2);
        var vat = Math.Round(amount * i.VatPercent / 100m, 2);
        var unitCostBase = Math.Round(i.UnitPrice / factor, 4);
        decimal? diff = i.PoQuantity.HasValue ? i.Quantity - (i.PoQuantity.Value - i.ReceivedBefore) : null;
        return new GrnLineResult(baseQty, unitCostBase, amount, vat, amount + vat, diff);
    }

    /// <summary>Loi chan gui duyet cua mot dong (null = hop le).</summary>
    public static string? ValidateForSubmit(GrnLineInput i)
    {
        if (i.Quantity <= 0) return "Số lượng thực nhận phải lớn hơn 0";
        if (i.UnitPrice < 0) return "Đơn giá không được âm";
        if (i.VatPercent < 0 || i.VatPercent > 100) return "VAT không hợp lệ";
        if (i.TrackLot && string.IsNullOrWhiteSpace(i.LotNo)) return "Thiếu số lô";
        if (i.TrackLot && i.ExpiryDate == null) return "Thiếu hạn dùng";
        var r = Calculate(i);
        if (r.Difference is { } d && d != 0 && string.IsNullOrWhiteSpace(i.DiffReason))
            return "Dòng lệch so với PO phải ghi lý do";
        if (r.BaseQuantity != Math.Round(r.BaseQuantity, 0))
            return "Số lượng quy ra đơn vị dùng phải là số nguyên";
        return null;
    }

    /// <summary>Trang thai PO tu tinh tu tong SL GRN da duyet (K-202): Nhan mot phan / Da nhan du.</summary>
    public static string PoReceiveStatus(IEnumerable<(decimal Ordered, decimal Received)> lines, string currentStatus)
    {
        var list = lines.ToList();
        if (list.Count == 0) return currentStatus;
        var anyReceived = list.Any(l => l.Received > 0);
        if (!anyReceived) return currentStatus;
        return list.All(l => l.Received >= l.Ordered) ? "RECEIVED" : "PARTIAL";
    }
}
