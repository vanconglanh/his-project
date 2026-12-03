using ProDiabHis.Application.Pharmacy.Kho;
using ProDiabHis.Application.Reports;
using ProDiabHis.Infrastructure.Reports;
using Xunit;

namespace ProDiabHis.UnitTests.Pharmacy;

public class KhoDocPdfBuilderTests
{
    private static readonly LetterheadDto Lh = new("Phòng khám Test", null, null, "1 Đường A", "0900000000", null, null, null);

    [Theory]
    [InlineData(4)]
    [InlineData(10)]
    public void Build_TaoPdfCoLetterhead(int cols)
    {
        var doc = new KhoPrintDocument
        {
            Letterhead = Lh, Title = "PHIẾU NHẬP KHO", DocNo = "GRN-0001",
            Meta = { new("Số phiếu", "GRN-0001"), new("Kho", "KHO-TONG"), new("Người lập", "") },
            Note = "Ghi chú", Signatures = { "Người lập", "Thủ kho" },
        };
        for (var i = 0; i < cols; i++) doc.Columns.Add(new KhoColumn(i == 0 ? "stt" : $"c{i}", $"Cột {i}", i % 2 == 0));
        doc.Rows.Add(doc.Columns.ToDictionary(c => c.Key, c => (object?)(c.Numeric ? 12.5m : "x")));
        doc.Totals = new() { ["c1"] = "Tổng" };

        var pdf = new KhoDocPdfBuilder().Build(doc);

        Assert.True(pdf.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [Fact]
    public void BaoCaoKho_Pdf_CoLetterhead()
    {
        var table = new KhoTable("Thẻ kho", "Kho tổng", new List<KhoColumn> { new("a", "A"), new("b", "B", true) },
            new List<Dictionary<string, object?>> { new() { ["a"] = "x", ["b"] = 1m } });
        var pdf = new KhoReportExporter().ToPdf(table, Lh);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
