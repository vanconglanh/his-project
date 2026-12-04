using System.Globalization;

namespace ProDiabHis.Application.Pharmacy.Kho;

internal static class KhoSqlUtil
{
    public const string DrugName = "COALESCE(NULLIF(d.name_vi, ''), d.name)";

    public static decimal D(object? v) => v is null or DBNull ? 0m : Convert.ToDecimal(v, CultureInfo.InvariantCulture);
    public static decimal? DN(object? v) => v is null or DBNull ? null : Convert.ToDecimal(v, CultureInfo.InvariantCulture);
    public static int I(object? v, int def = 0) => v is null or DBNull ? def : Convert.ToInt32(v, CultureInfo.InvariantCulture);
    public static int? IN(object? v) => v is null or DBNull ? null : Convert.ToInt32(v, CultureInfo.InvariantCulture);
    public static string? S(object? v) => v is null or DBNull ? null : v.ToString();
    public static DateTime? Dt(object? v) => v switch
    {
        null or DBNull => null,
        DateTime d => d,
        DateOnly d => d.ToDateTime(TimeOnly.MinValue),
        _ => DateTime.TryParse(v.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var x) ? x : null,
    };
    public static DateOnly? Do(object? v) => Dt(v) is DateTime d ? DateOnly.FromDateTime(d) : null;
    public static string? Vn(DateTime? d) => d?.ToString("dd/MM/yyyy");

    public static string ItemTypeLabel(string? t) => (t ?? "THUOC").ToUpperInvariant() switch
    {
        "TPCN" => "TPCN",
        "VATTU" => "Vật tư y tế",
        _ => "Thuốc",
    };

    public static string MovementLabel(string? t) => (t ?? "").ToUpperInvariant() switch
    {
        "IMPORT" => "Nhập kho",
        "EXPORT" or "DISPENSE" => "Xuất kho",
        "RETURN" => "Hoàn trả",
        "ADJUST" => "Điều chỉnh",
        "TRANSFER" or "TRANSFER_OUT" => "Chuyển đi",
        "TRANSFER_IN" => "Chuyển đến",
        "DISPOSE" => "Hủy",
        _ => t ?? "",
    };

    public static string RefLabel(string? refType, string? refId)
    {
        var name = (refType ?? "").ToUpperInvariant() switch
        {
            "PRESCRIPTION" => "Đơn thuốc",
            "PURCHASE_ORDER" or "GRN" => "Phiếu nhập",
            "ADJUSTMENT" => "Phiếu điều chỉnh",
            "TRANSFER" or "STOCK_TRANSFER" => "Phiếu chuyển kho",
            "STOCKTAKE" => "Phiếu kiểm kê",
            "" => "",
            _ => refType!,
        };
        if (string.IsNullOrEmpty(refId)) return name;
        var shortId = refId.Length > 8 ? refId[..8] : refId;
        return string.IsNullOrEmpty(name) ? shortId : $"{name} {shortId}";
    }
}
