using FluentAssertions;
using ProDiabHis.Application.BranchAdmin;
using Xunit;
using Row = ProDiabHis.Application.BranchAdmin.BranchRoleScopeRules.AssignmentRow;

namespace ProDiabHis.UnitTests.Branches;

/// <summary>
/// 35_review_r1 (doc lap) M1: vai tro do ma tran cap theo chi nhanh chi co hieu luc tai chi nhanh do; vai tro co nguon khac
/// (man Quan ly nguoi dung, backfill 9303/9304) hoac chi con dong da go/het han khong bi gioi han.
/// </summary>
public class BranchRoleScopeTests
{
    private const string LeTan = "role-le-tan";
    private const string BacSi = "role-bac-si";
    private const int Main = 1, D1 = 2, D7 = 3;

    // Dong do ma tran cap (granted_at + source MATRIX) / dong backfill hoac vai tro co san (khong so huu).
    private static Row Owned(string role, int? branch, bool isActive = true, bool effective = true) => new(role, branch, isActive, effective, true);
    private static Row NotOwned(string role, int? branch, bool isActive = true, bool effective = true) => new(role, branch, isActive, effective, false);

    [Fact]
    public void Bac_si_chi_gan_o_D1_bi_loai_khi_lam_viec_tai_MAIN()
    {
        var rows = new[] { Owned(LeTan, Main), Owned(BacSi, D1) };
        BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { LeTan, BacSi }, rows, Main)
            .Should().BeEquivalentTo(new[] { BacSi });
    }

    [Fact]
    public void Tai_D1_bac_si_co_hieu_luc_le_tan_bi_loai()
    {
        var rows = new[] { Owned(LeTan, Main), Owned(BacSi, D1) };
        BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { LeTan, BacSi }, rows, D1)
            .Should().BeEquivalentTo(new[] { LeTan });
    }

    [Fact]
    public void Vai_tro_toan_phap_nhan_branch_null_giu_o_moi_chi_nhanh()
        => BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { "ke-toan" }, new[] { Owned("ke-toan", null) }, D1)
            .Should().BeEmpty();

    [Fact]
    public void Vai_tro_khong_co_dong_nao_tren_ma_tran_giu_nguyen()
        => BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { LeTan }, Array.Empty<Row>(), D1).Should().BeEmpty();

    [Fact]
    public void Dong_so_huu_con_active_nhung_het_han_hoac_chua_toi_ngay_thi_loai()
        => BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { BacSi }, new[] { Owned(BacSi, D1, true, false) }, D1)
            .Should().BeEquivalentTo(new[] { BacSi });

    // ─── Kich ban 1 (review): user cu (backfill) duoc them vao D7 o man Quan ly nguoi dung → khong mat quyen ───
    [Fact]
    public void User_backfill_them_chi_nhanh_D7_o_Quan_ly_nguoi_dung_van_giu_vai_tro()
        => BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { BacSi, LeTan },
                new[] { NotOwned(BacSi, Main), NotOwned(LeTan, Main) }, D7)
            .Should().BeEmpty();

    // ─── Kich ban 2 (review): vai tro co san, gan them D1 tren ma tran (granted_at NULL) roi go / het han ───
    [Theory]
    [InlineData(false, true)]   // dong D1 da go (is_active = 0)
    [InlineData(true, false)]   // dong D1 het han (job chua chay)
    [InlineData(false, false)]  // dong D1 het han, job da ngung
    public void Go_hoac_het_han_dong_khong_so_huu_khong_lam_mat_vai_tro_o_chi_nhanh_khac(bool isActive, bool effective)
    {
        var rows = new[] { NotOwned(BacSi, D1, isActive, effective) };
        BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { BacSi }, rows, Main).Should().BeEmpty();
        BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { BacSi }, rows, D7).Should().BeEmpty();
    }

    [Fact]
    public void Dong_so_huu_da_go_con_vai_tro_tu_nguon_khac_thi_khong_gioi_han()
        => BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { BacSi }, new[] { Owned(BacSi, D1, isActive: false) }, Main)
            .Should().BeEmpty();

    // ─── Kich ban 3 (review): user cu (backfill) va user moi (khong co dong) xu ly giong nhau ───
    [Fact]
    public void User_backfill_va_user_moi_cung_ket_qua()
    {
        var backfill = BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { BacSi }, new[] { NotOwned(BacSi, Main) }, D7);
        var fresh = BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { BacSi }, Array.Empty<Row>(), D7);
        backfill.Should().BeEquivalentTo(fresh);
        backfill.Should().BeEmpty();
    }

    [Fact]
    public void Vai_tro_bi_gioi_han_van_hieu_luc_qua_dong_backfill_tai_chi_nhanh_dang_lam_viec()
    {
        // Backfill Bac si @MAIN; ma tran cap them @D1 (so huu) → giu o MAIN, D1; loai o D7.
        var rows = new[] { NotOwned(BacSi, Main), Owned(BacSi, D1) };
        BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { BacSi }, rows, Main).Should().BeEmpty();
        BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { BacSi }, rows, D1).Should().BeEmpty();
        BranchRoleScopeRules.RolesNotEffectiveAtBranch(new[] { BacSi }, rows, D7).Should().BeEquivalentTo(new[] { BacSi });
    }

    [Fact]
    public void Quyen_con_lai_la_giao_token_va_vai_tro_hieu_luc()
        => BranchRoleScopeRules.EffectivePermissions(
                new[] { "patient.read", "prescription.create", "billing.create" },
                new[] { "patient.read", "billing.create", "report.view" })
            .Should().BeEquivalentTo(new[] { "patient.read", "billing.create" });
}
