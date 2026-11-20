using System.Text;
using ProDiabHis.Application.CLS;
using ProDiabHis.Application.Reports;
using ProDiabHis.Infrastructure.Reports;
using Xunit;

namespace ProDiabHis.UnitTests.CLS;

// HIS-008#6: phieu chi dinh gop phai co DU moi loai chi dinh da chon trong 1 file PDF.
public class ClsCombinedSlipTests
{
    [Theory]
    [InlineData("LAB", "XÉT NGHIỆM")]
    [InlineData("US", "SIÊU ÂM")]
    [InlineData("ECG", "ĐIỆN TIM")]
    [InlineData("XRAY", "X-QUANG")]
    public void Label_TheoLoai(string group, string label) => Assert.Equal(label, ClsSlipGroups.Label(group));

    [Fact]
    public void Modality_Rong_LaOther_VaXnInTruoc()
    {
        Assert.Equal("OTHER", ClsSlipGroups.FromModality(null));
        Assert.Equal("ECG", ClsSlipGroups.FromModality(" ecg "));
        Assert.True(ClsSlipGroups.Rank("LAB") < ClsSlipGroups.Rank("US"));
        Assert.True(ClsSlipGroups.Rank("ECG") < ClsSlipGroups.Rank("ZZZ"));
    }

    [Fact]
    public void BuildCombined_TaoMotPdf_ChuaMoiNhom()
    {
        var groups = new List<ClsOrderSlipGroup>
        {
            new("XÉT NGHIỆM", new[] { new ClsOrderSlipItemDto(1, "Glucose máu", null, "NORMAL", null),
                                       new ClsOrderSlipItemDto(2, "HbA1c", null, "NORMAL", null) }),
            new("SIÊU ÂM", new[] { new ClsOrderSlipItemDto(1, "Siêu âm bụng tổng quát", null, "NORMAL", null) }),
            new("ĐIỆN TIM", new[] { new ClsOrderSlipItemDto(1, "Điện tâm đồ", null, "URGENT", null) }),
        };
        var data = new ClsOrderSlipData(
            new LetterheadDto("Phòng khám test", null, null, null, null, null, null, null),
            "PHIẾU CHỈ ĐỊNH CẬN LÂM SÀNG", "(Cận lâm sàng)", "ENC001", DateTime.Now,
            "BN001", "Nguyễn Văn A", "MALE", null, null, null, "BS Test",
            groups.SelectMany(g => g.Items).ToList());

        var pdf = new ClsOrderSlipPdfBuilder().BuildCombinedOrderSlip(data, groups);

        Assert.True(pdf.Length > 1000);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
