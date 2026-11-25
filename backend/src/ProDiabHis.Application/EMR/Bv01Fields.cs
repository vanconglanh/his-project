using System.Globalization;
using System.Text.Json;

namespace ProDiabHis.Application.EMR;

/// <summary>
/// O bo sung cua Benh an ngoai tru BV-01, luu chung structured_values (trung khoa voi mau "Benh an ngoai tru (TT32)")
/// -> di cung version snapshot + payload ky so, khong can bang rieng.
/// </summary>
public static class Bv01Fields
{
    /// <summary>Mau he thong "Benh an ngoai tru (TT32)" - mau DUY NHAT duoc in BV-01.</summary>
    public const string TemplateId = "aaaaaaaa-0004-0000-0000-000000000004";
    public const string TemplateNotPrintable = "EMR_TEMPLATE_NOT_PRINTABLE";

    public const string NotSigned = "EMR_NOT_SIGNED_FOR_PRINT";

    /// <summary>Don thuoc chot luc ky so (chuoi rong = luc ky khong co don da ky).</summary>
    public const string PrescriptionSnapshotKey = "don_thuoc_luc_ky";

    /// <summary>null = chua tung chot; chuoi rong = da chot va khong co don.</summary>
    public static string? PrescriptionSnapshot(string? valuesJson)
    {
        if (string.IsNullOrWhiteSpace(valuesJson)) return null;
        using var doc = JsonDocument.Parse(valuesJson);
        return doc.RootElement.ValueKind == JsonValueKind.Object
            && doc.RootElement.TryGetProperty(PrescriptionSnapshotKey, out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString() : null;
    }

    public static string WithPrescriptionSnapshot(string? valuesJson, string? text)
    {
        var obj = (string.IsNullOrWhiteSpace(valuesJson) ? null : System.Text.Json.Nodes.JsonNode.Parse(valuesJson))
            as System.Text.Json.Nodes.JsonObject ?? new System.Text.Json.Nodes.JsonObject();
        obj[PrescriptionSnapshotKey] = text ?? "";
        return obj.ToJsonString();
    }

    /// <summary>Ngay dieu tri ngoai tru chi admin duoc sua: nguoi khac luu thi giu nguyen gia tri da co.</summary>
    public static string KeepTreatmentDates(string newValuesJson, string? savedValuesJson)
    {
        if (System.Text.Json.Nodes.JsonNode.Parse(newValuesJson) is not System.Text.Json.Nodes.JsonObject obj) return newValuesJson;
        var saved = (string.IsNullOrWhiteSpace(savedValuesJson) ? null : System.Text.Json.Nodes.JsonNode.Parse(savedValuesJson))
            as System.Text.Json.Nodes.JsonObject;
        foreach (var key in new[] { TreatmentFrom, TreatmentTo })
        {
            obj.Remove(key);
            if (saved?[key] is { } v) obj[key] = v.DeepClone();
        }
        return obj.ToJsonString();
    }

    /// <summary>Ma ICD + ten chan doan chinh khi ra vien trong bieu mau (null neu chua chon).</summary>
    public static (string Code, string? Name)? DischargeMain(string? valuesJson)
    {
        if (string.IsNullOrWhiteSpace(valuesJson)) return null;
        using var doc = JsonDocument.Parse(valuesJson);
        return Text(doc.RootElement, DischargeIcd) is { } code ? (code, Text(doc.RootElement, DischargeName)) : null;
    }

    /// <summary>Ghi chu cua chan doan luot kham do benh an ky so ghi sang (ky lai thi duoc thay).</summary>
    public const string DiagnosisSourceNote = "Từ bệnh án ký số";

    /// <summary>
    /// Chan doan cua benh an de ghi sang luot kham: chinh + phu (phu theo ma, bo trung). Benh an cu chua chon chan doan chinh
    /// thi lay ma dau tien cua chan doan ban dau khi luot kham chua co chan doan chinh.
    /// </summary>
    public static ((string Code, string Name)? Main, IReadOnlyList<(string Code, string Name)> Secondary) Diagnoses(
        string? valuesJson, bool encounterHasPrimary)
    {
        if (string.IsNullOrWhiteSpace(valuesJson)) return (null, Array.Empty<(string, string)>());
        using var doc = JsonDocument.Parse(valuesJson);
        var main = DischargeMain(valuesJson) is { } m ? (m.Code.ToUpperInvariant(), m.Name ?? m.Code) : ((string Code, string Name)?)null;
        if (main is null && !encounterHasPrimary)
        {
            var initial = IcdLines(Text(doc.RootElement, "chan_doan_ban_dau"));
            if (initial.Count > 0) main = initial[0];
        }
        var secondary = IcdLines(Text(doc.RootElement, DischargeSecondary))
            .Where(x => !string.Equals(x.Code, main?.Code, StringComparison.OrdinalIgnoreCase)).ToList();
        return (main, secondary);
    }

    /// <summary>Cac dong "Ten benh (MA)"; dong khong co ma o cuoi thi bo qua.</summary>
    private static List<(string Code, string Name)> IcdLines(string? text)
    {
        var result = new List<(string Code, string Name)>();
        foreach (var line in (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var m = System.Text.RegularExpressions.Regex.Match(line, @"^(.*?)\s*\(([A-Za-z]\d{2}[0-9A-Za-z.]{0,6})[+*†]?\)$");
            if (!m.Success) continue;
            var code = m.Groups[2].Value.ToUpperInvariant();
            if (result.All(x => x.Code != code)) result.Add((code, m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : code));
        }
        return result;
    }

    public static bool IsPrintable(string? templateId) =>
        string.Equals(templateId, TemplateId, StringComparison.OrdinalIgnoreCase);

    public const string DischargeIcd = "chan_doan_ra_vien_icd";
    public const string DischargeName = "chan_doan_ra_vien_ten";
    public const string DischargeSecondary = "chan_doan_ra_vien_phu";
    public const string ReferralDiagnosis = "chan_doan_noi_gioi_thieu";
    public const string TreatmentFrom = "dieu_tri_tu_ngay";
    public const string TreatmentTo = "dieu_tri_den_ngay";

    /// <summary>Thu tu dung dong trong bang Ho so, phim, anh.</summary>
    public static readonly (string Key, string Label)[] SheetCounts =
    {
        ("so_to_xquang", "X-quang"), ("so_to_ct", "CT Scanner"), ("so_to_sieu_am", "Siêu âm"),
        ("so_to_xet_nghiem", "Xét nghiệm"), ("so_to_khac", "Khác"), ("so_to_toan_bo", "Toàn bộ hồ sơ"),
    };

    /// <summary>Kiem tra dinh dang; tra ve thong bao loi dau tien hoac null. Ma ICD kiem bang danh muc o handler.</summary>
    public static string? Validate(JsonElement values)
    {
        if (values.ValueKind != JsonValueKind.Object) return null;
        if (!TryDate(values, TreatmentFrom, out var from)) return "Ngày bắt đầu điều trị ngoại trú không hợp lệ";
        if (!TryDate(values, TreatmentTo, out var to)) return "Ngày kết thúc điều trị ngoại trú không hợp lệ";
        if (from is { } f && to is { } t && t < f) return "Ngày kết thúc điều trị ngoại trú phải từ ngày bắt đầu trở đi";
        foreach (var (key, label) in SheetCounts)
        {
            var s = Text(values, key);
            if (s is not null && (!int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n > 9999))
                return $"Số tờ {label} phải là số nguyên từ 0 đến 9999";
        }
        return null;
    }

    public static string? Text(JsonElement values, string key)
    {
        if (values.ValueKind != JsonValueKind.Object || !values.TryGetProperty(key, out var v)) return null;
        var s = v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            JsonValueKind.Null => null,
            _ => v.GetRawText()
        };
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    private static bool TryDate(JsonElement values, string key, out DateOnly? date)
    {
        date = null;
        var s = Text(values, key);
        if (s is null) return true;
        if (!DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return false;
        date = d;
        return true;
    }
}
