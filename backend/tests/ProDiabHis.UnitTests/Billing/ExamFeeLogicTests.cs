using FluentAssertions;
using ProDiabHis.Application.Billing;
using ProDiabHis.Domain.Entities;
using Xunit;

namespace ProDiabHis.UnitTests.Billing;

/// <summary>
/// Quy tac nghiep vu PHI KHAM - kiem tra logic thuan:
///  - Moi luot kham co 1 dong phi kham (is_exam_fee), hien ke ca gia 0.
///  - Luot trong goi (covered_by_subscription_id) -> phai tra = 0, danh dau "Trong goi".
///  - Thu ngan dieu chinh: sua don gia (ke ca 0), giam gia %.
///  - Voucher pham vi EXAM ap duoc vao dong phi kham (SERVICE + category EXAM).
/// </summary>
public class ExamFeeLogicTests
{
    private static ExamFeeLogic.ExamFeeInput Input(decimal price, Guid? coveredBySub = null) =>
        new(TenantId: 1, ServiceId: Guid.NewGuid(), Code: "KBCG", Name: "Khám chuyên gia",
            VatRate: 0, UnitPrice: price, PriceSource: null, PriceOverrideId: null,
            CoveredBySubscriptionId: coveredBySub);

    [Fact]
    public void BuildItem_LuotThuong_TaoDongPhiKham_DungGia()
    {
        var item = ExamFeeLogic.BuildItem(Input(700_000));

        item.IsExamFee.Should().BeTrue();
        item.ItemType.Should().Be("SERVICE");
        item.Code.Should().Be("KBCG");
        item.Quantity.Should().Be(1);
        item.UnitPrice.Should().Be(700_000);
        item.DiscountPercent.Should().Be(0);
        item.LineTotal.Should().Be(700_000);
        item.CoveredBySubscriptionId.Should().BeNull();
    }

    [Fact]
    public void BuildItem_Gia0_VanTaoDong_HienThi()
    {
        // Khach co goi / mien phi: don gia 0 nhung dong phi kham van phai ton tai.
        var item = ExamFeeLogic.BuildItem(Input(0));

        item.IsExamFee.Should().BeTrue();
        item.UnitPrice.Should().Be(0);
        item.LineTotal.Should().Be(0);
    }

    [Fact]
    public void BuildItem_TrongGoi_PhaiTra0_DanhDauCoveredBySubscription()
    {
        var subId = Guid.NewGuid();
        var item = ExamFeeLogic.BuildItem(Input(700_000, coveredBySub: subId));

        item.LineTotal.Should().Be(0);
        item.DiscountPercent.Should().Be(100);
        item.CoveredBySubscriptionId.Should().Be(subId);
        item.UnitPrice.Should().Be(700_000); // giu gia goc de doi soat, nhung phai tra 0
    }

    [Theory]
    [InlineData(700_000, 0, 700_000)]
    [InlineData(700_000, 100, 0)]      // thu ngan giam 100% -> 0
    [InlineData(0, 0, 0)]              // sua don gia ve 0
    [InlineData(500_000, 10, 450_000)] // giam 10%
    public void LineTotal_DieuChinh_TinhDung(decimal unitPrice, decimal discountPercent, decimal expected)
    {
        ExamFeeLogic.LineTotal(unitPrice, discountPercent).Should().Be(expected);
    }

    [Fact]
    public void LineTotal_ChanGiaTriAmVaQuaNguong()
    {
        ExamFeeLogic.LineTotal(-100, 0).Should().Be(0);       // don gia am -> 0
        ExamFeeLogic.LineTotal(100_000, 150).Should().Be(0);  // giam > 100% -> 0
        ExamFeeLogic.LineTotal(100_000, -5).Should().Be(100_000); // giam am -> 0%
    }

    [Fact]
    public void Voucher_EXAM_ApDuocVaoDongPhiKham()
    {
        var exam = ExamFeeLogic.BuildItem(Input(700_000));
        var voucher = new Voucher { AppliesTo = VoucherScope.Exam, DiscountPercent = 20, IsActive = true };

        // category dich vu khám = EXAM (join theo RefId o handler); o day cung cap truc tiep.
        var discount = VoucherLogic.CalculateDiscount(voucher, new[] { exam }, _ => "EXAM");

        discount.Should().Be(140_000); // 20% x 700k
    }

    [Fact]
    public void Voucher_LAB_KhongApVaoDongPhiKham()
    {
        var exam = ExamFeeLogic.BuildItem(Input(700_000));
        var voucher = new Voucher { AppliesTo = VoucherScope.Lab, DiscountPercent = 20, IsActive = true };

        var discount = VoucherLogic.CalculateDiscount(voucher, new[] { exam }, _ => "EXAM");

        discount.Should().Be(0); // voucher LAB khong ap cho phi kham
    }
}
