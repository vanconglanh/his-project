using System.Globalization;
using Microsoft.Extensions.Logging;
using ProDiabHis.Application.EMR;
using ProDiabHis.Application.Printing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Bv = ProDiabHis.Infrastructure.EMR.QuestPdfOutpatientRecordExporter;

namespace ProDiabHis.Infrastructure.EMR;

/// <summary>
/// Phieu chi dinh CLS (Figma 10:785) va Don thuoc (Figma 11:785), A4 doc. Don vi pt (1 px Figma = 0,75 pt).
/// Dung chung dau trang, font, hinh mo voi ban in Benh an ngoai tru.
/// </summary>
public class QuestPdfDiabPrintBuilder : IDiabPrintPdfBuilder
{
    private const string Amber = Bv.Amber;
    private const string Cari = Bv.Cari;
    private const string Ink = Bv.Ink;
    private const string Muted = Bv.Muted;
    private const string Soft = Bv.Soft;
    private const string OrderFooter = OutpatientPrintRules.FooterContact;
    private const string RxFooter = "Khám lại xin mang theo đơn này · 0931 888 832 · diab.com.vn";
    private static readonly CultureInfo Vi = new("vi-VN");
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly IHttpClientFactory? _http;
    private readonly ILogger<QuestPdfDiabPrintBuilder>? _logger;

    public QuestPdfDiabPrintBuilder(IHttpClientFactory? http = null, ILogger<QuestPdfDiabPrintBuilder>? logger = null)
    {
        _http = http;
        _logger = logger;
        QuestPDF.Settings.License = LicenseType.Community;
        Bv.EnsureFonts();
    }

    // ───────────────────────── Phieu chi dinh ─────────────────────────
    public async Task<byte[]> BuildOrdersAsync(DiabOrderPrint d, CancellationToken ct = default)
    {
        var logo = await Bv.LoadLogoAsync(_http, _logger, d.Header.LogoUrl, ct);
        var issued = DateOnly.FromDateTime(d.IssuedAtLocal);
        var stt = 0;
        var groups = DiabPrintRules.CategoryOrder
            .Select(c => (Title: c, Lines: d.Lines.Where(l => l.Category == c).Select(l => (No: 0, Line: l)).ToList()))
            .Where(g => g.Lines.Count > 0)
            .Select(g => (g.Title, Lines: g.Lines.Select(l => (No: ++stt, l.Line)).ToList()))
            .ToList();

        return Document.Create(doc => doc.Page(page =>
        {
            Page(page, d.Header, d.Patient, logo, "PHIẾU CHỈ ĐỊNH", OrderFooter);
            page.Content().PaddingHorizontal(Bv.SideMargin).PaddingTop(11).Column(col =>
            {
                col.Item().Element(c => PatientBox(c, d.Patient, issued));
                if (d.Diagnosis is { Length: > 0 } dx) col.Item().PaddingTop(7).PaddingHorizontal(10).Element(c => Labeled(c, "Chẩn đoán", dx));
                var first = true;
                foreach (var g in groups)
                {
                    col.Item().PaddingTop(first ? 9 : 6).EnsureSpace(44).Element(c => OrderCard(c, g.Title, g.Lines));
                    first = false;
                }
                // Tong, chu ky va luu y luon cung trang o trang cuoi
                col.Item().PaddingTop(6).ShowEntire().Column(end =>
                {
                    end.Item().PaddingRight(9).AlignRight().Text(t =>
                    {
                        t.Span("Tổng số dịch vụ chỉ định:  ").FontSize(7.5f).FontColor(Muted);
                        t.Span(stt.ToString(Inv)).FontFamily(Bv.FViga).FontSize(8).FontColor(Cari);
                    });
                    end.Item().PaddingTop(9).Row(r =>
                    {
                        r.RelativeItem().PaddingTop(9).Column(left =>
                        {
                            left.Item().AlignCenter().Text("Người bệnh / Người nhà").FontFamily(Bv.FNunito).Bold().FontSize(8.3f).FontColor(Cari);
                            left.Item().AlignCenter().Text("(Ký, ghi rõ họ tên)").Italic().FontSize(6.5f).FontColor(Muted);
                        });
                        r.RelativeItem().Element(c => Sign(c, issued, "Bác sĩ chỉ định", d.DoctorName));
                    });
                    end.Item().PaddingTop(16).Column(n =>
                    {
                        Note(n, "Lưu ý:", " Chỉ định có thể thay đổi theo đánh giá của bác sĩ tại thời điểm thực hiện.");
                        Note(n, null, "Mang theo phiếu này và giấy tờ tùy thân khi đi thực hiện cận lâm sàng.");
                        Note(n, null, "Cần hỗ trợ, vui lòng liên hệ 0931 888 832.");
                    });
                });
            });
        })).GeneratePdf();
    }

