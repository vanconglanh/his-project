using FluentAssertions;
using ProDiabHis.Application.Pharmacy.Approvals;
using Xunit;

namespace ProDiabHis.UnitTests.Pharmacy;

/// <summary>Engine duyet kho (K-201, K-207, K-208).</summary>
public class WarehouseApprovalRulesTests
{
    private const string Maker = "11111111-1111-1111-1111-111111111111";
    private const string Accountant = "22222222-2222-2222-2222-222222222222";
    private static readonly DateTime Now = new(2026, 12, 3, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Nguoi_lap_khong_tu_duyet_phieu_cua_minh()
    {
        var r = ApprovalRules.CanApprove(ApprovalStatus.Pending, Maker, Maker, false, Now.AddHours(-2), Now);
        r.Ok.Should().BeFalse();
        r.ErrorCode.Should().Be(ApprovalErrors.SelfApproval);
    }

    [Fact]
    public void Nguoi_lap_khong_tu_duyet_ke_ca_khac_hoa_thuong()
    {
        ApprovalRules.CanApprove(ApprovalStatus.Pending, Maker.ToUpperInvariant(), Maker, false, Now.AddDays(-3), Now)
            .ErrorCode.Should().Be(ApprovalErrors.SelfApproval);
    }

    [Fact]
    public void Nguoi_lap_khong_tu_duyet_thay_du_qua_han()
    {
        ApprovalRules.CanApprove(ApprovalStatus.Pending, Maker, Maker, true, Now.AddDays(-2), Now)
            .ErrorCode.Should().Be(ApprovalErrors.SelfApproval);
    }

    [Fact]
    public void Ke_toan_duyet_phieu_cho_duyet_cua_nguoi_khac()
    {
        ApprovalRules.CanApprove(ApprovalStatus.Pending, Maker, Accountant, false, Now.AddHours(-1), Now).Ok.Should().BeTrue();
    }

    [Theory]
    [InlineData(ApprovalStatus.Approved)]
    [InlineData(ApprovalStatus.Rejected)]
    [InlineData(ApprovalStatus.Cancelled)]
    public void Duyet_lan_hai_bi_chan_khong_ghi_lai(string status)
    {
        var r = ApprovalRules.CanApprove(status, Maker, Accountant, false, Now.AddHours(-1), Now);
        r.Ok.Should().BeFalse();
        r.ErrorCode.Should().Be(ApprovalErrors.AlreadyDecided);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ab")]
    public void Tu_choi_bat_buoc_ly_do(string? reason)
    {
        var r = ApprovalRules.CanReject(ApprovalStatus.Pending, Maker, Accountant, reason);
        r.Ok.Should().BeFalse();
        r.ErrorCode.Should().Be(ApprovalErrors.ReasonRequired);
    }

    [Fact]
    public void Tu_choi_co_ly_do_hop_le()
    {
        ApprovalRules.CanReject(ApprovalStatus.Pending, Maker, Accountant, "Sai đơn giá Gliclazide").Ok.Should().BeTrue();
    }

    [Fact]
    public void Tu_choi_phieu_da_duyet_bi_chan()
    {
        ApprovalRules.CanReject(ApprovalStatus.Approved, Maker, Accountant, "Sai đơn giá")
            .ErrorCode.Should().Be(ApprovalErrors.AlreadyDecided);
    }

    [Fact]
    public void Duyet_thay_chi_khi_cho_qua_1_ngay()
    {
        ApprovalRules.CanApprove(ApprovalStatus.Pending, Maker, Accountant, true, Now.AddHours(-23), Now)
            .ErrorCode.Should().Be(ApprovalErrors.OverrideNotDue);
        ApprovalRules.CanApprove(ApprovalStatus.Pending, Maker, Accountant, true, Now.AddHours(-27), Now).Ok.Should().BeTrue();
        ApprovalRules.IsOverdue(Now.AddDays(-1), Now).Should().BeTrue();
    }

    [Fact]
    public void Hien_thoi_gian_cho()
    {
        ApprovalRules.FormatWaiting(TimeSpan.FromHours(27)).Should().Be("1 ngày 3 giờ");
        ApprovalRules.FormatWaiting(TimeSpan.FromHours(4)).Should().Be("4 giờ");
        ApprovalRules.FormatWaiting(TimeSpan.FromMinutes(30)).Should().Be("30 phút");
    }
}

/// <summary>Quy doi dong GRN (K-204) va trang thai nhan cua PO (K-202).</summary>
public class GrnLineCalculatorTests
{
    [Fact]
    public void Quy_doi_quy_cach_ra_don_vi_dung_va_tinh_tien_VAT()
    {
        // Metformin: 100 hop x 30 vien, 9.000d/hop, VAT 5%
        var r = GrnLineCalculator.Calculate(new GrnLineInput(100, 30, 9000m, 5m, PoQuantity: 100));
        r.BaseQuantity.Should().Be(3000);
        r.Amount.Should().Be(900_000m);
        r.VatAmount.Should().Be(45_000m);
        r.TotalAmount.Should().Be(945_000m);
        r.UnitCostBase.Should().Be(300m);
        r.Difference.Should().Be(0);
    }

    [Fact]
    public void Chenh_lech_bang_thuc_nhan_tru_con_lai_cua_PO()
    {
        // Gliclazide: PO 50, chua nhan, thuc nhan 48 -> -2
        GrnLineCalculator.Calculate(new GrnLineInput(48, 50, 75000m, 5m, PoQuantity: 50)).Difference.Should().Be(-2);
        // Atorvastatin: PO 30, da nhan truoc 10, nhan 20 -> 0
        GrnLineCalculator.Calculate(new GrnLineInput(20, 30, 60000m, 5m, PoQuantity: 30, ReceivedBefore: 10)).Difference.Should().Be(0);
        // Ngoai PO: khong co chenh lech
        GrnLineCalculator.Calculate(new GrnLineInput(5, 10, 1000m, 0m)).Difference.Should().BeNull();
    }

    [Fact]
    public void Nhap_theo_don_vi_dung_he_so_1()
    {
        GrnLineCalculator.Calculate(new GrnLineInput(250, 1, 300m, 0m)).BaseQuantity.Should().Be(250);
        GrnLineCalculator.Calculate(new GrnLineInput(3, 0, 300m, 0m)).BaseQuantity.Should().Be(3);
    }

    [Fact]
    public void Thieu_lo_hoac_HSD_chan_gui_duyet()
    {
        GrnLineCalculator.ValidateForSubmit(new GrnLineInput(10, 10, 1000m, 0m, LotNo: null, ExpiryDate: new DateOnly(2028, 1, 1)))
            .Should().Contain("số lô");
        GrnLineCalculator.ValidateForSubmit(new GrnLineInput(10, 10, 1000m, 0m, LotNo: "L1", ExpiryDate: null))
            .Should().Contain("hạn dùng");
        GrnLineCalculator.ValidateForSubmit(new GrnLineInput(10, 10, 1000m, 0m, LotNo: "L1", ExpiryDate: new DateOnly(2028, 1, 1)))
            .Should().BeNull();
    }

    [Fact]
    public void Hang_khong_theo_doi_lo_khong_bat_lo_HSD()
    {
        GrnLineCalculator.ValidateForSubmit(new GrnLineInput(10, 1, 1000m, 0m, TrackLot: false)).Should().BeNull();
    }

    [Fact]
    public void Dong_lech_PO_bat_buoc_ly_do()
    {
        var line = new GrnLineInput(48, 50, 75000m, 5m, PoQuantity: 50, LotNo: "T-GL02", ExpiryDate: new DateOnly(2028, 6, 30));
        GrnLineCalculator.ValidateForSubmit(line).Should().Contain("lý do");
        GrnLineCalculator.ValidateForSubmit(line with { DiffReason = "NCC giao thiếu 2 hộp" }).Should().BeNull();
    }

    [Fact]
    public void So_luong_khong_hop_le_bi_chan()
    {
        GrnLineCalculator.ValidateForSubmit(new GrnLineInput(0, 10, 1000m, 0m, LotNo: "L", ExpiryDate: new DateOnly(2028, 1, 1)))
            .Should().NotBeNull();
        GrnLineCalculator.ValidateForSubmit(new GrnLineInput(0.5m, 3, 1000m, 0m, LotNo: "L", ExpiryDate: new DateOnly(2028, 1, 1)))
            .Should().Contain("số nguyên");
    }

    [Fact]
    public void Trang_thai_PO_tu_tinh_tu_GRN_da_duyet()
    {
        GrnLineCalculator.PoReceiveStatus(new[] { (100m, 0m), (50m, 0m) }, "SENT").Should().Be("SENT");
        GrnLineCalculator.PoReceiveStatus(new[] { (100m, 100m), (50m, 48m) }, "SENT").Should().Be("PARTIAL");
        GrnLineCalculator.PoReceiveStatus(new[] { (100m, 100m), (50m, 50m) }, "PARTIAL").Should().Be("RECEIVED");
    }
}

/// <summary>Yeu cau xin hang (K-301): trang thai tu cap nhat theo SL da chuyen.</summary>
public class StockRequestRulesTests
{
    [Fact]
    public void Chua_chuyen_gi_giu_Da_gui()
        => StockRequestRules.StatusFromQuantities(new[] { (500m, 0m) }).Should().Be("SUBMITTED");

    [Fact]
    public void Chuyen_mot_phan()
        => StockRequestRules.StatusFromQuantities(new[] { (500m, 200m), (20m, 0m) }).Should().Be("PARTIAL");

    [Fact]
    public void Chuyen_du()
        => StockRequestRules.StatusFromQuantities(new[] { (500m, 500m), (20m, 20m) }).Should().Be("FULFILLED");
}

/// <summary>Kiem ke (K-501): chenh lech, ly do bat buoc cho dong lech.</summary>
public class StocktakeRulesTests
{
    [Fact]
    public void Chenh_lech_bang_dem_tru_he_thong()
    {
        StocktakeRules.Difference(100, 97).Should().Be(-3);
        StocktakeRules.Difference(100, null).Should().BeNull();
    }

    [Fact]
    public void Dong_lech_bat_buoc_ly_do()
    {
        StocktakeRules.ValidateLine(new StocktakeLineInput(100, 97, null)).Should().Contain("lý do");
        StocktakeRules.ValidateLine(new StocktakeLineInput(100, 97, "Vỡ 3 viên")).Should().BeNull();
        StocktakeRules.ValidateLine(new StocktakeLineInput(100, 100, null)).Should().BeNull();
    }

    [Fact]
    public void Chua_dem_hoac_so_le_bi_chan()
    {
        StocktakeRules.ValidateLine(new StocktakeLineInput(10, null, null)).Should().Contain("chưa nhập");
        StocktakeRules.ValidateLine(new StocktakeLineInput(10, 9.5m, "x y z")).Should().Contain("số nguyên");
        StocktakeRules.ValidateLine(new StocktakeLineInput(10, -1, "x y z")).Should().Contain("âm");
    }

    [Fact]
    public void Gui_duyet_can_it_nhat_mot_dong_lech()
    {
        StocktakeRules.ValidateForSubmit(new[] { new StocktakeLineInput(10, 10, null) }).Should().Contain("Không có dòng lệch");
        StocktakeRules.ValidateForSubmit(new[] { new StocktakeLineInput(10, 10, null), new StocktakeLineInput(5, 7, "Nhập thiếu phiếu cũ") }).Should().BeNull();
        StocktakeRules.ValidateForSubmit(Array.Empty<StocktakeLineInput>()).Should().NotBeNull();
    }
}
