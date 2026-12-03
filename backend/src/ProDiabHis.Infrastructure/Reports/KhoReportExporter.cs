using ClosedXML.Excel;
using ProDiabHis.Application.Pharmacy.Kho;
using ProDiabHis.Application.Reports;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ProDiabHis.Infrastructure.Reports;

/// <summary>Xuat Bao cao kho (K-502, HIS-043): Excel bang ClosedXML, PDF bang QuestPDF (A4 ngang).</summary>
public class KhoReportExporter : IKhoReportExporter
{
    static KhoReportExporter() { QuestPDF.Settings.License = LicenseType.Community; }

    public byte[] ToExcel(KhoTable table)
    {
        using var wb = new XLWorkbook();
        var sheetName = table.Title.Replace(",", " ");
        if (sheetName.Length > 31) sheetName = sheetName[..31];
        var ws = wb.Worksheets.Add(sheetName);
        var cols = table.Columns;
        ws.Cell(1, 1).Value = table.Subtitle;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 13;
        for (var i = 0; i < cols.Count; i++)
        {
            var c = ws.Cell(3, i + 1);
            c.Value = cols[i].Label;
            c.Style.Font.Bold = true;
            c.Style.Font.FontColor = XLColor.White;
            c.Style.Fill.BackgroundColor = XLColor.FromHtml("#01645A");
        }
        var row = 4;
        foreach (var r in table.Rows) { WriteRow(ws, row++, cols, r); }
        if (table.Totals != null)
        {
            WriteRow(ws, row, cols, table.Totals);
            ws.Row(row).Style.Font.Bold = true;
        }
        ws.Columns().AdjustToContents(3, row, 8, 60);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void WriteRow(IXLWorksheet ws, int row, IReadOnlyList<KhoColumn> cols, Dictionary<string, object?> r)
    {
        for (var i = 0; i < cols.Count; i++)
        {
            if (!r.TryGetValue(cols[i].Key, out var v) || v is null) continue;
            var cell = ws.Cell(row, i + 1);
            switch (v)
            {
                case decimal d: cell.Value = d; cell.Style.NumberFormat.Format = "#,##0.###"; break;
                case int n: cell.Value = n; cell.Style.NumberFormat.Format = "#,##0"; break;
                case long l: cell.Value = l; cell.Style.NumberFormat.Format = "#,##0"; break;
                default: cell.Value = v.ToString(); break;
            }
        }
    }

    public byte[] ToPdf(KhoTable table, LetterheadDto? letterhead = null)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                ReportPdfCommon.ConfigureA4LandscapePage(page);
                page.Content().Column(col =>
                {
                    col.Item().Element(c => ReportPdfCommon.RenderLetterhead(c, letterhead ?? KhoLetterhead.Fallback, null));
                    col.Item().Element(c => ReportPdfCommon.RenderTitle(c, table.Title.ToUpperInvariant()));
                    col.Item().PaddingTop(4).AlignCenter().Text(table.Subtitle).FontSize(9.5f).FontColor(ReportPdfCommon.Muted);
                    col.Item().PaddingTop(8).Table(t =>
                    {
                        t.ColumnsDefinition(cd =>
                        {
                            foreach (var c in table.Columns)
                                cd.RelativeColumn(c.Key is "drug_name" or "voucher" or "detail" or "route" ? 2.4f : c.Numeric ? 1.1f : 1f);
                        });
                        t.Header(h =>
                        {
                            foreach (var c in table.Columns) h.Cell().Element(x => ReportPdfCommon.HText(x, c.Label));
                        });
                        var i = 0;
                        foreach (var r in table.Rows)
                        {
                            i++;
                            foreach (var c in table.Columns) Cell(t, ReportPdfCommon.BodyCell, i, c, r, false);
                        }
                        if (table.Totals != null)
                            foreach (var c in table.Columns) Cell(t, ReportPdfCommon.BodyCell, 0, c, table.Totals, true);
                    });
                    if (table.Rows.Count == 0)
                        col.Item().PaddingTop(10).AlignCenter().Text("Không có dữ liệu.").FontColor(ReportPdfCommon.Muted);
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

    internal static void Cell(TableDescriptor t, Func<IContainer, int, IContainer> style, int i, KhoColumn c,
        Dictionary<string, object?> r, bool bold)
    {
        r.TryGetValue(c.Key, out var v);
        var text = v switch
        {
            null => "",
            decimal d => d.ToString("#,##0.###", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")),
            int n => n.ToString("#,##0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")),
            _ => v.ToString() ?? "",
        };
        var cell = t.Cell().Element(x => style(x, i));
        var aligned = c.Numeric ? cell.AlignRight() : cell;
        var span = aligned.Text(text).FontSize(8.5f);
        if (bold) span.Bold();
    }
}
