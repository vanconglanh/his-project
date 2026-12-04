using FluentAssertions;
using ProDiabHis.Application.LegalEntities;
using ProDiabHis.Application.Pharmacy.Warehouse;
using Xunit;

namespace ProDiabHis.UnitTests.Pharmacy;

/// <summary>Phan cap phap nhan: 1 kho tong / phap nhan + chon thong tin phap nhan cho hoa don/BHYT.</summary>
public class LegalEntityRulesTests
{
    private static WarehouseLegalRow Central(int id, int? le) => new() { Id = id, IsCentral = true, LegalEntityId = le };

    [Fact]
    public void Phap_nhan_da_co_kho_tong_thi_khong_tao_them()
    {
        var existing = new[] { Central(1, 10) };
        WarehouseLegalRules.CentralExists(existing, null, 10, 10).Should().BeTrue();
    }

    [Fact]
    public void Phap_nhan_khac_duoc_tao_kho_tong_rieng()
    {
        var existing = new[] { Central(1, 10) };
        WarehouseLegalRules.CentralExists(existing, null, 20, 10).Should().BeFalse();
    }

    [Fact]
    public void Sua_chinh_kho_tong_khong_bi_coi_la_trung()
    {
        var existing = new[] { Central(1, 10) };
        WarehouseLegalRules.CentralExists(existing, 1, 10, 10).Should().BeFalse();
    }

    [Fact]
    public void Kho_tong_cu_chua_gan_phap_nhan_tinh_la_phap_nhan_chinh()
    {
        var existing = new[] { Central(1, null) };
        WarehouseLegalRules.CentralExists(existing, null, null, 10).Should().BeTrue();
        WarehouseLegalRules.CentralExists(existing, null, 10, 10).Should().BeTrue();
        WarehouseLegalRules.CentralExists(existing, null, 20, 10).Should().BeFalse();
    }

    [Fact]
    public void Chi_nhanh_chi_thay_kho_tong_cung_phap_nhan()
    {
        WarehouseLegalRules.VisibleFromBranch(Central(1, 10), 5, 10, 10).Should().BeTrue();
        WarehouseLegalRules.VisibleFromBranch(Central(2, 20), 5, 10, 10).Should().BeFalse();
        var own = new WarehouseLegalRow { Id = 3, BranchId = 5 };
        var other = new WarehouseLegalRow { Id = 4, BranchId = 6 };
        WarehouseLegalRules.VisibleFromBranch(own, 5, 10, 10).Should().BeTrue();
        WarehouseLegalRules.VisibleFromBranch(other, 5, 10, 10).Should().BeFalse();
    }

    [Fact]
    public void Hoa_don_dung_ten_MST_dia_chi_phap_nhan_va_CSKCB_chi_nhanh()
    {
        var p = LegalEntityPicker.Pick(
            new BranchOrgRow { Id = 1, ClinicId = 10, CskcbCode = "79001" },
            new LegalEntityRow { Id = 10, Name = "PN", LegalName = "Cong ty TNHH A", TaxCode = "0312345678", Address = "Q1", CskcbCode = "79000" },
            new TenantOrgRow { Name = "Tenant", CompanyName = "Cong ty cu", TaxCode = "999", Address = "Cu", CskcbCode = "70000" });
        p.LegalName.Should().Be("Cong ty TNHH A");
        p.TaxCode.Should().Be("0312345678");
        p.Address.Should().Be("Q1");
        p.CskcbCode.Should().Be("79001");
    }

    [Fact]
    public void Chi_nhanh_chua_co_CSKCB_thi_lay_phap_nhan_roi_tenant()
    {
        var tenant = new TenantOrgRow { Name = "T", TaxCode = "111", Address = "DC tenant", CskcbCode = "70000" };
        LegalEntityPicker.Pick(new BranchOrgRow { Id = 1 }, new LegalEntityRow { Id = 10, Name = "PN", CskcbCode = "79000" }, tenant)
            .CskcbCode.Should().Be("79000");
        var fallback = LegalEntityPicker.Pick(new BranchOrgRow { Id = 1 }, null, tenant);
        fallback.CskcbCode.Should().Be("70000");
        fallback.TaxCode.Should().Be("111");
        fallback.Address.Should().Be("DC tenant");
        fallback.LegalName.Should().Be("T");
    }

    [Fact]
    public void Phap_nhan_thieu_MST_thi_fallback_tenant_va_bo_khoang_trang()
    {
        var p = LegalEntityPicker.Pick(null,
            new LegalEntityRow { Id = 10, Name = "PN", LegalName = "  ", TaxCode = " " },
            new TenantOrgRow { Name = "T", CompanyName = "Cong ty T", TaxCode = "222" });
        p.LegalName.Should().Be("PN");
        p.TaxCode.Should().Be("222");
    }

    [Fact]
    public void Chi_nhanh_khong_gan_phap_nhan_dung_phap_nhan_chinh()
    {
        var all = new[] { new LegalEntityRow { Id = 10 }, new LegalEntityRow { Id = 20 } };
        LegalEntityPicker.ForBranch(new BranchOrgRow { Id = 1, ClinicId = 20 }, all, 10)!.Id.Should().Be(20);
        LegalEntityPicker.ForBranch(new BranchOrgRow { Id = 1 }, all, 10)!.Id.Should().Be(10);
    }
}
