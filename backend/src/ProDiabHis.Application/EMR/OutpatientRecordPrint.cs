using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace ProDiabHis.Application.EMR;

/// <summary>
/// Ban in Benh an ngoai tru DiaB (MS 15/BV-01) - dot 1. Du lieu da duoc chuan hoa san de in
/// (gio Viet Nam, chuoi da format), exporter chi lo bo cuc.
/// </summary>
public interface IOutpatientRecordPdfExporter
{
    Task<byte[]> ExportAsync(OutpatientRecordPdfContext context, CancellationToken ct = default);
}

public record OutpatientPrintHeader(
    string Line1,
    string Line2,
    string Line3,
    string? Address,
    string? LogoUrl);

public record OutpatientIcdLine(string Name, string? IcdCode);

public record OutpatientRecordPdfContext(
    OutpatientPrintHeader Header,
    string PatientCode,
    string PatientName,
    string Gender,                 // MALE | FEMALE (da validate)
    DateOnly DateOfBirth,
    DateOnly PrintDate,            // ngay tham chieu tinh tuoi (gio VN)
    string? Ethnicity,
    string? Nationality,
    string? Occupation,
    string Phone,
    string? Email,
    string? Address,
    string? RelativeName,
    string? RelativePhone,
    DateTime ArrivedAtLocal,
    bool ReferredByMedical,
    string? ReferralDiagnosis,
    string? ReasonForVisit,
    // III. Hoi benh
    string? MedicalHistory,
    string? PersonalHistory,
    string? FamilyHistory,
    // IV. Kham benh
    string? GeneralExam,
    string? OrganExam,
    string? ClsSummary,
    string? InitialDiagnosis,
    string? Treatment,
    OutpatientIcdLine? PrimaryDiagnosis,
    IReadOnlyList<OutpatientIcdLine> SecondaryDiagnoses,
    DateOnly? TreatmentFrom,
    DateOnly? TreatmentTo,
    EmrVitalsDto? Vitals,
    DateTime? SignedAtLocal,
    string? DoctorTitleName,
    // Tong ket
    string? DischargeCondition,
    string? FollowUpPlan,
    bool DobYearOnly = false,
    string? SummaryCourse = null,
    string? SummaryCls = null,
    string? SummaryTreatment = null,
    IReadOnlyList<string?>? SheetCounts = null,
    string? SheetOtherName = null,
    // Ban xem truoc khi chua ky: dong dau chim, khong co gia tri
    bool Preview = false);

/// <summary>Mot dong thuoc de ghi vao muc "Da xu tri".</summary>
public sealed class PrescribedDrugLine
{
    public string? DrugName { get; set; }
    public string? Strength { get; set; }
    public string? Unit { get; set; }
    public decimal Quantity { get; set; }
    public string? Dosage { get; set; }
    public string? Frequency { get; set; }
    public decimal? MorningDose { get; set; }
    public decimal? NoonDose { get; set; }
    public decimal? AfternoonDose { get; set; }
    public decimal? EveningDose { get; set; }
    public string? CachDung { get; set; }
    public string? Note { get; set; }
}

/// <summary>Ham thuan (khong I/O) dung cho ban in BV-01 — co unit test.</summary>
public static class OutpatientPrintRules
{
    public const string MissingFieldsCode = "PRINT_REQUIRED_FIELDS_MISSING";
    public const string Line1 = "Trung tâm điều trị tích hợp cân nặng và bệnh mạn tính";
    public const string Line3 = "Công ty TNHH Công nghệ Y tế DIA-B";
    public const string FooterContact = "lienhe@diab.com.vn · 0931 888 832 · diab.com.vn";

    private static readonly TimeZoneInfo VnTz = ResolveVnTz();

