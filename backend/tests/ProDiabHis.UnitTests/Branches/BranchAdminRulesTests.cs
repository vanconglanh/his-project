using FluentAssertions;
using ProDiabHis.Application.BranchAdmin;
using Xunit;

namespace ProDiabHis.UnitTests.Branches;

/// <summary>Quan tri phan cap phap nhan / chi nhanh (Figma 657-2): vong doi, dieu kien, gan quyen, cau hinh, che do Tat ca chi nhanh.</summary>
public class BranchAdminRulesTests
{
    private static BranchLifecycleCounts Sach() => new()
    {
        WarehouseActive = true, WarehouseCode = "KHO-D7", StaffCount = 8
    };

    // ─── 01.1 Tong quan: phieu cho duyet theo the chi nhanh (UAT R4 BUG-3) ───

    [Fact]
    public void Tong_quan_dem_phieu_cho_duyet_theo_chi_nhanh_di_hoac_den()
    {
        var transfers = new List<(int? From, int? To)> { (1, 7), (7, 2), (2, 1), (null, 3) };
        OverviewRules.CountPendingForBranch(7, transfers).Should().Be(2);
        OverviewRules.CountPendingForBranch(1, transfers).Should().Be(2);
        OverviewRules.CountPendingForBranch(3, transfers).Should().Be(1);
        OverviewRules.CountPendingForBranch(9, transfers).Should().Be(0);
    }

    // ─── 01.5 Luu bang danh muc chi nhanh (UAT R4 BUG-4) ─────────────────────

    [Fact]
    public void Danh_muc_ban_va_gia_trong_hoac_bang_gia_chuan_la_gia_chuan()
    {
        BranchCatalogRules.ToOverride(null, true, 5000m).Should().BeNull();
        BranchCatalogRules.ToOverride(5000m, true, 5000m).Should().BeNull();
    }

    [Fact]
    public void Danh_muc_gia_khac_gia_chuan_la_gia_rieng()
        => BranchCatalogRules.ToOverride(4500m, true, 5000m).Should().Be((4500m, true));

    [Fact]
    public void Danh_muc_khong_ban_ghi_is_active_false()
    {
        BranchCatalogRules.ToOverride(null, false, 5000m).Should().Be((5000m, false));
        BranchCatalogRules.ToOverride(4000m, false, 5000m).Should().Be((4000m, false));
    }

    [Fact]
    public void Danh_muc_validate_gia_am_va_trung_hang()
    {
        BranchCatalogRules.Validate(new[] { new SaveCatalogItem("D1", -1m, true) }).Should().Contain("âm");
        BranchCatalogRules.Validate(new[] { new SaveCatalogItem("D1", 1m, true), new SaveCatalogItem("D1", 2m, true) })
            .Should().NotBeNull();
        BranchCatalogRules.Validate(new[] { new SaveCatalogItem("", 1m, true) }).Should().NotBeNull();
        BranchCatalogRules.Validate(new[] { new SaveCatalogItem("D1", 1m, true), new SaveCatalogItem("D2", null, false) })
            .Should().BeNull();
    }

    // ─── Vong doi chi nhanh ───────────────────────────────────────────────────

    [Theory]
    [InlineData("ACTIVE", "suspend")]
    [InlineData("ACTIVE", "close")]
    [InlineData("SUSPENDED", "close")]
    [InlineData("SUSPENDED", "reopen")]
    public void Chuyen_trang_thai_hop_le(string hienTai, string hanhDong)
        => BranchLifecycleRules.CheckTransition(hienTai, hanhDong, false).Should().BeNull();

    [Fact]
    public void Chi_nhanh_da_dong_khong_mo_lai()
    {
        var r = BranchLifecycleRules.CheckTransition("CLOSED", "reopen", false);
        r.Should().NotBeNull();
        r!.Value.Code.Should().Be("BRANCH_CLOSED_CANNOT_REOPEN");
    }

    [Theory]
    [InlineData("DRAFT", "suspend")]
    [InlineData("DRAFT", "close")]
    [InlineData("ACTIVE", "reopen")]
    [InlineData("SUSPENDED", "suspend")]
    [InlineData("CLOSED", "close")]
    public void Chuyen_trang_thai_sai_bi_chan(string hienTai, string hanhDong)
        => BranchLifecycleRules.CheckTransition(hienTai, hanhDong, false)!.Value.Code.Should().Be("BRANCH_INVALID_TRANSITION");

    [Theory]
    [InlineData("suspend")]
    [InlineData("close")]
    public void Chi_nhanh_mac_dinh_khong_tam_ngung_hoac_dong(string hanhDong)
        => BranchLifecycleRules.CheckTransition("ACTIVE", hanhDong, true)!.Value.Code.Should().Be("BRANCH_IS_DEFAULT");

