using System.Globalization;
using System.Reflection;
using System.Text;
using Microsoft.Extensions.Logging;
using ProDiabHis.Application.EMR;
using ProDiabHis.Infrastructure.Reports;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ProDiabHis.Infrastructure.EMR;

/// <summary>
/// Ban in Benh an ngoai tru DiaB (MS 15/BV-01) — dot 1. Bo cuc theo Figma "DiaB | HIS – Prints"
/// (frame 43:786 / 45:862 / 54:939 / 54:1159 / 54:1379). Font Nunito/Roboto/Viga nhung trong DLL.
/// Ban 2 trang: than (I–IV + chu ky) vua 1 trang + Tong ket. Tran -> ban nhieu trang: muc IV sang trang moi.
/// Don vi: pt (1 px Figma = 0,75 pt).
/// </summary>
public class QuestPdfOutpatientRecordExporter : IOutpatientRecordPdfExporter
{
    public const string LogoHttpClient = "print-logo";

    // Token mau
    internal const string Cari = "#01645A";
    internal const string Amber = "#E5B542";
    internal const string Ink = "#111515";
    internal const string Muted = "#5E6566";
    private const string Line = "#DADEDF";
    internal const string Soft = "#F4F7F7";
    private const string Mint = "#E6F2EF";

    internal const string FNunito = "Nunito";
    internal const string FRoboto = "Roboto";
    internal const string FViga = "Viga";

    internal const float SideMargin = 34f;  // 45,35 px
    private const float LineH = 15f;       // 20 px
    private const float BodyFont = 9.5f;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly object FontLock = new();
    private static bool _fontsRegistered;

    private readonly IHttpClientFactory? _http;
    private readonly ILogger<QuestPdfOutpatientRecordExporter>? _logger;

    public QuestPdfOutpatientRecordExporter(IHttpClientFactory? http = null, ILogger<QuestPdfOutpatientRecordExporter>? logger = null)
    {
        _http = http;
        _logger = logger;
        QuestPDF.Settings.License = LicenseType.Community;
        EnsureFonts();
    }

    internal static readonly string? Watermark = LoadWatermark();

