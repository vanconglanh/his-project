using FluentAssertions;
using ProDiabHis.Application.Billing;
using ProDiabHis.Application.Pharmacy.Dispensing;
using ProDiabHis.Domain.Entities;
using Xunit;

namespace ProDiabHis.UnitTests.Billing;

/// <summary>Dot E: hoa don gop 4 nhom (K-404/K-405) va ban le tru kho FEFO (K-407).</summary>
public class KhoDotERulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 3);

    private static EncounterInvoiceLineDto Line(string id, string group, decimal amount, bool charged = true, bool awaiting = false) =>
        new() { Id = id, Group = group, Name = id, Quantity = 1, UnitPrice = amount, Amount = amount, Charged = charged, AwaitingDispense = awaiting };

    [Fact]
    public void Tong_hoa_don_gop_4_nhom_chi_tinh_dong_dang_thu_va_bo_dong_cho_phat()
    {
        var lines = new[]
        {
            Line("kham", InvoiceGroups.ExamFee, 150_000),
            Line("xn", InvoiceGroups.Orders, 80_000),
            Line("thuoc1", InvoiceGroups.Drug, 30_000),
            Line("thuoc2", InvoiceGroups.Drug, 20_000, charged: false),
            Line("tpcn", InvoiceGroups.Tpcn, 200_000),
            Line("tpcn-cho", InvoiceGroups.Tpcn, 99_000, awaiting: true),
        };

        var totals = EncounterInvoiceRules.Totals(lines);

        totals.GrandTotal.Should().Be(460_000);
        totals.NoChargeTotal.Should().Be(20_000);
        totals.Groups.Select(g => g.Group).Should().Equal(InvoiceGroups.ExamFee, InvoiceGroups.Orders, InvoiceGroups.Drug, InvoiceGroups.Tpcn);
        totals.Groups.Single(g => g.Group == InvoiceGroups.Drug).ChargedTotal.Should().Be(30_000);
        totals.Groups.Single(g => g.Group == InvoiceGroups.Tpcn).ChargedCount.Should().Be(1);
        EncounterInvoiceRules.AwaitingDispenseTotal(lines).Should().Be(99_000);
    }

    [Fact]
    public void Dong_dich_vu_dung_thanh_tien_da_tru_goi_thay_vi_SL_x_don_gia()
    {
        var l = new InvoiceLine("x", InvoiceGroups.Orders, "XN", 2, 100_000, true, Total: 50_000);
        l.Amount.Should().Be(50_000);
    }

    [Theory]
    [InlineData("SERVICE", InvoiceGroups.ExamFee)]
    [InlineData("LAB", InvoiceGroups.Orders)]
    [InlineData("RAD", InvoiceGroups.Orders)]
    [InlineData("DRUG", InvoiceGroups.Drug)]
    public void Nhom_theo_loai_dong_hoa_don(string type, string group) =>
        InvoiceGroups.ForBillingItemType(type).Should().Be(group);

    [Fact]
    public void Nhan_chua_thanh_toan()
    {
        // Chua co hoa don, con dong dang thu
        EncounterInvoiceRules.PaymentStatus(null, 230_000, 0).Should().Be((true, 230_000m));
        // Chua co hoa don, tat ca Khong thu
        EncounterInvoiceRules.PaymentStatus(null, 0, 0).Unpaid.Should().BeFalse();
        // Hoa don da thu du, khong co thuoc cho phat
        var paid = new EncounterInvoiceBillingRef { Status = BillingStatus.Paid, PatientPayable = 300_000, PaidAmount = 300_000 };
        EncounterInvoiceRules.PaymentStatus(paid, 0, 0).Unpaid.Should().BeFalse();
        // Da thu du nhung con thuoc phat sau chua vao hoa don
        EncounterInvoiceRules.PaymentStatus(paid, 0, 40_000).Should().Be((true, 40_000m));
        // Thu mot phan
        var partial = new EncounterInvoiceBillingRef { Status = BillingStatus.PartialPaid, PatientPayable = 300_000, PaidAmount = 100_000 };
        EncounterInvoiceRules.PaymentStatus(partial, 0, 0).Should().Be((true, 200_000m));
        // Hoa don huy coi nhu chua co
        var voided = new EncounterInvoiceBillingRef { Status = BillingStatus.Void, PatientPayable = 300_000, PaidAmount = 300_000 };
        EncounterInvoiceRules.PaymentStatus(voided, 120_000, 0).Should().Be((true, 120_000m));
    }

    // ── K-407 ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(null, "BL-202612-ABCDE", true)]
    [InlineData(null, "HD-202612-ABCDE", false)]
    [InlineData("8a0f7c1e-0000-0000-0000-000000000001", "BL-202612-ABCDE", false)]
    public void Nhan_dien_hoa_don_ban_le(string? encounterId, string billNo, bool expected) =>
        RetailStockRules.IsRetail(encounterId == null ? null : Guid.Parse(encounterId), billNo).Should().Be(expected);

    [Theory]
    [InlineData(BillingStatus.Paid, 100_000, false, RetailStockAction.Deduct)]
    [InlineData(BillingStatus.Paid, 100_000, true, RetailStockAction.None)]      // bam lai: khong tru hai lan
    [InlineData(BillingStatus.PartialPaid, 50_000, false, RetailStockAction.None)]
    [InlineData(BillingStatus.Draft, 0, false, RetailStockAction.None)]
    [InlineData(BillingStatus.Void, 100_000, true, RetailStockAction.Restore)]
    [InlineData(BillingStatus.Void, 100_000, false, RetailStockAction.None)]     // huy lai: khong cong hai lan
    [InlineData(BillingStatus.PartialPaid, 0, true, RetailStockAction.Restore)] // hoan het tien
    [InlineData(BillingStatus.PartialPaid, 40_000, true, RetailStockAction.None)] // hoan mot phan: giu
    public void Quyet_dinh_tru_hoac_cong_kho(string status, double paid, bool active, RetailStockAction expected) =>
        RetailStockRules.Decide(status, (decimal)paid, active).Should().Be(expected);

    [Fact]
    public void Doi_quy_cach_sang_don_vi_co_ban() =>
        RetailStockRules.UnitsFromPacks(3, 10).Should().Be(30);

    private static List<LotOption> Lots() =>
    [
        new("s3", "L3", new DateOnly(2027, 6, 1), 50, 1000),
        new("s1", "L1", new DateOnly(2026, 11, 1), 100, 1000), // qua han -> bo qua
        new("s2", "L2", new DateOnly(2027, 1, 15), 5, 1000),
    ];

    [Fact]
    public void Ban_le_tru_FEFO_lo_het_han_som_truoc_bo_lo_qua_han()
    {
        var (picks, error) = RetailStockRules.Allocate("TPCN A", "Kho CN1", Lots(), 12, Today);
        error.Should().BeNull();
        picks.Select(p => (p.BatchNo, p.Quantity)).Should().Equal(("L2", 5m), ("L3", 7m));
    }

    [Fact]
    public void Ban_le_khong_du_ton_bao_loi_tieng_Viet_khong_tru_am()
    {
        var (_, error) = RetailStockRules.Allocate("TPCN A", "Kho CN1", Lots(), 60, Today);
        error.Should().Contain("Không đủ tồn kho").And.Contain("còn 55").And.Contain("cần 60");
    }

    [Fact]
    public void Ban_le_hai_dong_ton_cung_so_lo_tru_tung_dong()
    {
        var lots = new List<LotOption>
        {
            new("a", "L9", new DateOnly(2027, 3, 1), 4, 1000),
            new("b", "L9", new DateOnly(2027, 3, 1), 4, 1000),
        };
        var (picks, error) = RetailStockRules.Allocate("X", "Kho", lots, 6, Today);
        error.Should().BeNull();
        picks.Sum(p => p.Quantity).Should().Be(6);
        picks.Should().OnlyContain(p => p.Quantity <= 4);
    }
}
