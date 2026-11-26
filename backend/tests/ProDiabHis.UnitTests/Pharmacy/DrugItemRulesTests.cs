using FluentAssertions;
using ProDiabHis.Application.Pharmacy.Drugs;
using Xunit;

namespace ProDiabHis.UnitTests.Pharmacy;

public class DrugItemRulesTests
{
    private static DrugMasterRequest Req(decimal? price, int? factor, decimal? packPrice, bool? overridden) =>
        new("", "Metformin", null, null, null, null, "Viên", null, null, null, price, null, true, false, false, null, "ACTIVE",
            PackFactor: factor, PackPrice: packPrice, PackPriceOverridden: overridden);

    [Fact]
    public void Gia_don_vi_tu_tinh_gia_quy_cach_theo_he_so()
    {
        var r = DrugItemRules.ResolvePack(Req(300, 30, null, null));
        r.PackPrice.Should().Be(9000);
        r.Factor.Should().Be(30);
    }

    [Fact]
    public void Chi_nhap_gia_quy_cach_thi_tu_tinh_gia_don_vi()
    {
        var r = DrugItemRules.ResolvePack(Req(null, 60, 120000, false));
        r.UnitPrice.Should().Be(2000);
        r.PackPrice.Should().Be(120000);
    }

    [Fact]
    public void Ghi_de_gia_quy_cach_duoc_giu()
    {
        var r = DrugItemRules.ResolvePack(Req(39000, 28, 1000000, true));
        r.PackPrice.Should().Be(1000000);
        r.Overridden.Should().BeTrue();
    }

    [Theory]
    [InlineData("THUOC", 16, "TH016")]
    [InlineData("TPCN", 150, "TP150")]
    [InlineData("VATTU", 1234, "VT1234")]
    public void Dinh_dang_ma_tu_sinh(string type, long no, string expected) =>
        DrugItemRules.FormatCode(DrugItemRules.Prefixes[type], no).Should().Be(expected);

    [Fact]
    public void Loai_hang_khong_hop_le_ve_thuoc() => DrugItemRules.NormalizeType("abc").Should().Be("THUOC");
}