    [Fact]
    public void Hanh_dong_khong_hop_le()
        => BranchLifecycleRules.CheckTransition("ACTIVE", "delete", false)!.Value.Code.Should().Be("VALIDATION_ERROR");

    [Fact]
    public void Dong_chi_nhanh_sach_dat_ca_6_dieu_kien()
    {
        var items = BranchLifecycleRules.BuildItems("close", Sach());
        items.Should().HaveCount(6);
        items.Should().OnlyContain(i => i.Passed);
    }

    [Fact]
    public void Dong_chi_nhanh_con_du_lieu_bao_so_luong_tung_muc()
    {
        // Du lieu mau Figma 659-170: 33 mat hang ton, 1 phieu chuyen, 2 hoa don nhap, 3 cong no, 5 lich hen.
        var c = Sach();
        c.StockLines = 33; c.TransfersInTransit = 1; c.DraftInvoices = 2; c.UnsettledDebts = 3; c.FutureAppointments = 5;
        var items = BranchLifecycleRules.BuildItems("close", c);

        items.Single(i => i.Key == "open_shifts").Passed.Should().BeTrue();
        items.Single(i => i.Key == "stock").Detail.Should().Be("KHO-D7: 33 mặt hàng còn tồn");
        items.Single(i => i.Key == "transfers").Detail.Should().Be("1 phiếu");
        items.Single(i => i.Key == "draft_invoices").Detail.Should().Be("2 hoá đơn");
        items.Single(i => i.Key == "debts").Detail.Should().Be("3 hoá đơn");
        items.Single(i => i.Key == "appointments").Detail.Should().Be("5 lịch hẹn");
        items.Count(i => !i.Passed).Should().Be(5);
    }

    [Fact]
    public void Con_ca_dang_mo_thi_khong_tam_ngung_duoc()
    {
        var c = Sach(); c.OpenShifts = 1;
        BranchLifecycleRules.BuildItems("suspend", c).Single(i => i.Key == "open_shifts").Passed.Should().BeFalse();
    }

    [Fact]
    public void Mo_lai_can_kho_hoat_dong_va_co_nhan_su()
    {
        BranchLifecycleRules.BuildItems("reopen", Sach()).Should().HaveCount(2).And.OnlyContain(i => i.Passed);

        var thieuKho = Sach(); thieuKho.WarehouseActive = false;
        BranchLifecycleRules.BuildItems("reopen", thieuKho).Single(i => i.Key == "warehouse_active").Passed.Should().BeFalse();

        var thieuNguoi = Sach(); thieuNguoi.StaffCount = 0;
        BranchLifecycleRules.BuildItems("reopen", thieuNguoi).Single(i => i.Key == "staff").Passed.Should().BeFalse();
    }

    [Theory]
    [InlineData("close", true, "Đóng chi nhánh D7")]
    [InlineData("close", false, "Chưa đóng được chi nhánh D7")]
    [InlineData("suspend", false, "Chưa tạm ngưng được chi nhánh D7")]
    [InlineData("reopen", true, "Mở lại chi nhánh D7")]
    public void Tieu_de_hop_thoai(string hanhDong, bool duocPhep, string mong)
        => BranchLifecycleRules.Title(hanhDong, "D7", duocPhep).Should().Be(mong);

    [Theory]
    [InlineData("close", "CLOSED")]
    [InlineData("suspend", "SUSPENDED")]
    [InlineData("reopen", "ACTIVE")]
    public void Trang_thai_dich(string hanhDong, string mong)
        => BranchLifecycleRules.TargetStatus(hanhDong).Should().Be(mong);

    // ─── 3 dieu kien chuyen sang Dang hoat dong ───────────────────────────────

    [Fact]
    public void Dieu_kien_kich_hoat_thieu_nhan_su()
    {
        var items = BranchLifecycleRules.BuildActivationItems(new ActivationCounts
        {
            HasWarehouse = true, WarehouseCode = "KHO-D3", HasCatalogConfig = true, CatalogSource = "D2", StaffCount = 0
        });
        items.Should().HaveCount(3);
        items.Where(i => !i.Passed).Select(i => i.Key).Should().Equal("staff");
    }

    // ─── Gan quyen ────────────────────────────────────────────────────────────

    [Fact]
    public void Tu_gan_quyen_cho_chinh_minh_bi_tu_choi()
    {
        var id = "11111111-1111-1111-1111-111111111111";
        var r = StaffAssignmentRules.Validate(id, id.ToUpperInvariant(), 1, "bac_si", DateTime.Today, null);
        r!.Value.Code.Should().Be("SELF_ASSIGN_FORBIDDEN");
    }

