using FluentAssertions;
using ProDiabHis.Application.Billing;
using ProDiabHis.Application.Pharmacy.Dispensing;
using ProDiabHis.Application.Pharmacy.Prescriptions;
using Xunit;

namespace ProDiabHis.UnitTests.Pharmacy;

/// <summary>Kho dot 6: chon lo / chan lo qua han (K-406), tong hoa don co dong Khong thu (K-404/K-405), toa TPCN (K-403).</summary>
public class KhoDot6RulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 3);

    private static List<LotOption> Lots() =>
    [
        new("s3", "L3", new DateOnly(2027, 6, 1), 50, 1000),
        new("s1", "L1", new DateOnly(2026, 12, 1), 30, 1000), // qua han
        new("s2", "L2", new DateOnly(2027, 1, 15), 5, 1000),
        new("s4", "L4", new DateOnly(2026, 12, 3), 10, 1000), // het han dung hom nay -> khoa
    ];

    [Fact]
    public void Suggest_lay_lo_het_han_som_nhat_con_han_truoc()
    {
        var (picks, shortage) = KhoDispenseRules.Suggest(Lots(), 12, Today);
        picks.Select(p => (p.BatchNo, p.Quantity)).Should().Equal(("L2", 5m), ("L3", 7m));
        shortage.Should().Be(0);
    }

    [Fact]
    public void Suggest_bo_qua_lo_qua_han_va_bao_thieu()
    {
        var (picks, shortage) = KhoDispenseRules.Suggest(Lots(), 100, Today);
        picks.Should().NotContain(p => p.BatchNo == "L1" || p.BatchNo == "L4");
        shortage.Should().Be(45);
    }

    [Fact]
    public void Evaluate_khoa_lo_qua_han_kem_ly_do_va_sap_xep_theo_hsd()
    {
        var views = KhoDispenseRules.Evaluate(Lots(), Today);
        views.Select(v => v.BatchNo).Should().Equal("L1", "L4", "L2", "L3");
        views[0].Locked.Should().BeTrue();
        views[0].LockReason.Should().Contain("quá hạn").And.Contain("01/12/2026");
        views[1].Locked.Should().BeTrue();
        views[2].Locked.Should().BeFalse();
    }

    [Fact]
    public void ValidatePick_chan_lo_qua_han_o_server()
    {
        var err = KhoDispenseRules.ValidatePick("Metformin", "L1", new DateOnly(2026, 12, 1), 30, 5, Today);
        err.Should().NotBeNull();
        err!.Value.Code.Should().Be(KhoDispenseRules.ExpiredCode);
    }

    [Fact]
    public void ValidatePick_chan_thieu_ton_va_so_luong_khong_hop_le()
    {
        KhoDispenseRules.ValidatePick("A", "L3", new DateOnly(2027, 6, 1), 3, 5, Today)!.Value.Code.Should().Be("PHARMACY_STOCK_INSUFFICIENT");
        KhoDispenseRules.ValidatePick("A", "L3", new DateOnly(2027, 6, 1), 3, 0, Today)!.Value.Code.Should().Be("VALIDATION_ERROR");
        KhoDispenseRules.ValidatePick("A", "L3", new DateOnly(2027, 6, 1), 3, 3, Today).Should().BeNull();
    }

    [Theory]
    [InlineData(true, null, null, StockLabels.Unknown)]
    [InlineData(true, 0, 10, StockLabels.Out)]
    [InlineData(true, 5, 10, StockLabels.Low)]
    [InlineData(true, 50, 10, StockLabels.InStock)]
    [InlineData(true, 5, null, StockLabels.InStock)]
    [InlineData(false, null, null, StockLabels.OffCatalog)]
    public void StockLabel_phan_loai(bool inCatalog, int? onHand, int? min, string expected) =>
        StockLabels.Classify(inCatalog, onHand, min).Should().Be(expected);

    [Fact]
    public void Tong_hoa_don_chi_tinh_dong_dang_thu()
    {
        var totals = InvoiceChargeRules.Compute(
        [
            new("1", InvoiceGroups.ExamFee, "Khám", 1, 150_000, true),
            new("2", InvoiceGroups.Orders, "HbA1c", 1, 200_000, true),
            new("3", InvoiceGroups.Drug, "Metformin", 60, 1_500, true),
            new("4", InvoiceGroups.Drug, "Thuốc hết hàng", 10, 5_000, false, "Hết hàng", StockLabels.Out),
            new("5", InvoiceGroups.Tpcn, "TPCN A", 2, 100_000, false, "Khách không mua"),
        ]);

        totals.GrandTotal.Should().Be(150_000 + 200_000 + 90_000);
        totals.NoChargeTotal.Should().Be(50_000 + 200_000);
        totals.Groups.Select(g => g.Group).Should().Equal(InvoiceGroups.ExamFee, InvoiceGroups.Orders, InvoiceGroups.Drug, InvoiceGroups.Tpcn);
        var drug = totals.Groups.Single(g => g.Group == InvoiceGroups.Drug);
        drug.ChargedTotal.Should().Be(90_000);
        drug.ChargedCount.Should().Be(1);
        drug.NoChargeCount.Should().Be(1);
        totals.Groups.Single(g => g.Group == InvoiceGroups.Tpcn).ChargedTotal.Should().Be(0);
    }

    [Fact]
    public void Khong_thu_ca_nhom_thi_tong_nhom_bang_0()
    {
        var totals = InvoiceChargeRules.Compute(
        [
            new("1", InvoiceGroups.Drug, "A", 1, 10_000, false, "Bỏ nhóm"),
            new("2", InvoiceGroups.Drug, "B", 2, 10_000, false, "Bỏ nhóm"),
        ]);
        totals.GrandTotal.Should().Be(0);
        totals.Groups.Single().NoChargeCount.Should().Be(2);
    }

    [Fact]
    public void Khong_thu_bat_buoc_ly_do_va_mac_dinh_theo_nhan_kho()
    {
        InvoiceChargeRules.ValidateNoCharge(false, " ").Should().NotBeNull();
        InvoiceChargeRules.ValidateNoCharge(false, "Khách không mua").Should().BeNull();
        InvoiceChargeRules.ValidateNoCharge(true, null).Should().BeNull();
        InvoiceChargeRules.DefaultCharged(StockLabels.Out).Should().BeFalse();
        InvoiceChargeRules.DefaultCharged(StockLabels.OffCatalog).Should().BeFalse();
        InvoiceChargeRules.DefaultCharged(StockLabels.Low).Should().BeTrue();
        InvoiceChargeRules.DefaultCharged(StockLabels.Unknown).Should().BeTrue();
    }

    [Fact]
    public void Toa_TPCN_khong_lan_thuoc()
    {
        RxKindRules.Validate(RxKindRules.Tpcn, [("Omega 3", "TPCN")]).Should().BeNull();
        RxKindRules.Validate(RxKindRules.Tpcn, [("Metformin", "THUOC")]).Should().Contain("không phải TPCN");
        RxKindRules.Validate(RxKindRules.Drug, [("Omega 3", "TPCN")]).Should().Contain("toa TPCN");
        RxKindRules.Validate(RxKindRules.Drug, [("Metformin", "THUOC"), ("Bông", "VATTU")]).Should().BeNull();
        RxKindRules.Normalize("tpcn").Should().Be("TPCN");
        RxKindRules.Normalize(null).Should().Be("THUOC");
    }

    [Fact]
    public void Hang_cho_HIS049_don_nhap_van_hien_voi_trang_thai_cho_ky()
    {
        DispenseQueueStates.From("DRAFT", 3).Should().Be(DispenseQueueStates.WaitingSign);
        DispenseQueueStates.From("SIGNED", 3).Should().Be(DispenseQueueStates.Ready);
        DispenseQueueStates.From("SUBMITTED_DTQG", 0).Should().Be(DispenseQueueStates.NothingToDispense);
    }
}