    private static string? LoadWatermark()
    {
        var asm = typeof(QuestPdfOutpatientRecordExporter).Assembly;
        var name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("bv01-watermark.svg", StringComparison.Ordinal));
        if (name is null) return null;
        using var s = asm.GetManifestResourceStream(name)!;
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    public static void EnsureFonts()
    {
        if (_fontsRegistered) return;
        lock (FontLock)
        {
            if (_fontsRegistered) return;
            var asm = typeof(QuestPdfOutpatientRecordExporter).Assembly;
            foreach (var name in asm.GetManifestResourceNames().Where(n => n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)))
            {
                using var s = asm.GetManifestResourceStream(name);
                if (s is not null) FontManager.RegisterFont(s);
            }
            _fontsRegistered = true;
        }
    }

    public async Task<byte[]> ExportAsync(OutpatientRecordPdfContext ctx, CancellationToken ct = default)
    {
        var logo = await LoadLogoAsync(_http, _logger, ctx.Header.LogoUrl, ct);

        // Luot 1: ban 2 trang. Neu than trang tran (>1 trang than) -> ban nhieu trang.
        var pdf = Build(ctx, logo, multiPage: false, 0).GeneratePdf();
        if (BodyPages(ctx, logo, false) <= 1) return pdf;
        // Than khong gioi han 3 trang: tran tiep thi tu them trang 4, 5...
        var bodyPages = BodyPages(ctx, logo, true);
        return Build(ctx, logo, multiPage: true, bodyPages).GeneratePdf();
    }

    /// <summary>So trang than (I–IV + chu ky), khong tinh trang Tong ket.</summary>
    private static int BodyPages(OutpatientRecordPdfContext ctx, byte[]? logo, bool multiPage)
    {
        var pdf = Document.Create(d => BodySection(d, ctx, logo, multiPage, 0)).GeneratePdf();
        using var doc = UglyToad.PdfPig.PdfDocument.Open(pdf);
        return doc.NumberOfPages;
    }

    // ───────────────────────── Logo ─────────────────────────
    internal static async Task<byte[]?> LoadLogoAsync(IHttpClientFactory? http, ILogger? logger, string? url, CancellationToken ct)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(url)) return ReportPdfCommon.DefaultLogo;
            url = url.Trim();
            if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                var comma = url.IndexOf(',');
                return comma > 0 ? Convert.FromBase64String(url[(comma + 1)..]) : ReportPdfCommon.DefaultLogo;
            }
            if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (http is null) return ReportPdfCommon.DefaultLogo;
                var client = http.CreateClient(LogoHttpClient);
                var bytes = await client.GetByteArrayAsync(url, ct);
                return bytes.Length > 0 ? bytes : ReportPdfCommon.DefaultLogo;
            }
            var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "wwwroot")) + Path.DirectorySeparatorChar;
            var local = Path.GetFullPath(Path.Combine(root, url.TrimStart('/')));
            if (!local.StartsWith(root, StringComparison.Ordinal)) return ReportPdfCommon.DefaultLogo;
            return File.Exists(local) ? await File.ReadAllBytesAsync(local, ct) : ReportPdfCommon.DefaultLogo;
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Khong tai duoc logo ban in, dung logo mac dinh");
            return ReportPdfCommon.DefaultLogo;
        }
    }

    private static bool IsSvg(byte[] b)
    {
        var head = Encoding.UTF8.GetString(b, 0, Math.Min(b.Length, 256)).TrimStart('﻿', ' ', '\r', '\n', '\t');
        return head.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) || head.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase);
    }

    // ───────────────────────── Document ─────────────────────────
    private static IDocument Build(OutpatientRecordPdfContext ctx, byte[]? logo, bool multiPage, int bodyPages)
    {
        return Document.Create(doc =>
        {
            BodySection(doc, ctx, logo, multiPage, bodyPages);
            doc.Page(page =>
            {
                ConfigurePage(page, ctx, logo, "TỔNG KẾT BỆNH ÁN", 0);
                page.Content().PaddingHorizontal(SideMargin).PaddingTop(10).Column(col => col.Item().Element(c => SummaryPage(c, ctx)));
            });
        });
    }

    private static void BodySection(IDocumentContainer doc, OutpatientRecordPdfContext ctx, byte[]? logo, bool multiPage, int bodyPages)
    {
            doc.Page(page =>
            {
                ConfigurePage(page, ctx, logo, "BỆNH ÁN NGOẠI TRÚ", multiPage ? Math.Max(bodyPages, 1) : 0);
                page.Content().PaddingHorizontal(SideMargin).PaddingTop(8).Column(col =>
                {
                    col.Item().Element(c => SectionAdmin(c, ctx));
                    col.Item().PaddingTop(6).Element(c => SectionHeader(c, "II. Lý do đến khám"));
                    col.Item().PaddingTop(3).Element(c => Para(c, ctx.ReasonForVisit));
                    col.Item().PaddingTop(6).Element(c => SectionHistory(c, ctx));
                    if (multiPage) col.Item().PageBreak();
                    col.Item().PaddingTop(6).Element(c => SectionExam(c, ctx));
                });
            });
    }

    private static void ConfigurePage(PageDescriptor page, OutpatientRecordPdfContext ctx, byte[]? logo, string title, int continueUntil)
    {
        page.Size(PageSizes.A4);
        page.Margin(0);
        page.PageColor(Colors.White);
        page.DefaultTextStyle(x => x.FontFamily(FRoboto).FontSize(BodyFont).FontColor(Ink));
        // Hinh mo logo 3 nguoi, do trong 15%, goc phai duoi, nam SAU noi dung
        if (Watermark is not null)
            page.Background().AlignBottom().AlignRight().PaddingRight(17).PaddingBottom(76)
                .Width(120).Height(172).Svg(Watermark).FitArea();
        if (ctx.Preview)
            page.Foreground().AlignMiddle().AlignCenter().Text("BẢN XEM TRƯỚC\nCHƯA KÝ SỐ – KHÔNG CÓ GIÁ TRỊ")
                .AlignCenter().Bold().FontSize(30).FontColor("#40AF0000");
        page.Header().Element(c => Header(c, ctx.Header, logo, title));
        page.Footer().Column(f =>
        {
            // Moi trang than, tru trang than cuoi, ghi "Xem tiep trang sau"
            if (continueUntil > 0)
                f.Item().Height(14).PaddingHorizontal(SideMargin).AlignRight()
                    .ShowIf(x => x.PageNumber < continueUntil)
                    .Text("Xem tiếp trang sau →").Italic().FontSize(8).FontColor(Muted);
            f.Item().Element(c => Footer(c, ctx.PatientCode));
        });
    }

    internal static void Header(IContainer c, OutpatientPrintHeader h, byte[]? logo, string title, float titleSize = 16.5f, string? subtitle = null)
    {
        c.Column(col =>
        {
            col.Item().Height(6.2f).Background(Amber);
            col.Item().Background(Soft).BorderBottom(1.1f).BorderColor(Amber)
                .PaddingHorizontal(SideMargin).PaddingVertical(7).Row(row =>
                {
                    if (logo is { Length: > 0 })
                    {
                        var li = row.ConstantItem(82).Height(40).AlignMiddle().AlignLeft();
                        if (IsSvg(logo)) li.Svg(Encoding.UTF8.GetString(logo)).FitArea();
                        else li.Image(logo).FitArea();
                    }
                    row.RelativeItem().PaddingLeft(8).AlignMiddle().Column(t =>
                    {
                        t.Item().Text(h.Line1.ToUpper(new CultureInfo("vi-VN"))).FontSize(6.4f).FontColor(Muted).SemiBold();
                        t.Item().Text(h.Line2.ToUpper(new CultureInfo("vi-VN"))).FontSize(7.1f).FontColor(Cari).Bold();
                        t.Item().Text(h.Line3.ToUpper(new CultureInfo("vi-VN"))).FontSize(7.1f).FontColor(Cari).Bold();
                        if (!string.IsNullOrWhiteSpace(h.Address))
                            t.Item().PaddingTop(1.5f).Text(h.Address).FontSize(6.75f).FontColor(Muted);
                    });
                    row.AutoItem().AlignMiddle().AlignRight().Column(tc =>
                    {
                        tc.Item().AlignRight().Text(title).FontFamily(FNunito).ExtraBold().FontSize(titleSize).FontColor(Cari);
                        if (!string.IsNullOrWhiteSpace(subtitle))
                            tc.Item().AlignRight().Text(subtitle).FontSize(7).FontColor(Muted);
                    });
                });
        });
    }

    private static void Footer(IContainer c, string patientCode)
    {
        c.Height(17).Background(Cari).PaddingHorizontal(SideMargin).AlignMiddle().Row(row =>
        {
            row.RelativeItem().AlignLeft().Text($"Mã khách hàng: {patientCode}").FontSize(5.8f).FontColor(Colors.White);
            row.RelativeItem(1.4f).AlignCenter().Text(OutpatientPrintRules.FooterContact).FontSize(5.8f).FontColor(Colors.White);
            row.RelativeItem().AlignRight().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(5.8f).FontColor(Colors.White));
                t.Span("Trang ");
                t.CurrentPageNumber();
                t.Span("/");
                t.TotalPages();
            });
        });
    }

    // ───────────────────────── Primitives ─────────────────────────
    private static void SectionHeader(IContainer c, string text)
    {
        c.Background(Mint).Row(r =>
        {
            r.ConstantItem(2.25f).Background(Amber);
            r.RelativeItem().PaddingVertical(3).PaddingHorizontal(6).Text(text.ToUpper(new CultureInfo("vi-VN"))).FontFamily(FNunito).ExtraBold().FontSize(8.5f).FontColor(Cari);
        });
    }

    /// <summary>Khung vien bo goc (QuestPDF 2024.12 chua co CornerRadius) — ve bang SVG. radius: px Figma.</summary>
    internal static void RoundedBox(IContainer c, float radiusPx, Action<IContainer> content)
    {
        var rad = radiusPx * 0.75f;
        c.Layers(l =>
        {
            l.Layer().Svg(size => string.Format(Inv,
                "<svg xmlns='http://www.w3.org/2000/svg' width='{0:0.##}' height='{1:0.##}' viewBox='0 0 {0:0.##} {1:0.##}'><rect x='0.5' y='0.5' width='{2:0.##}' height='{3:0.##}' rx='{4:0.##}' ry='{4:0.##}' fill='none' stroke='{5}' stroke-width='0.9'/></svg>",
                size.Width, size.Height, size.Width - 1, size.Height - 1, rad, Cari));
            content(l.PrimaryLayer());
        });
    }

    /// <summary>Dong ke cham nhat bam theo tung dong chu (nen SVG, cao = so dong that).</summary>
    private static string DottedSvg(Size size)
    {
        var sb = new StringBuilder();
        sb.Append(string.Format(Inv, "<svg xmlns='http://www.w3.org/2000/svg' width='{0:0.##}' height='{1:0.##}' viewBox='0 0 {0:0.##} {1:0.##}'>", size.Width, size.Height));
        for (var y = LineH - 1.5f; y <= size.Height + 0.1f; y += LineH)
            sb.Append(string.Format(Inv, "<line x1='0' y1='{0:0.##}' x2='{1:0.##}' y2='{0:0.##}' stroke='{2}' stroke-width='0.6' stroke-dasharray='1.5,1.5'/>", y, size.Width, Line));
        sb.Append("</svg>");
        return sb.ToString();
    }

    /// <summary>Doan van tu do: giu xuong dong, nen ke cham. Trong -> 1 dong ke cham.</summary>
    private static void Para(IContainer c, string? text, bool bold = false)
    {
        var value = string.IsNullOrWhiteSpace(text) ? " " : text.Replace("\r\n", "\n").Trim();
        c.Layers(l =>
        {
            l.Layer().Svg(size => DottedSvg(size));
            var t = l.PrimaryLayer().Text(value).FontSize(BodyFont).LineHeight(LineH / BodyFont);
            if (bold) t.Medium();
        });
    }

    private static void LabeledPara(IContainer c, string label, string? text, float labelWidth = 124f)
    {
        c.Row(r =>
        {
            r.ConstantItem(labelWidth).Text(label).Bold().FontSize(BodyFont - 1.5f).FontColor(Cari).LineHeight(LineH / (BodyFont - 1.5f));
            r.RelativeItem().Element(x => Para(x, text));
        });
    }

    private static string CheckboxSvg(bool on) => on
        ? $"<svg xmlns='http://www.w3.org/2000/svg' width='8' height='8' viewBox='0 0 8 8'><rect x='0.4' y='0.4' width='7.2' height='7.2' rx='1' fill='{Cari}' stroke='{Cari}' stroke-width='0.8'/><path d='M1.8 4.1 L3.4 5.6 L6.3 2.5' fill='none' stroke='white' stroke-width='1.1'/></svg>"
        : $"<svg xmlns='http://www.w3.org/2000/svg' width='8' height='8' viewBox='0 0 8 8'><rect x='0.4' y='0.4' width='7.2' height='7.2' rx='1' fill='white' stroke='{Muted}' stroke-width='0.8'/></svg>";

    internal static void Check(RowDescriptor r, bool on, string label)
    {
        r.AutoItem().AlignMiddle().Width(8).Height(8).Svg(CheckboxSvg(on));
        r.AutoItem().AlignMiddle().PaddingLeft(3).PaddingRight(10).Text(label).FontSize(8).Medium();
    }

    private static void IcdBoxes(IContainer c, string? code)
    {
        var s = OutpatientPrintRules.IcdBoxes(code);
        c.Height(12).Row(r =>
        {
            r.AutoItem().AlignMiddle().PaddingRight(4).Text("Mã").Bold().FontSize(8).FontColor(Cari);
            for (var i = 0; i < 4; i++)
            {
                var ch = i < s.Length ? s[i].ToString() : "";
                r.ConstantItem(11).Height(12).Border(0.6f).BorderColor(Cari).AlignCenter().AlignMiddle()
                    .Text(ch).FontFamily(FViga).FontSize(8).FontColor(Cari);
            }
        });
    }

    internal static void KeyValue(IContainer c, string label, string? value, float labelWidth = 84f)
    {
        c.Row(r =>
        {
            r.ConstantItem(labelWidth).Text(label).FontSize(7).FontColor(Muted);
            r.RelativeItem().Text(string.IsNullOrWhiteSpace(value) ? "—" : value).FontSize(7.5f).Medium();
        });
    }

    // ───────────────────────── I. Hanh chinh ─────────────────────────
    private static void SectionAdmin(IContainer c, OutpatientRecordPdfContext ctx)
    {
        c.Column(col =>
        {
            col.Item().Element(x => SectionHeader(x, "I. Hành chính"));
            // Figma: corner radius khung hanh chinh = 12 px
            col.Item().PaddingTop(5).Element(o => RoundedBox(o, 12, x => x.Padding(9).Column(box =>
            {
                box.Item().Row(r =>
                {
                    r.RelativeItem().Column(left =>
                    {
                        left.Item().Text(ctx.PatientName.ToUpper(new CultureInfo("vi-VN")))
                            .FontFamily(FNunito).Bold().FontSize(11.5f).FontColor(Cari);
                        left.Item().PaddingTop(2).Row(g =>
                        {
                            g.AutoItem().AlignMiddle().PaddingRight(5).Text("Giới tính").FontSize(7).FontColor(Muted);
                            Check(g, ctx.Gender == "MALE", "1. Nam");
                            Check(g, ctx.Gender == "FEMALE", "2. Nữ");
                        });
                        var meta = string.Join("  ·  ", new[] { ctx.Ethnicity, ctx.Nationality, ctx.Occupation }
                            .Where(x => !string.IsNullOrWhiteSpace(x)));
                        if (meta.Length > 0)
                            left.Item().PaddingTop(2).Text(meta).FontSize(7).FontColor(Muted);
                    });
                    r.ConstantItem(250).Row(rr =>
                    {
                        rr.ConstantItem(84).PaddingTop(3).Text("Ngày sinh").FontSize(7).FontColor(Muted);
                        rr.RelativeItem().Text(t =>
                        {
                            var age = OutpatientPrintRules.AgeAt(ctx.DateOfBirth, ctx.PrintDate);
                            t.Span(ctx.DateOfBirth.ToString(ctx.DobYearOnly ? "yyyy" : "dd/MM/yyyy", Inv)).FontFamily(FViga).FontSize(10).FontColor(Muted);
                            t.Span("  ·  ").FontSize(10).FontColor(Muted);
                            t.Span($"{age} tuổi").FontSize(10).FontColor(Muted);
                        });
                    });
                });
                box.Item().PaddingTop(8).Row(r =>
                {
                    r.RelativeItem().Element(x => KeyValue(x, "Điện thoại", ctx.Phone));
                    r.ConstantItem(250).Element(x => KeyValue(x, "Email", ctx.Email));
                });
                box.Item().PaddingTop(4).Element(x => KeyValue(x, "Địa chỉ", ctx.Address));
            })));

            col.Item().PaddingTop(5).PaddingHorizontal(9).Column(outer =>
            {
                outer.Item().Row(r =>
                {
                    r.RelativeItem().Element(x => KeyValue(x, "Người nhà báo tin", ctx.RelativeName));
                    r.ConstantItem(250).Element(x => KeyValue(x, "SĐT người nhà", ctx.RelativePhone));
                });
                outer.Item().PaddingTop(4).Row(r =>
                {
                    r.RelativeItem().Element(x => KeyValue(x, "Đến khám lúc",
                        $"{ctx.ArrivedAtLocal:HH} giờ {ctx.ArrivedAtLocal:mm} phút · {ctx.ArrivedAtLocal.ToString("dd/MM/yyyy", Inv)}"));
                    r.ConstantItem(250).Row(rr =>
                    {
                        rr.ConstantItem(84).AlignMiddle().Text("Nơi giới thiệu").FontSize(7).FontColor(Muted);
                        Check(rr, ctx.ReferredByMedical, "1. Y tế");
                        Check(rr, !ctx.ReferredByMedical, "2. Tự đến");
                    });
                });
                outer.Item().PaddingTop(4).Element(x => KeyValue(x, "Chẩn đoán nơi giới thiệu", ctx.ReferralDiagnosis));
            });
        });
    }

    // ───────────────────────── III. Hoi benh ─────────────────────────
    private static void SectionHistory(IContainer c, OutpatientRecordPdfContext ctx)
    {
        c.Column(col =>
        {
            col.Item().Element(x => SectionHeader(x, "III. Hỏi bệnh"));
            col.Item().PaddingTop(4).EnsureSpace(45).Element(x => LabeledPara(x, "1. Quá trình bệnh lý:", ctx.MedicalHistory));
            col.Item().PaddingTop(3).Text("2. Tiền sử bệnh:").Bold().FontSize(8).FontColor(Cari);
            col.Item().PaddingTop(2).EnsureSpace(45).Element(x => LabeledPara(x, "+ Bản thân:", ctx.PersonalHistory));
            col.Item().PaddingTop(2).EnsureSpace(45).Element(x => LabeledPara(x, "+ Gia đình:", ctx.FamilyHistory));
        });
    }

    // ───────────────────────── IV. Kham benh ─────────────────────────
    private static void SectionExam(IContainer c, OutpatientRecordPdfContext ctx)
    {
        c.Column(col =>
        {
            col.Item().Element(x => SectionHeader(x, "IV. Khám bệnh"));
            col.Item().PaddingTop(4).EnsureSpace(45).Row(r =>
            {
                r.RelativeItem().Element(x => LabeledPara(x, "1. Toàn thân:", ctx.GeneralExam));
                r.ConstantItem(8);
                r.ConstantItem(111).Element(x => VitalsCard(x, ctx.Vitals));
            });
            col.Item().PaddingTop(3).EnsureSpace(45).Element(x => LabeledPara(x, "2. Các bộ phận:", ctx.OrganExam));
            col.Item().PaddingTop(3).EnsureSpace(45).Element(x => LabeledPara(x, "3. Tóm tắt kết quả cận lâm sàng:", ctx.ClsSummary));
            col.Item().PaddingTop(3).EnsureSpace(45).Element(x => LabeledPara(x, "4. Chẩn đoán ban đầu:", ctx.InitialDiagnosis));
            col.Item().PaddingTop(3).EnsureSpace(45).Element(x => LabeledPara(x, "5. Đã xử trí (thuốc, chăm sóc):", ctx.Treatment));
            col.Item().PaddingTop(3).EnsureSpace(45).Row(r =>
            {
                r.RelativeItem().Element(x => LabeledPara(x, "6. Chẩn đoán khi ra viện:", DischargeText(ctx)));
                r.ConstantItem(8);
                r.AutoItem().Element(x => IcdBoxes(x, ctx.PrimaryDiagnosis?.IcdCode));
            });
            col.Item().PaddingTop(3).EnsureSpace(45).Row(r =>
            {
                r.ConstantItem(124).Text("7. Điều trị ngoại trú từ ngày:").Bold().FontSize(BodyFont - 1.5f).FontColor(Cari).LineHeight(LineH / (BodyFont - 1.5f));
                r.ConstantItem(70).Element(x => Para(x, ctx.TreatmentFrom?.ToString("dd/MM/yyyy", Inv)));
                r.ConstantItem(42).AlignCenter().Text("đến ngày").FontSize(BodyFont).LineHeight(LineH / BodyFont);
                r.ConstantItem(70).Element(x => Para(x, ctx.TreatmentTo?.ToString("dd/MM/yyyy", Inv)));
            });
            col.Item().PaddingTop(12).ShowEntire().Element(x => SignatureBlock(x, ctx));
        });
    }

    private static string? DischargeText(OutpatientRecordPdfContext ctx)
    {
        var parts = new List<string>();
        if (ctx.PrimaryDiagnosis is not null) parts.Add(WithIcd(ctx.PrimaryDiagnosis));
        parts.AddRange(ctx.SecondaryDiagnoses.Select(WithIcd));
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    private static string WithIcd(OutpatientIcdLine d) =>
        string.IsNullOrWhiteSpace(d.IcdCode) ? d.Name : $"{d.Name} ({d.IcdCode})";

    private static void VitalsCard(IContainer c, EmrVitalsDto? v)
    {
        string? bp = v?.BpSystolic is not null && v.BpDiastolic is not null ? $"{v.BpSystolic}/{v.BpDiastolic}" : null;
        var bmi = OutpatientPrintRules.Bmi(v?.WeightKg, v?.HeightCm);
        var rows = new (string Label, string? Value, string Unit, bool VigaUnit)[]
        {
            ("Mạch", v?.HeartRateBpm?.ToString(Inv), "lần/ph", false),
            ("Nhiệt độ", OutpatientPrintRules.Num(v?.TemperatureC), "°C", true),
            ("Huyết áp", bp, "mmHg", true),
            ("Nhịp thở", v?.RespiratoryRate?.ToString(Inv), "lần/ph", false),
            ("Cân nặng", OutpatientPrintRules.Num(v?.WeightKg), "kg", true),
            ("Chiều cao", OutpatientPrintRules.Num(v?.HeightCm), "cm", true),
            ("Vòng eo", OutpatientPrintRules.Num(v?.WaistCm), "cm", true),
            ("BMI", OutpatientPrintRules.Num(bmi), "kg/m²", true),
        };
        RoundedBox(c, 8, b => b.PaddingVertical(5).PaddingHorizontal(7).Column(col =>
        {
            foreach (var (label, value, unit, vigaUnit) in rows)
            {
                col.Item().PaddingVertical(0.4f).Row(r =>
                {
                    r.ConstantItem(39).AlignMiddle().Text(label).Italic().FontSize(6.8f).FontColor(Muted);
                    r.RelativeItem().AlignMiddle().Text(t =>
                    {
                        t.Span(string.IsNullOrEmpty(value) ? "…" : value).FontFamily(FViga).FontSize(9).FontColor(Cari);
                        var u = t.Span(" " + unit).FontSize(6.5f).FontColor(Muted);
                        if (vigaUnit) u.FontFamily(FViga);
                    });
                });
            }
        }));
    }

    private static void SignatureBlock(IContainer c, OutpatientRecordPdfContext ctx)
    {
        c.Row(r =>
        {
            r.RelativeItem().Column(left =>
            {
                left.Item().PaddingTop(12).AlignCenter().Text("Giám đốc phòng khám").Bold().FontSize(8).FontColor(Cari);
                left.Item().AlignCenter().Text("(Ký, ghi rõ họ tên, đóng dấu)").Italic().FontSize(6.5f).FontColor(Muted);
                left.Item().PaddingTop(42).AlignCenter().Text("Họ và tên: ..........................................").FontSize(7.5f);
            });
            r.RelativeItem().Element(x => DoctorSign(x, ctx, "Bác sĩ khám bệnh"));
        });
    }

    private static string SignDate(DateTime? d) => d is { } x
        ? $"Ngày {x.Day} tháng {x.Month} năm {x.Year}"
        : "Ngày ...... tháng ...... năm ..........";

    private static void DoctorSign(IContainer c, OutpatientRecordPdfContext ctx, string title)
    {
        c.Column(col =>
        {
            col.Item().AlignCenter().Text(SignDate(ctx.SignedAtLocal)).Italic().FontSize(7).FontColor(Muted);
            col.Item().AlignCenter().Text(title).Bold().FontSize(8).FontColor(Cari);
            col.Item().AlignCenter().Text("(Ký, ghi rõ họ tên)").Italic().FontSize(6.5f).FontColor(Muted);
            col.Item().PaddingTop(40).AlignCenter().Text(ctx.DoctorTitleName ?? "").Bold().FontSize(8);
        });
    }

    // ───────────────────────── Tong ket ─────────────────────────
    private static void SummaryPage(IContainer c, OutpatientRecordPdfContext ctx)
    {
        var course = ctx.SummaryCourse ?? string.Join("\n", new[] { ctx.MedicalHistory, ctx.GeneralExam is null ? null : "Khám: " + ctx.GeneralExam }
            .Where(x => !string.IsNullOrWhiteSpace(x)));

        RoundedBox(c, 8, b => b.Column(col =>
        {
            col.Item().Padding(10).Column(body =>
            {
                const float lw = 135;
                body.Item().EnsureSpace(45).Element(x => LabeledPara(x, "1. Quá trình bệnh lý và diễn biến lâm sàng:", course, lw));
                body.Item().PaddingTop(8).EnsureSpace(45).Element(x => LabeledPara(x, "2. Tóm tắt kết quả xét nghiệm cận lâm sàng có giá trị chẩn đoán:", ctx.SummaryCls ?? ctx.ClsSummary, lw));
                body.Item().PaddingTop(8).Text("3. Chẩn đoán ra viện:").Bold().FontSize(8).FontColor(Cari);
                body.Item().PaddingTop(3).Row(r =>
                {
                    r.RelativeItem().Element(x => LabeledPara(x, "- Bệnh chính:", ctx.PrimaryDiagnosis?.Name, lw));
                    r.ConstantItem(8);
                    r.AutoItem().Element(x => IcdBoxes(x, ctx.PrimaryDiagnosis?.IcdCode));
                });
                if (ctx.SecondaryDiagnoses.Count == 0)
                {
                    body.Item().PaddingTop(3).Row(r =>
                    {
                        r.RelativeItem().Element(x => LabeledPara(x, "- Bệnh kèm theo (nếu có):", null, lw));
                        r.ConstantItem(8);
                        r.AutoItem().Element(x => IcdBoxes(x, null));
                    });
                }
                for (var i = 0; i < ctx.SecondaryDiagnoses.Count; i++)
                {
                    var d = ctx.SecondaryDiagnoses[i];
                    var label = i == 0 ? "- Bệnh kèm theo (nếu có):" : "";
                    body.Item().PaddingTop(3).Row(r =>
                    {
                        r.RelativeItem().Element(x => LabeledPara(x, label, d.Name, lw));
                        r.ConstantItem(8);
                        r.AutoItem().Element(x => IcdBoxes(x, d.IcdCode ?? OutpatientPrintRules.FirstIcdInText(d.Name)));
                    });
                }
                body.Item().PaddingTop(8).EnsureSpace(45).Element(x => LabeledPara(x, "4. Phương pháp điều trị:", ctx.SummaryTreatment ?? ctx.Treatment, lw));
                body.Item().PaddingTop(8).EnsureSpace(45).Element(x => LabeledPara(x, "5. Tình trạng người bệnh ra viện:", ctx.DischargeCondition, lw));
                body.Item().PaddingTop(8).EnsureSpace(45).Element(x => LabeledPara(x, "6. Hướng điều trị và các chế độ tiếp theo:", ctx.FollowUpPlan, lw));
            });

            col.Item().ShowEntire().BorderTop(0.75f).BorderColor(Cari).Row(r =>
            {
                r.RelativeItem(1.05f).BorderRight(0.75f).BorderColor(Cari).Element(x => RecordsTable(x, ctx));
                r.RelativeItem(1.05f).BorderRight(0.75f).BorderColor(Cari).Padding(8).Column(h =>
                {
                    h.Item().Text("Người giao hồ sơ:").Bold().FontSize(7.5f).FontColor(Cari);
                    h.Item().PaddingTop(26).Text("Họ tên: ..........................................").FontSize(7);
                    h.Item().PaddingTop(10).Text("Người nhận hồ sơ:").Bold().FontSize(7.5f).FontColor(Cari);
                    h.Item().PaddingTop(26).Text("Họ tên: ..........................................").FontSize(7);
                });
                r.RelativeItem().Padding(8).Element(x => DoctorSign(x, ctx, "Bác sĩ điều trị"));
            });
        }));
    }

    private static void RecordsTable(IContainer c, OutpatientRecordPdfContext ctx)
    {
        c.Table(t =>
        {
            t.ColumnsDefinition(cd => { cd.RelativeColumn(3); cd.RelativeColumn(1); });
            t.Cell().ColumnSpan(2).Background(Mint).BorderBottom(0.6f).BorderColor(Cari).PaddingVertical(3)
                .AlignCenter().Text("Hồ sơ, phim, ảnh").Bold().FontSize(7.5f).FontColor(Cari);
            t.Cell().BorderBottom(0.6f).BorderColor(Cari).PaddingVertical(2).PaddingLeft(5).Text("Loại").Bold().FontSize(7);
            t.Cell().BorderBottom(0.6f).BorderLeft(0.6f).BorderColor(Cari).PaddingVertical(2).AlignCenter().Text("Số tờ").Bold().FontSize(7);
            for (var i = 0; i < Bv01Fields.SheetCounts.Length; i++)
            {
                var label = "- " + Bv01Fields.SheetCounts[i].Label;
                if (Bv01Fields.SheetCounts[i].Key == "so_to_khac") label += ": " + (ctx.SheetOtherName ?? "..................");
                var count = ctx.SheetCounts is { } sc && i < sc.Count ? sc[i] ?? "" : "";
                t.Cell().BorderBottom(0.4f).BorderColor(Line).PaddingVertical(2).PaddingLeft(5).Text(label).FontSize(7);
                t.Cell().BorderBottom(0.4f).BorderLeft(0.6f).BorderColor(Line).PaddingVertical(2).AlignCenter().Text(count).FontFamily(FViga).FontSize(7.5f).FontColor(Cari);
            }
        });
    }
}
