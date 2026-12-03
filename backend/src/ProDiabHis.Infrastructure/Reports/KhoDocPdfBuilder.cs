using ProDiabHis.Application.Pharmacy.Kho;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ProDiabHis.Infrastructure.Reports;

/// <summary>In phieu kho (PO, GRN, chuyen kho, kiem ke/dieu chinh) kho A4 voi letterhead chung (ReportPdfCommon).</summary>
public class KhoDocPdfBuilder : IKhoDocPdfBuilder
{
    static KhoDocPdfBuilder() { QuestPDF.Settings.License = LicenseType.Community; }

    public byte[] Build(KhoPrintDocument doc)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                if (doc.Columns.Count > 8) ReportPdfCommon.ConfigureA4LandscapePage(page);
                else ReportPdfCommon.ConfigureA4Page(page);
                page.Content().Column(col =>
                {
                    col.Item().Element(c => ReportPdfCommon.RenderLetterhead(c, doc.Letterhead, null));
                    col.Item().Element(c => ReportPdfCommon.RenderTitle(c, doc.Title));
                    if (!string.IsNullOrWhiteSpace(doc.DocNo))
                        col.Item().AlignCenter().Text($"Số: {doc.DocNo}").FontSize(10).FontColor(ReportPdfCommon.Muted);

                    var meta = doc.Meta.Where(m => !string.IsNullOrWhiteSpace(m.Value)).ToList();
                    col.Item().PaddingTop(10).Table(t =>
                    {
                        t.ColumnsDefinition(cd => { cd.ConstantColumn(110); cd.RelativeColumn(); cd.ConstantColumn(110); cd.RelativeColumn(); });
                        foreach (var m in meta)
                        {
                            t.Cell().PaddingVertical(2).Text(m.Key + ":").FontSize(9).FontColor(ReportPdfCommon.Muted);
                            t.Cell().PaddingVertical(2).Text(m.Value).FontSize(9.5f).SemiBold();
                        }
                        if (meta.Count % 2 == 1) { t.Cell(); t.Cell(); }
                    });

                    col.Item().PaddingTop(10).Table(t =>
                    {
                        t.ColumnsDefinition(cd =>
                        {
                            foreach (var c in doc.Columns)
                                if (c.Key == "stt") cd.ConstantColumn(30);
                                else cd.RelativeColumn(c.Key is "drug_name" or "reason" ? 2.6f : c.Numeric ? 1.1f : 1f);
                        });
                        t.Header(h => { foreach (var c in doc.Columns) h.Cell().Element(x => ReportPdfCommon.HText(x, c.Label)); });
                        var i = 0;
                        foreach (var r in doc.Rows)
                        {
                            i++;
                            foreach (var c in doc.Columns) KhoReportExporter.Cell(t, ReportPdfCommon.BodyCell, i, c, r, false);
                        }
                        if (doc.Totals != null)
                            foreach (var c in doc.Columns) KhoReportExporter.Cell(t, ReportPdfCommon.BodyCell, 0, c, doc.Totals, true);
                    });
                    if (doc.Rows.Count == 0)
                        col.Item().PaddingTop(10).AlignCenter().Text("Phiếu chưa có dòng hàng.").FontColor(ReportPdfCommon.Muted);

                    if (!string.IsNullOrWhiteSpace(doc.Note))
                        col.Item().PaddingTop(8).Text(x => { x.Span("Ghi chú: ").SemiBold().FontSize(9.5f); x.Span(doc.Note).FontSize(9.5f); });

                    col.Item().PaddingTop(14).AlignRight().Text($"Ngày {DateTime.Now:dd} tháng {DateTime.Now:MM} năm {DateTime.Now:yyyy}").Italic().FontSize(9.5f);
                    col.Item().PaddingTop(4).Row(row =>
                    {
                        foreach (var s in doc.Signatures)
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().AlignCenter().Text(s).Bold().FontSize(9.5f);
                                c.Item().AlignCenter().Text("(Ký, ghi rõ họ tên)").Italic().FontSize(8).FontColor(ReportPdfCommon.Muted);
                                c.Item().Height(50);
                            });
                    });
                });
                page.Footer().AlignRight().Text(x =>
                {
                    x.Span($"In lúc {DateTime.Now:dd/MM/yyyy HH:mm} · Trang ").FontSize(8);
                    x.CurrentPageNumber().FontSize(8);
                    x.Span("/").FontSize(8);
                    x.TotalPages().FontSize(8);
                });
            });
        }).GeneratePdf();
    }
}