    private static void Note(ColumnDescriptor col, string? lead, string text) =>
        col.Item().PaddingBottom(1.5f).Row(r =>
        {
            r.ConstantItem(8).PaddingTop(2.6f).Width(3.6f).Height(3.6f)
                .Svg($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 8 8'><circle cx='4' cy='4' r='4' fill='{Amber}'/></svg>").FitArea();
            r.RelativeItem().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(6.75f));
                if (lead is not null) t.Span(lead).Bold().FontColor(Cari);
                t.Span(text);
            });
        });

    private static void OrderCard(IContainer c, string title, List<(int No, DiabOrderLine Line)> lines) =>
        SoftCard(c, x => x.PaddingHorizontal(9).PaddingVertical(5).Table(t =>
        {
            t.ColumnsDefinition(cd => { cd.ConstantColumn(16); cd.RelativeColumn(); cd.ConstantColumn(34); });
            // Nhom sang trang sau thi lap lai tieu de nhom
            t.Header(h =>
            {
                h.Cell().ColumnSpan(2).PaddingVertical(2).Text(title).FontFamily(Bv.FNunito).ExtraBold().FontSize(8.3f).FontColor(Cari);
                h.Cell().PaddingVertical(2).AlignRight().Text("SL").FontSize(7).FontColor(Muted);
            });
            foreach (var (no, l) in lines)
            {
                t.Cell().ShowEntire().PaddingVertical(2.4f).Text($"{no}.").FontSize(8).FontColor(Muted);
                t.Cell().ShowEntire().PaddingVertical(2.4f).PaddingRight(8).Column(n =>
                {
                    n.Item().Text(l.Name).FontSize(8.3f).Medium();
                    // Dong phu chi khi bac si co nhap (uu tien, can quang, ghi chu)
                    if (l.Remark is { Length: > 0 }) n.Item().PaddingTop(1).Text(l.Remark).Italic().FontSize(7).FontColor(Muted);
                });
                t.Cell().ShowEntire().PaddingVertical(2.4f).AlignRight().Text(l.Quantity.ToString(Inv)).FontFamily(Bv.FViga).FontSize(8.3f);
            }
        }));

    // ───────────────────────── Don thuoc ─────────────────────────
    public async Task<byte[]> BuildPrescriptionAsync(DiabRxPrint d, CancellationToken ct = default)
    {
        var logo = await Bv.LoadLogoAsync(_http, _logger, d.Header.LogoUrl, ct);
        var issued = DateOnly.FromDateTime(d.IssuedAtLocal);
        return Document.Create(doc => doc.Page(page =>
        {
            Page(page, d.Header, d.Patient, logo, "ĐƠN THUỐC", RxFooter, d.PrescriptionNo is { Length: > 0 } no ? $"Số đơn: {no}" : null);
            page.Content().PaddingHorizontal(Bv.SideMargin).PaddingTop(11).Column(col =>
            {
                col.Item().Element(c => PatientBox(c, d.Patient, issued));
                var vitals = new (string Label, string? Value, string Unit, bool VigaUnit)[]
                {
                    ("Huyết áp", d.BloodPressure, "mmHg", true), ("Mạch", d.Pulse, "lần/ph", false),
                    ("Nhiệt độ", d.Temperature, "°C", true), ("Cân nặng", d.Weight, "kg", true),
                }.Where(v => !string.IsNullOrWhiteSpace(v.Value)).ToList();
                if (vitals.Count > 0)
                    col.Item().PaddingTop(7).PaddingHorizontal(10).Row(r =>
                    {
                        foreach (var v in vitals)
                            r.RelativeItem().Text(t =>
                            {
                                t.Span(v.Label + "  ").FontSize(7).FontColor(Muted);
                                t.Span(v.Value!).FontFamily(Bv.FViga).FontSize(8.5f);
                                var u = t.Span("  " + v.Unit).FontSize(7);
                                if (v.VigaUnit) u.FontFamily(Bv.FViga);
                            });
                        for (var i = vitals.Count; i < 4; i++) r.RelativeItem();
                    });
                if (d.Diagnosis is { Length: > 0 } dx) col.Item().PaddingTop(7).PaddingHorizontal(10).Element(c => Labeled(c, "Chẩn đoán", dx));
                col.Item().PaddingTop(5).PaddingBottom(3).PaddingHorizontal(10)
                    .Element(c => Labeled(c, "Dị ứng", string.IsNullOrWhiteSpace(d.Allergy) ? DiabPrintRules.NoAllergy : d.Allergy));
                for (var i = 0; i < d.Lines.Count; i++)
                {
                    var no = i + 1;
                    var line = d.Lines[i];
                    col.Item().PaddingTop(6).ShowEntire().Element(c => DrugCard(c, no, line));
                }
                // Tai kham, loi dan, chu ky luon cung trang o trang cuoi
                col.Item().PaddingTop(10).ShowEntire().Column(end =>
                {
                    if (d.FollowUp is { } f)
                        end.Item().PaddingBottom(7).Text(t =>
                        {
                            t.DefaultTextStyle(s => s.FontSize(8));
                            t.Span("Tái khám: ").Bold().FontColor(Cari);
                            t.Span("sau ");
                            var lead = DiabPrintRules.FollowUpLead(f.Days).Split(' ');
                            t.Span(lead[0]).FontFamily(Bv.FViga);
                            t.Span($" {lead[1]}, ngày ");
                            t.Span(f.Date.ToString("dd / MM / yyyy", Inv)).FontFamily(Bv.FViga);
                            t.Span(" · hoặc khi có bất thường.");
                        });
                    if (!string.IsNullOrWhiteSpace(d.Advice))
                        end.Item().PaddingBottom(4).Element(c => Box(c, 8, "#FFFBEF", Amber, x => x.PaddingHorizontal(9).PaddingVertical(6).Column(a =>
                        {
                            a.Item().Text("LỜI DẶN").FontFamily(Bv.FNunito).ExtraBold().FontSize(7.5f).FontColor(Cari);
                            a.Item().PaddingTop(2).Text(d.Advice!.Replace("\r\n", "\n")).FontSize(8);
                        })));
                    end.Item().PaddingTop(9).Row(r =>
                    {
                        r.RelativeItem();
                        r.RelativeItem().Element(c => Sign(c, issued, "Bác sĩ kê đơn", d.DoctorName));
                    });
                });
            });
        })).GeneratePdf();
    }

    private static void DrugCard(IContainer c, int no, DiabRxLine l) =>
        SoftCard(c, x => x.PaddingHorizontal(10).PaddingVertical(7).Column(col =>
        {
            col.Item().Row(r =>
            {
                r.ConstantItem(17).Text($"{no}.").Bold().FontSize(8.5f).FontColor(Cari);
                r.RelativeItem().Text(t =>
                {
                    t.Span(l.Name.ToUpper(Vi)).Bold().FontSize(8.5f);
                    if (DiabPrintRules.GenericText(l.Generic, l.Strength) is { } g) t.Span($" ({g})").FontSize(8);
                    t.Span($"   x {OutpatientPrintRules.Num(l.Quantity, 2)} {DiabPrintRules.Unit(l.Unit)}".TrimEnd()).FontSize(8).FontColor(Muted);
                });
                if (!l.IsSupply && l.Days is > 0)
                    r.AutoItem().PaddingLeft(8).Text($"{l.Days} ngày").Bold().FontSize(8.3f);
            });
            if (!l.IsSupply)
                col.Item().PaddingTop(5).Row(r =>
                {
                    foreach (var (label, dose) in new[] { ("Sáng", l.Morning), ("Trưa", l.Noon), ("Chiều", l.Afternoon), ("Tối", l.Evening) })
                        r.RelativeItem().Text(t =>
                        {
                            t.Span(label + "   ").FontSize(7).FontColor(Muted);
                            var s = t.Span(DiabPrintRules.DoseText(dose, l.DoseUnit)).FontSize(8);
                            if (dose > 0) s.Bold().FontColor(Cari); else s.FontColor(Muted);
                        });
                });
            if (!string.IsNullOrWhiteSpace(l.Usage))
                col.Item().PaddingTop(5).Text(t =>
                {
                    t.Span("Cách dùng   ").FontSize(7).FontColor(Muted);
                    t.Span(l.Usage).FontSize(8).Medium();
                });
        }));

    // ───────────────────────── Dung chung ─────────────────────────
    private static void Page(PageDescriptor page, OutpatientPrintHeader h, DiabPrintPatient p, byte[]? logo, string title, string contact, string? subtitle = null)
    {
        page.Size(PageSizes.A4);
        page.Margin(0);
        page.PageColor(Colors.White);
        page.DefaultTextStyle(x => x.FontFamily(Bv.FRoboto).FontSize(8.5f).FontColor(Ink));
        if (Bv.Watermark is not null)
            page.Background().AlignBottom().AlignRight().PaddingRight(17).PaddingBottom(76).Width(120).Height(172).Svg(Bv.Watermark).FitArea();
        page.Header().Column(col =>
        {
            col.Item().Element(c => Bv.Header(c, h, logo, title, 22.5f, subtitle));
            // Trang 2 tro di: 1 dong benh nhan rut gon
            col.Item().SkipOnce().PaddingHorizontal(Bv.SideMargin).PaddingTop(7).Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(8));
                t.Span(p.Name.ToUpper(Vi)).FontFamily(Bv.FNunito).Bold().FontColor(Cari);
                if (Dob(p) is { } dob) t.Span($"  ·  {dob}").FontColor(Muted);
                if (p.Code.Length > 0) t.Span($"  ·  {p.Code}").FontColor(Muted);
            });
        });
        page.Footer().PaddingTop(8).Height(17).Background(Cari).PaddingHorizontal(Bv.SideMargin).AlignMiddle().Row(row =>
        {
            row.RelativeItem().AlignLeft().Text(p.Code.Length > 0 ? $"Mã khách hàng: {p.Code}" : "").FontSize(6.75f).FontColor(Colors.White);
            row.RelativeItem(1.6f).AlignCenter().Text(contact).FontSize(6.75f).FontColor(Colors.White);
            row.RelativeItem().AlignRight().ShowIf(x => x.TotalPages > 1).Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(6.75f).FontColor(Colors.White));
                t.Span("Trang ");
                t.CurrentPageNumber();
                t.Span("/");
                t.TotalPages();
            });
        });
    }

    private static string? Dob(DiabPrintPatient p) => p.DateOfBirth?.ToString(p.DobYearOnly ? "yyyy" : "dd/MM/yyyy", Inv);

    private static void PatientBox(IContainer c, DiabPrintPatient p, DateOnly issued) =>
        Bv.RoundedBox(c, 12, x => x.Padding(10).Column(box =>
        {
            box.Item().Row(r =>
            {
                r.RelativeItem().Column(left =>
                {
                    left.Item().Text(p.Name.ToUpper(Vi)).FontFamily(Bv.FNunito).Bold().FontSize(11.5f).FontColor(Cari);
                    if (p.Gender is "MALE" or "FEMALE")
                        left.Item().PaddingTop(2).Row(g =>
                        {
                            g.AutoItem().AlignMiddle().PaddingRight(5).Text("Giới tính").FontSize(7).FontColor(Muted);
                            Bv.Check(g, p.Gender == "MALE", "1. Nam");
                            Bv.Check(g, p.Gender == "FEMALE", "2. Nữ");
                        });
                    var meta = string.Join("  ·  ", new[] { p.Ethnicity, p.Nationality, p.Occupation }.Where(s => !string.IsNullOrWhiteSpace(s)));
                    if (meta.Length > 0) left.Item().PaddingTop(2).Text(meta).FontSize(7).FontColor(Muted);
                });
                if (p.DateOfBirth is { } dob)
                    r.ConstantItem(230).Row(rr =>
                    {
                        rr.ConstantItem(84).PaddingTop(3).Text("Ngày sinh").FontSize(7).FontColor(Muted);
                        rr.RelativeItem().Text(t =>
                        {
                            t.Span(Dob(p)!).FontFamily(Bv.FViga).FontSize(10).FontColor(Muted);
                            t.Span($"  ·  {OutpatientPrintRules.AgeAt(dob, issued)} tuổi").FontSize(10).FontColor(Muted);
                        });
                    });
            });
            var phone = !string.IsNullOrWhiteSpace(p.Phone);
            var email = !string.IsNullOrWhiteSpace(p.Email);
            if (phone || email)
                box.Item().PaddingTop(8).Row(r =>
                {
                    if (phone) r.RelativeItem().Element(e => Bv.KeyValue(e, "Điện thoại", p.Phone));
                    if (email && phone) r.ConstantItem(230).Element(e => Bv.KeyValue(e, "Email", p.Email));
                    else if (email) r.RelativeItem().Element(e => Bv.KeyValue(e, "Email", p.Email));
                });
            if (!string.IsNullOrWhiteSpace(p.Address)) box.Item().PaddingTop(4).Element(e => Bv.KeyValue(e, "Địa chỉ", p.Address));
        }));

    private static void Labeled(IContainer c, string label, string value) =>
        c.Row(r =>
        {
            r.ConstantItem(84).PaddingTop(0.6f).Text(label).FontSize(7).FontColor(Muted);
            r.RelativeItem().Text(value).FontSize(8).Medium();
        });

    private static void Sign(IContainer c, DateOnly date, string title, string? doctor) =>
        c.Column(col =>
        {
            col.Item().AlignCenter().Text($"Ngày {date.Day} tháng {date.Month} năm {date.Year}").Italic().FontSize(7).FontColor(Muted);
            col.Item().PaddingTop(1).AlignCenter().Text(title).FontFamily(Bv.FNunito).Bold().FontSize(8.3f).FontColor(Cari);
            col.Item().AlignCenter().Text("(Ký, ghi rõ họ tên)").Italic().FontSize(6.5f).FontColor(Muted);
            col.Item().PaddingTop(40).AlignCenter().Text(DoctorName(doctor)).FontFamily(Bv.FNunito).Bold().FontSize(8.3f).FontColor(Cari);
        });

    private static string DoctorName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? "" : name.Contains("BS", StringComparison.Ordinal) ? name : $"BS. {name}";

    private static void SoftCard(IContainer c, Action<IContainer> content) => Box(c, 8, Soft, null, content);

    private static void Box(IContainer c, float radiusPx, string fill, string? stroke, Action<IContainer> content) =>
        c.Layers(l =>
        {
            l.Layer().Svg(size => string.Format(Inv,
                "<svg xmlns='http://www.w3.org/2000/svg' width='{0:0.##}' height='{1:0.##}' viewBox='0 0 {0:0.##} {1:0.##}'><rect x='0.5' y='0.5' width='{2:0.##}' height='{3:0.##}' rx='{4:0.##}' fill='{5}' stroke='{6}' stroke-width='0.9'/></svg>",
                size.Width, size.Height, Math.Max(size.Width - 1, 0), Math.Max(size.Height - 1, 0), radiusPx * 0.75f, fill, stroke ?? fill));
            content(l.PrimaryLayer());
        });
}
