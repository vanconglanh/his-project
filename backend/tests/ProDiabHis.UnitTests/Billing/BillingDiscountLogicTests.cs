using ProDiabHis.Application.Billing;
using ProDiabHis.Application.Encounters;
using ProDiabHis.Domain.Entities;
using Xunit;

namespace ProDiabHis.UnitTests.Billing;

// HIS-014 bo sung: giam gia / mien phi theo dong va theo nhom danh muc.
public class BillingDiscountLogicTests
{
    [Theory]
    [InlineData(2, 100000, 0, 0, 200000)]
    [InlineData(2, 100000, 10, 0, 180000)]
    [InlineData(1, 100000, 0, 30000, 70000)]
    [InlineData(1, 100000, 100, 0, 0)]       // mien phi
    [InlineData(1, 100000, 0, 150000, 0)]    // giam qua gia -> 0, khong am
    public void LineTotal_TinhDung(decimal qty, decimal price, decimal pct, decimal amt, decimal expected) =>
        Assert.Equal(expected, BillingDiscountLogic.LineTotal(qty, price, pct, amt));

    [Fact]
    public void Distribute_TheoTyLe_TongDungBangSoTienGiam()
    {
        var shares = BillingDiscountLogic.Distribute(new[] { 100000m, 200000m, 300000m }, 60000m);
        Assert.Equal(60000m, shares.Sum());
        Assert.Equal(new[] { 10000m, 20000m, 30000m }, shares);
    }

    [Fact]
    public void Distribute_GiamQuaTongGoc_ChiGiamToiDaBangGoc()
    {
        var shares = BillingDiscountLogic.Distribute(new[] { 50000m, 50000m }, 500000m);
        Assert.Equal(100000m, shares.Sum());
    }

    [Fact]
    public void GroupOf_PhiKhamLaEXAM()
    {
        Assert.Equal("EXAM", BillingDiscountLogic.GroupOf(new BillingItem { ItemType = "SERVICE", IsExamFee = true }));
        Assert.Equal("LAB", BillingDiscountLogic.GroupOf(new BillingItem { ItemType = "LAB" }));
    }

    // HIS-002: bac si chi mo duoc luot cua minh hoac luot chua phan bac si.
    [Fact]
    public void CanDoctorView_ChanLuotCuaBacSiKhac()
    {
        var me = Guid.NewGuid();
        var bs = new[] { "bac_si" };
        Assert.True(EncounterDoctorScope.CanDoctorView(bs, Array.Empty<string>(), me, me.ToString()));
        Assert.True(EncounterDoctorScope.CanDoctorView(bs, Array.Empty<string>(), me, null));
        Assert.False(EncounterDoctorScope.CanDoctorView(bs, Array.Empty<string>(), me, Guid.NewGuid().ToString()));
        Assert.True(EncounterDoctorScope.CanDoctorView(new[] { "admin" }, Array.Empty<string>(), me, Guid.NewGuid().ToString()));
    }
}