    [Fact]
    public void Gan_quyen_cho_nguoi_khac_hop_le()
        => StaffAssignmentRules.Validate("a", "b", 1, "bac_si", DateTime.Today, null).Should().BeNull();

    [Fact]
    public void Vai_tro_cap_phap_nhan_chi_gan_o_cot_toan_phap_nhan()
    {
        StaffAssignmentRules.Validate("a", "b", null, "admin", DateTime.Today, null).Should().BeNull();
        StaffAssignmentRules.Validate("a", "b", 2, "admin", DateTime.Today, null)!.Value.Code.Should().Be("VALIDATION_ERROR");
    }

    [Fact]
    public void Vai_tro_chi_nhanh_khong_gan_toan_phap_nhan()
        => StaffAssignmentRules.Validate("a", "b", null, "bac_si", DateTime.Today, null)!.Value.Code.Should().Be("VALIDATION_ERROR");

    [Fact]
    public void Ngay_het_hieu_luc_truoc_ngay_bat_dau_bi_chan()
        => StaffAssignmentRules.Validate("a", "b", 1, "bac_si", new DateTime(2026, 12, 5), new DateTime(2026, 12, 1))!
            .Value.Code.Should().Be("VALIDATION_ERROR");

    [Fact]
    public void Thieu_vai_tro_bi_chan()
        => StaffAssignmentRules.Validate("a", "b", 1, " ", DateTime.Today, null)!.Value.Code.Should().Be("VALIDATION_ERROR");

    // ─── Chong leo thang dac quyen (B1) ───────────────────────────────────────

    [Fact]
    public void Khong_phai_admin_khong_duoc_gan_vai_tro_cap_phap_nhan()
        => StaffAssignmentRules.CheckGrantAuthority(new[] { "quan_ly_chi_nhanh" }, "ke_toan", false, Array.Empty<string>())!
            .Value.Code.Should().Be("ROLE_GRANT_FORBIDDEN");

    [Fact]
    public void Khong_duoc_cap_vai_tro_co_quyen_vuot_quyen_minh()
        => StaffAssignmentRules.CheckGrantAuthority(new[] { "quan_ly_chi_nhanh" }, "bac_si", false, new[] { "user.write" })!
            .Value.Code.Should().Be("ROLE_GRANT_FORBIDDEN");

    [Fact]
    public void Cap_vai_tro_la_tap_con_quyen_cua_minh_hop_le()
        => StaffAssignmentRules.CheckGrantAuthority(new[] { "quan_ly_chi_nhanh" }, "bac_si", false, Array.Empty<string>()).Should().BeNull();

    [Fact]
    public void Admin_va_super_admin_duoc_gan_vai_tro_cap_phap_nhan()
    {
        StaffAssignmentRules.CheckGrantAuthority(new[] { "admin" }, "ke_toan", false, Array.Empty<string>()).Should().BeNull();
        StaffAssignmentRules.CheckGrantAuthority(Array.Empty<string>(), "admin", true, new[] { "x" }).Should().BeNull();
    }

    // ─── Che do Tat ca chi nhanh ──────────────────────────────────────────────

    [Theory]
    [InlineData("POST", "/api/v1/billings", true)]
    [InlineData("PUT", "/api/v1/encounters/abc", true)]
    [InlineData("DELETE", "/api/v1/pharmacy/drugs/1", true)]
    [InlineData("POST", "/api/v1/stock-transfers/1/approve", false)]
    [InlineData("POST", "/api/v1/stock-transfers/1/reject", false)]
    [InlineData("POST", "/api/v1/pharmacy/approvals/5/approve", false)]
    [InlineData("POST", "/api/v1/billings/search", false)]
    [InlineData("POST", "/api/v1/billings/1/print", false)]
    [InlineData("POST", "/api/v1/billings/approve-me-not", true)]
    [InlineData("POST", "/api/v1/billings/1/disapprove", true)]
    [InlineData("POST", "/api/v1/cashier/shifts", true)]
    [InlineData("GET", "/api/v1/billings", false)]
    [InlineData("POST", "/api/v1/admin/legal-entities", false)]
    [InlineData("POST", "/api/v1/patients", false)]
    [InlineData("POST", "/api/v1/auth/login", false)]
    public void Che_do_tat_ca_chi_nhanh_chan_ghi_van_hanh(string method, string path, bool biChan)
        => AllBranchWriteGuard.IsBlocked(method, path).Should().Be(biChan);

    // ─── Cau hinh phap nhan ───────────────────────────────────────────────────