    private static TimeZoneInfo ResolveVnTz()
    {
        foreach (var id in new[] { "Asia/Ho_Chi_Minh", "SE Asia Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { /* thu id khac */ }
        }
        return TimeZoneInfo.CreateCustomTimeZone("VN", TimeSpan.FromHours(7), "VN", "VN");
    }

    /// <summary>Doi gio UTC (luu DB) sang gio Viet Nam.</summary>
    public static DateTime ToVietnamTime(DateTime utc)
    {
        var u = utc.Kind == DateTimeKind.Utc ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(u, VnTz);
    }

    /// <summary>Danh sach ten truong bat buoc dang thieu (rong = du dieu kien in).</summary>
    public static List<string> MissingRequiredFields(string? fullName, DateOnly? dob, string? phone, string? gender)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(fullName)) missing.Add("Họ và tên");
        if (dob is null) missing.Add("Ngày sinh");
        if (string.IsNullOrWhiteSpace(phone)) missing.Add("Số điện thoại");
        var g = gender?.Trim().ToUpperInvariant();
        if (g != "MALE" && g != "FEMALE") missing.Add("Giới tính (chọn Nam hoặc Nữ)");
        return missing;
    }

    /// <summary>Ma ICD in 4 o: bo dau cham, toi da 4 ky tu. E11.9 -> E119.</summary>
    public static string IcdBoxes(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "";
        var c = code.Replace(".", "").Replace(" ", "").ToUpperInvariant();
        return c.Length > 4 ? c[..4] : c;
    }

    /// <summary>HTML -> text giu xuong dong (&lt;br&gt;, &lt;/p&gt;, &lt;/li&gt;, &lt;/div&gt;).</summary>
    public static string HtmlToText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var s = html.Replace("\r\n", "\n");
        s = Regex.Replace(s, @"<\s*br\s*/?\s*>", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<\s*li[^>]*>", "• ", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"</\s*(p|div|li|h[1-6]|tr|ul|ol|blockquote)\s*>", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<[^>]+>", "");
        s = WebUtility.HtmlDecode(s).Replace(' ', ' ');
        var lines = s.Split('\n').Select(l => Regex.Replace(l, @"[ \t]+", " ").Trim());
        s = string.Join("\n", lines);
        s = Regex.Replace(s, @"\n{3,}", "\n\n");
        return s.Trim();
    }

    /// <summary>So thap phan dau phay: 36.8 -> "36,8"; 62.00 -> "62".</summary>
    public static string Num(decimal? v, int decimals = 1)
    {
        if (v is null) return "";
        var r = Math.Round(v.Value, decimals);
        return r.ToString(r == Math.Truncate(r) ? "0" : "0." + new string('#', decimals), CultureInfo.GetCultureInfo("vi-VN"));
    }

    public static decimal? Bmi(decimal? weightKg, decimal? heightCm)
    {
        if (weightKg is not > 0 || heightCm is not > 0) return null;
        var m = heightCm.Value / 100m;
        return Math.Round(weightKg.Value / (m * m), 1);
    }

    /// <summary>extra.referral_group cua nguon khach = Y_TE -> tick "Y te"; con lai "Tu den".</summary>
    public static bool IsMedicalReferral(string? extraJson)
    {
        if (string.IsNullOrWhiteSpace(extraJson)) return false;
        try
        {
            using var d = System.Text.Json.JsonDocument.Parse(extraJson);
            return d.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                && d.RootElement.TryGetProperty("referral_group", out var g) && g.ValueKind == System.Text.Json.JsonValueKind.String
                && g.GetString() == "Y_TE";
        }
        catch (System.Text.Json.JsonException) { return false; }
    }

    /// <summary>Dia chi mot dong: giu nguyen o nhap, chi noi them don vi hanh chinh chua co trong o nhap (tranh lap tinh/thanh).</summary>
    public static string? AddressLine(string? street, IEnumerable<string> units)
    {
        var line = street?.Trim() ?? "";
        foreach (var u in units.Where(u => !string.IsNullOrWhiteSpace(u)))
            if (line.IndexOf(u, StringComparison.OrdinalIgnoreCase) < 0)
                line = line.Length == 0 ? u : $"{line}, {u}";
        return line.Length == 0 ? null : line;
    }

    public static string? Relationship(string? code) => string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant() switch
    {
        "CHA" or "FATHER" => "cha", "ME" or "MOTHER" => "mẹ", "SPOUSE" or "VO_CHONG" => "vợ/chồng",
        "CON" or "CHILD" => "con", "ANH_CHI_EM" or "SIBLING" => "anh/chị/em", "OTHER" or "KHAC" => null,
        _ => code.Trim()
    };

    /// <summary>Ma ICD dau tien trong ngoac cua chan doan phu dang text: "Tăng huyết áp (I10)" -> I10.</summary>
    public static string? FirstIcdInText(string? text)
    {
        var m = Regex.Match(text ?? "", @"\(([A-Za-z]\d{2}(?:\.?\d{1,2})?)\)");
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>Dong trong bang Ho so, phim, anh ung voi loai chan doan hinh anh.</summary>
    public static string SheetKey(string? modality) => (modality ?? "").Trim().ToUpperInvariant() switch
    {
        "XRAY" => "so_to_xquang", "CT" => "so_to_ct", "US" => "so_to_sieu_am", _ => "so_to_khac"
    };

    /// <summary>Moi dong deu co ma ICD o cuoi (chon tu danh muc) thi tach tung dong; chu go tay cu giu nguyen mot khoi.</summary>
    public static IReadOnlyList<string> DiagnosisLines(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length > 0 && lines.All(l => l.EndsWith(')') && FirstIcdInText(l) is not null) ? lines : new[] { text };
    }

    /// <summary>O kham rieng cua mau Beo phi (SUNS), theo thu tu tren form.</summary>
    private static readonly (string Key, string Label)[] OrganFields =
    {
        ("kham_dau_mat_co", "Đầu - Mặt - Cổ"), ("kham_tuan_hoan", "Tuần hoàn"), ("kham_ho_hap", "Hô hấp"),
        ("kham_tieu_hoa", "Tiêu hóa"), ("kham_than_tiet_nieu", "Thận - Tiết niệu - Sinh dục"),
        ("kham_than_kinh", "Thần kinh"), ("kham_co_xuong_khop", "Cơ - Xương - Khớp"),
        ("kham_noi_tiet", "Nội tiết, dinh dưỡng & khác")
    };

    /// <summary>IV.2 Cac bo phan: o gop (neu co) roi toi tung o rieng, moi o mot dong "Nhan: noi dung".</summary>
    public static string? OrganExam(string? combined, Func<string, string?> value)
    {
        var lines = OrganFields
            .Select(f => (f.Label, Text: value(f.Key)?.Trim()))
            .Where(x => !string.IsNullOrEmpty(x.Text))
            .Select(x => $"{x.Label}: {x.Text}")
            .ToList();
        if (!string.IsNullOrWhiteSpace(combined)) lines.Insert(0, combined.Trim());
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    /// <summary>
    /// Muc 5 "Da xu tri": moi thuoc mot dong "ten ham luong × tong lieu don vi/ngay, cach dung".
    /// Cung quy tac voi frontend/lib/utils/prescribed-treatment.ts.
    /// </summary>
    public static string? PrescribedTreatment(IEnumerable<PrescribedDrugLine> drugs)
    {
        var lines = drugs.Select(d =>
        {
            var name = (d.DrugName ?? "").Trim();
            var strength = (d.Strength ?? "").Trim();
            // Ten thuoc thuong da kem ham luong -> khong lap lai
            if (strength.Length > 0 && !Numbers(strength).IsSubsetOf(Numbers(name))) name = $"{name} {strength}";
            var unit = (d.Unit ?? "").Trim().ToLowerInvariant();
            var daily = (d.MorningDose ?? 0) + (d.NoonDose ?? 0) + (d.AfternoonDose ?? 0) + (d.EveningDose ?? 0);
            // Don cu khong co lieu theo buoi: giu so luong + lieu dang chu
            var parts = daily > 0
                ? new[] { $"{name} × {Num(daily, 2)} {unit}".TrimEnd() + "/ngày", LowerFirst(d.CachDung), d.Note }
                : new[] { name, d.Quantity > 0 ? $"{Num(d.Quantity, 2)} {unit}".Trim() : "", FreeDose(d.Dosage), d.Frequency, d.CachDung, d.Note };
            return string.Join(", ", parts.Select(p => p?.Trim() ?? "").Where(p => p.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase));
        }).Where(l => l.Length > 0).ToList();
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    /// <summary>Bo chuoi lieu theo buoi toan 0 ("0-0-0-0").</summary>
    private static string? FreeDose(string? dosage) => Regex.IsMatch(dosage ?? "", @"^\s*0(-0)+\s*$") ? null : dosage;

    private static string LowerFirst(string? s)
    {
        var t = (s ?? "").Trim();
        return t.Length == 0 ? "" : char.ToLowerInvariant(t[0]) + t[1..];
    }

    private static HashSet<string> Numbers(string s) =>
        Regex.Matches(s, @"\d+(?:[.,]\d+)?").Select(m => m.Value.Replace(',', '.')).ToHashSet();

    public static int AgeAt(DateOnly dob, DateOnly at)
    {
        var age = at.Year - dob.Year;
        if (at < dob.AddYears(age)) age--;
        return Math.Max(age, 0);
    }

    /// <summary>Cam chot: chuc danh da nam trong ten user, in nguyen van, khong ghep "BS.".</summary>
    public static string? DoctorTitle(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    private static readonly HashSet<string> SkeletonHeadings = new(StringComparer.OrdinalIgnoreCase)
    {
        "Lý do khám", "Bệnh sử", "Tiền sử", "Khám lâm sàng", "Cận lâm sàng", "Chẩn đoán", "Hướng xử trí"
    };

    /// <summary>content_html chi gom tieu de mau rong (chua nhap noi dung) -> coi nhu trong. Co noi dung that -> giu nguyen.</summary>
    public static string DropEmptySkeleton(string text) =>
        text.Split('\n').Select(l => l.Trim().TrimEnd(':')).All(l => l.Length == 0 || SkeletonHeadings.Contains(l)) ? "" : text;

    /// <summary>SDT 10 so co khoang cach: 0901234567 -> "0901 234 567".</summary>
    public static string Phone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return "";
        var d = new string(phone.Where(char.IsDigit).ToArray());
        return d.Length == 10 ? $"{d[..4]} {d[4..7]} {d[7..]}" : phone.Trim();
    }

    public static string Nationality(string? code) => (code ?? "").Trim().ToUpperInvariant() switch
    {
        "" => "",
        "VN" or "VNM" => "Việt Nam",
        var c => c
    };
}
