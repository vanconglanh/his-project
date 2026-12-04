namespace ProDiabHis.Application.Billing;

/// <summary>Nhom tren hoa don theo Figma 07.1 (K-404).</summary>
public static class InvoiceGroups
{
    public const string ExamFee = "PHI_KHAM";
    public const string Orders = "CHI_DINH";
    public const string Drug = "THUOC";
    public const string Tpcn = "TPCN";

    public static readonly IReadOnlyList<string> Order = [ExamFee, Orders, Drug, Tpcn];

    public static string Label(string group) => group switch
    {
        ExamFee => "Phí khám",
        Orders => "Chỉ định",
        Drug => "Thuốc",
        Tpcn => "TPCN",
        _ => group
    };

    /// <summary>Hang ke don: TPCN vao nhom TPCN, con lai (thuoc, vat tu, go tay) vao nhom Thuoc.</summary>
    public static string ForItemType(string? itemType) => itemType == "TPCN" ? Tpcn : Drug;

    /// <summary>Dong hoa don sinh tu luot kham: SERVICE = Phi kham, LAB/RAD (va dich vu khac) = Chi dinh.</summary>
    public static string ForBillingItemType(string? billingItemType) => billingItemType switch
    {
        "SERVICE" or "EXAM" => ExamFee,
        "DRUG" => Drug,
        "TPCN" => Tpcn,
        _ => Orders
    };
}

public record InvoiceLine(string Id, string Group, string Name, decimal Quantity, decimal UnitPrice,
    bool Charged, string? NoChargeReason = null, string? StockLabel = null, decimal? Total = null)
{
    /// <summary>Thanh tien: Total (neu co, vd dong dich vu da tru dinh muc goi) hoac SL x don gia.</summary>
    public decimal Amount => Total ?? Math.Round(Quantity * UnitPrice, 0, MidpointRounding.AwayFromZero);
}

public record InvoiceGroupTotal(string Group, string Label, decimal ChargedTotal, int ChargedCount, int NoChargeCount);

public record InvoiceTotals(IReadOnlyList<InvoiceGroupTotal> Groups, decimal GrandTotal, decimal NoChargeTotal);

/// <summary>
/// K-404/K-405 (thuan tuy, unit test duoc): tong hoa don chi tinh dong DANG THU.
/// Dong Khong thu bat buoc co ly do; khong tru kho, khong vao hang cho phat.
/// </summary>
public static class InvoiceChargeRules
{
    public static InvoiceTotals Compute(IEnumerable<InvoiceLine> lines)
    {
        var list = lines.ToList();
        var groups = InvoiceGroups.Order
            .Concat(list.Select(l => l.Group).Where(g => !InvoiceGroups.Order.Contains(g)).Distinct())
            .Select(g =>
            {
                var gl = list.Where(l => l.Group == g).ToList();
                return new InvoiceGroupTotal(g, InvoiceGroups.Label(g),
                    gl.Where(l => l.Charged).Sum(l => l.Amount),
                    gl.Count(l => l.Charged), gl.Count(l => !l.Charged));
            })
            .Where(g => g.ChargedCount + g.NoChargeCount > 0)
            .ToList();
        return new InvoiceTotals(groups,
            list.Where(l => l.Charged).Sum(l => l.Amount),
            list.Where(l => !l.Charged).Sum(l => l.Amount));
    }

    /// <summary>Kiem tra yeu cau doi Khong thu. Tra ve thong bao loi (tieng Viet) hoac null.</summary>
    public static string? ValidateNoCharge(bool charge, string? reason) =>
        !charge && string.IsNullOrWhiteSpace(reason) ? "Vui lòng nhập lý do Không thu." : null;

    /// <summary>Muc dinh khi lap hoa don: Het hang / Ngoai kho mac dinh Khong thu.</summary>
    public static bool DefaultCharged(string? stockLabel) =>
        !(stockLabel is Pharmacy.Dispensing.StockLabels.Out or Pharmacy.Dispensing.StockLabels.OffCatalog);
}