    [Fact]
    public void Cau_hinh_hop_le()
        => LegalEntityConfigRules.ValidateConfig("0123456789", 14, 2_000_000m, "CÔNG TY A").Should().BeNull();

    [Theory]
    [InlineData("123", 14, 0, "Mã số thuế phải gồm 10 hoặc 13 chữ số.")]
    [InlineData(null, -1, 0, "Hạn thanh toán công nợ phải từ 0 đến 365 ngày.")]
    [InlineData(null, 400, 0, "Hạn thanh toán công nợ phải từ 0 đến 365 ngày.")]
    [InlineData(null, 14, -5, "Mức petty cash không được âm.")]
    public void Cau_hinh_sai_bi_chan(string? mst, int ngay, int petty, string thongBao)
        => LegalEntityConfigRules.ValidateConfig(mst, ngay, petty, null).Should().Be(thongBao);

    [Theory]
    [InlineData("HD-D1", true)]
    [InlineData("HD_D1", true)]
    [InlineData("hd-d1", false)]
    [InlineData("D", false)]
    [InlineData("HD D1", false)]
    [InlineData("", false)]
    public void Tien_to_chung_tu(string prefix, bool hopLe)
        => LegalEntityConfigRules.IsValidInvoicePrefix(prefix).Should().Be(hopLe);

    [Fact]
    public void Gia_tri_hieu_luc_uu_tien_ghi_de_chi_nhanh()
    {
        LegalEntityConfigRules.EffectiveDebtDays(21, 14).Should().Be(21);
        LegalEntityConfigRules.EffectiveDebtDays(null, 14).Should().Be(14);
        LegalEntityConfigRules.EffectivePettyCash(null, 2_000_000m).Should().Be(2_000_000m);
        LegalEntityConfigRules.EffectivePettyCash(500_000m, 2_000_000m).Should().Be(500_000m);
    }

    // ─── Gan 1 nhan su vao nhieu chi nhanh (yeu cau PO) ───────────────────

    [Fact]
    public void Gan_nhieu_chi_nhanh_bo_trung_giu_thu_tu()
    {
        var (ids, err) = StaffAssignmentRules.NormalizeBranchIds(new[] { 7, 1, 7, 2 });
        err.Should().BeNull();
        ids.Should().Equal(7, 1, 2);
    }

    [Fact]
    public void Gan_nhieu_chi_nhanh_danh_sach_rong_bi_tu_choi()
    {
        StaffAssignmentRules.NormalizeBranchIds(null).Error!.Value.Message.Should().Be("Chọn ít nhất một chi nhánh.");
        StaffAssignmentRules.NormalizeBranchIds(Array.Empty<int>()).Error!.Value.Code.Should().Be("VALIDATION_ERROR");
    }

    [Fact]
    public void Gan_nhieu_chi_nhanh_id_khong_hop_le_bi_tu_choi()
        => StaffAssignmentRules.NormalizeBranchIds(new[] { 1, 0 }).Error!.Value.Code.Should().Be("VALIDATION_ERROR");

    [Fact]
    public void Gan_nhieu_chi_nhanh_vuot_gioi_han()
    {
        StaffAssignmentRules.NormalizeBranchIds(Enumerable.Range(1, StaffAssignmentRules.MaxBranchesPerRequest)).Error.Should().BeNull();
        StaffAssignmentRules.NormalizeBranchIds(Enumerable.Range(1, StaffAssignmentRules.MaxBranchesPerRequest + 1)).Error!.Value.Code
            .Should().Be("VALIDATION_ERROR");
    }

    [Fact]
    public void Gan_mot_chi_nhanh_giu_thong_bao_trung_cu()
        => StaffAssignmentRules.DuplicateMessage(1, new[] { "D1" }).Should().Be("Người dùng đã có vai trò này tại chi nhánh đã chọn.");

    [Fact]
    public void Gan_nhieu_chi_nhanh_thong_bao_neu_ro_chi_nhanh_trung()
        => StaffAssignmentRules.DuplicateMessage(3, new[] { "D1", "D7" }).Should().Contain("D1, D7");

    [Fact]
    public void Gan_nhieu_chi_nhanh_moi_chi_nhanh_deu_hop_le_voi_vai_tro_cap_chi_nhanh()
    {
        foreach (var b in new int?[] { 1, 2, 7 })
            StaffAssignmentRules.Validate("a", "b", b, "bac_si", DateTime.Today, null).Should().BeNull();
        // Vai tro cap phap nhan khong gan theo chi nhanh cu the
        StaffAssignmentRules.Validate("a", "b", 2, "ke_toan", DateTime.Today, null)!.Value.Code.Should().Be("VALIDATION_ERROR");
    }
}
