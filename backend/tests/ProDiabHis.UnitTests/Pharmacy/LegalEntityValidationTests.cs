using FluentAssertions;
using ProDiabHis.Application.LegalEntities;
using Xunit;

namespace ProDiabHis.UnitTests.Pharmacy;

/// <summary>Phap nhan: validate MST/email va dieu kien ngung hoat dong.</summary>
public class LegalEntityValidationTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("0123456789", true)]
    [InlineData("0123456789013", true)]
    [InlineData("0123456789-013", true)]
    [InlineData("012345678", false)]
    [InlineData("01234567890", false)]
    [InlineData("01234ABC89", false)]
    public void Kiem_tra_dinh_dang_MST(string? mst, bool hopLe)
        => LegalEntityRules.IsValidTaxCode(mst).Should().Be(hopLe);

    [Theory]
    [InlineData(null, true)]
    [InlineData("ketoan@phongkham.vn", true)]
    [InlineData("khong-phai-email", false)]
    [InlineData("a b@x.vn", false)]
    public void Kiem_tra_dinh_dang_email(string? email, bool hopLe)
        => LegalEntityRules.IsValidEmail(email).Should().Be(hopLe);

    [Fact]
    public void Phap_nhan_chinh_khong_duoc_ngung() => LegalEntityRules.CheckDeactivate(true, 0).Should().NotBeNull();

    [Fact]
    public void Con_chi_nhanh_active_khong_duoc_ngung() => LegalEntityRules.CheckDeactivate(false, 2).Should().Contain("2 chi nhánh");

    [Fact]
    public void Phap_nhan_trong_duoc_ngung() => LegalEntityRules.CheckDeactivate(false, 0).Should().BeNull();

    [Fact]
    public void Dem_chi_nhanh_active_chi_theo_co_is_active_khong_theo_status()
    {
        // UAT R5 BUG-1: chi nhanh DRAFT da tat is_active khong duoc chan ngung phap nhan.
        LegalEntityRules.ActiveBranchPredicate.Should().Be("is_active = 1");
        LegalEntityRules.ActiveBranchPredicate.Should().NotContain("status");
    }
}
