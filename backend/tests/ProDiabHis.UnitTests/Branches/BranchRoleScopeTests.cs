using FluentAssertions;
using ProDiabHis.Application.BranchAdmin;
using Xunit;
using Row = ProDiabHis.Application.BranchAdmin.BranchRoleScopeRules.AssignmentRow;

namespace ProDiabHis.UnitTests.Branches;

/// <summary>35_review_r1 (doc lap) M1: vai tro gan theo chi nhanh chi co hieu luc tai chi nhanh do.</summary>
public class BranchRoleScopeTests
{
    private const string LeTan = "role-le-tan";
    private const string BacSi = "role-bac-si";
    private const int Main = 1, D1 = 2;

    [Fact]
    public void Bac_si_chi_gan_o_D1_bi_loai_khi_lam_viec_tai_MAIN()
    {
        var rows = new[] { new Row(LeTan, Main, true, true), new Row(BacSi, D1, true, true) };
        BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { LeTan, BacSi }, rows, Main)
            .Should().BeEquivalentTo(new[] { BacSi });
    }

    [Fact]
    public void Tai_D1_bac_si_co_hieu_luc_le_tan_bi_loai()
    {
        var rows = new[] { new Row(LeTan, Main, true, true), new Row(BacSi, D1, true, true) };
        BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { LeTan, BacSi }, rows, D1)
            .Should().BeEquivalentTo(new[] { LeTan });
    }

    [Fact]
    public void Vai_tro_toan_phap_nhan_branch_null_giu_o_moi_chi_nhanh()
        => BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { "ke-toan" }, new[] { new Row("ke-toan", null, true, true) }, D1)
            .Should().BeEmpty();

    [Fact]
    public void Vai_tro_khong_co_dong_nao_tren_ma_tran_giu_nguyen()
        => BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { LeTan }, Array.Empty<Row>(), D1).Should().BeEmpty();

    [Theory]
    [InlineData(false, true)]   // dong da go (is_active = 0)
    [InlineData(true, false)]   // het han / chua toi ngay bat dau
    public void Dong_gan_tai_chi_nhanh_khong_hieu_luc_thi_loai(bool isActive, bool effective)
        => BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { BacSi }, new[] { new Row(BacSi, D1, isActive, effective) }, D1)
            .Should().BeEquivalentTo(new[] { BacSi });

    [Fact]
    public void Quyen_con_lai_la_giao_token_va_vai_tro_hieu_luc()
        => BranchRoleScopeRules.EffectivePermissions(
                new[] { "patient.read", "prescription.create", "billing.create" },
                new[] { "patient.read", "billing.create", "report.view" })
            .Should().BeEquivalentTo(new[] { "patient.read", "billing.create" });
}
