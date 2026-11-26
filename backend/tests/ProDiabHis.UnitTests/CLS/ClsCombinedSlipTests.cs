using ProDiabHis.Application.CLS;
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
}
