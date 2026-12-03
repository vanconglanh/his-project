namespace ProDiabHis.Application.Pharmacy.Prescriptions;

/// <summary>
/// K-403: TPCN chi ke tren toa TPCN rieng, khong lan toa thuoc.
/// Toa TPCN: moi hang trong danh muc phai la TPCN. Toa thuoc: khong chua TPCN.
/// Thuoc go tay ngoai danh muc khong co loai hang -> khong kiem (K-408 van gui DTQG nhu hien tai).
/// </summary>
public static class RxKindRules
{
    public const string Drug = "THUOC";
    public const string Tpcn = "TPCN";

    public static string Normalize(string? kind) => string.Equals(kind, Tpcn, StringComparison.OrdinalIgnoreCase) ? Tpcn : Drug;

    public static string? Validate(string rxKind, IEnumerable<(string Name, string? ItemType)> catalogItems)
    {
        foreach (var (name, itemType) in catalogItems)
        {
            var isTpcn = itemType == Tpcn;
            if (rxKind == Tpcn && !isTpcn)
                return $"\"{name}\" không phải TPCN, không kê trên toa TPCN. Vui lòng kê ở toa thuốc.";
            if (rxKind != Tpcn && isTpcn)
                return $"\"{name}\" là TPCN, vui lòng kê trên toa TPCN riêng.";
        }
        return null;
    }
}
