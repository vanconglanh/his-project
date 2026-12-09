using FluentAssertions;
using ProDiabHis.Application.BranchAdmin;
using Xunit;

namespace ProDiabHis.UnitTests.Branches;

/// <summary>Sua loi review r1 ticket #35: hieu luc vai tro (B1), vong doi activate (M1), pham vi chi nhanh (M2),
/// PATCH cau hinh phap nhan (M3), chan go admin cuoi cung (M5).</summary>
public class BranchAdminReviewR1Tests
{
    private static readonly DateTime Today = new(2026, 12, 5);

    // ─── B1: chi dong co hieu luc hom nay moi cap user_roles ───────────────────────────
    [Theory]
    [InlineData(0, null, true)]     // bat dau hom nay, khong thoi han
    [InlineData(-10, 0, true)]      // het han dung hom nay → van hieu luc
    [InlineData(1, null, false)]    // bat dau ngay mai → chua cap
    [InlineData(-10, -1, false)]    // het han hom qua → thu hoi
    public void Hieu_luc_vai_tro(int startOffset, int? endOffset, bool expected)
        => StaffAssignmentRules.IsEffective(Today.AddDays(startOffset), endOffset.HasValue ? Today.AddDays(endOffset.Value) : null, Today)
            .Should().Be(expected);

    // ─── Review r1 (ban 2) M1: hieu luc gan quyen ap vao user_branches ──────────────────────
    [Theory]
    [InlineData(0, true)]
    [InlineData(-3, true)]
    [InlineData(1, false)]     // ngay bat dau tuong lai → chua tung mo chi nhanh
    public void Dong_gan_da_tung_co_hieu_luc(int startOffset, bool expected)
        => StaffAssignmentRules.HasTakenEffect(Today.AddDays(startOffset), Today).Should().Be(expected);

    [Theory]
    [InlineData(true, 0, true)]    // dong da mo user_branches, khong con dong nao tai chi nhanh → go user_branches
    [InlineData(true, 1, false)]   // con dong hieu luc khac tai chi nhanh → giu (chuyen so huu)
    [InlineData(false, 0, false)]  // dong khong mo user_branches (tuong lai / chi nhanh co san) → khong dung user_branches
    public void Go_quyen_vao_chi_nhanh(bool openedBranch, int remaining, bool expected)
        => StaffAssignmentRules.ShouldReleaseUserBranch(openedBranch, remaining).Should().Be(expected);

    // ─── 35_review_r1 M1: so huu user_branches ──────────────────────────────────────────────
    [Theory]
    [InlineData(true, false, true)]    // dong gan INSERT / khoi phuc user_branches → bang gan mo
    [InlineData(false, true, true)]    // dong gan khac tai chi nhanh da mo → cung so huu
    [InlineData(false, false, false)]  // user_branches co san tu man Quan ly nguoi dung → khong danh dau
    public void Danh_dau_mo_chi_nhanh(bool insertedOrRestored, bool owned, bool expected)
        => StaffAssignmentRules.ShouldMarkBranchOpened(insertedOrRestored, owned).Should().Be(expected);

    [Fact]
    public void Het_han_vai_tro_tam_thoi_khong_xoa_chi_nhanh_co_san_tu_man_quan_ly_nguoi_dung()
    {
        // Kich ban review: user da co user_branches B tu man Quan ly nguoi dung, duoc gan vai tro tam thoi tai B.
        // Luc gan: user_branches da ton tai (khong INSERT/khoi phuc), chua dong nao so huu → khong danh dau.
        var opened = StaffAssignmentRules.ShouldMarkBranchOpened(insertedOrRestored: false, alreadyOwnedByAssignments: false);
        opened.Should().BeFalse();
        // Het han, khong con dong hieu luc tai B → van KHONG go user_branches B.
        StaffAssignmentRules.ShouldReleaseUserBranch(opened, 0).Should().BeFalse();
    }

    // ─── 35_review_r1 M2 (phuong an b): chan gan cho user co chi nhanh ngoai pham vi ─────────
    [Fact]
    public void Quan_tri_chi_nhanh_khong_gan_duoc_user_co_chi_nhanh_ngoai_pham_vi()
        => StaffAssignmentRules.CheckTargetUserScope(false, new[] { 2 }, new[] { 2, 3 })!.Value.Code
            .Should().Be("TARGET_USER_OUT_OF_SCOPE");

    [Theory]
    [InlineData(false, new[] { 2, 3 }, new[] { 2 })]  // moi chi nhanh cua user deu trong pham vi
    [InlineData(false, new[] { 2 }, new int[0])]       // user chua thuoc chi nhanh nao
    [InlineData(true, new int[0], new[] { 5, 6 })]     // admin khong bi gioi han
    public void Gan_cho_user_trong_pham_vi_hop_le(bool isAdmin, int[] allowed, int[] target)
        => StaffAssignmentRules.CheckTargetUserScope(isAdmin, allowed, target).Should().BeNull();

    // ─── Loi QC 07/12 + PO Lark 09/12: quan tri toan phap nhan gan duoc xuong MOI chi nhanh cua tenant ─────
    // MAIN = 1, D1 = 2, D7 = 3; chi nhanh 9 thuoc phap nhan khac. Nguoi gan chi thuoc MAIN.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(9)]
    public void Quan_tri_toan_phap_nhan_gan_duoc_moi_chi_nhanh(int branchId)
        => StaffAssignmentRules.CanGrantAtBranch(true, false, new[] { 1 }, branchId).Should().BeTrue();

    [Fact]
    public void Quan_tri_khong_thuoc_chi_nhanh_nao_van_gan_duoc()
        => StaffAssignmentRules.CanGrantAtBranch(true, false, new int[0], 3).Should().BeTrue();

    [Fact]
    public void Khong_phai_quan_tri_chi_gan_trong_chi_nhanh_cua_minh()
    {
        StaffAssignmentRules.CanGrantAtBranch(false, false, new[] { 1 }, 2).Should().BeFalse();
        StaffAssignmentRules.CanGrantAtBranch(false, false, new[] { 1 }, 1).Should().BeTrue();
    }

    [Fact]
    public void Che_do_tat_ca_chi_nhanh_khong_bi_chan()
        => StaffAssignmentRules.CanGrantAtBranch(false, true, new int[0], 9).Should().BeTrue();

    [Theory]
    [InlineData(new[] { "admin" }, true)]
    [InlineData(new[] { "SUPER_ADMIN" }, true)]
    [InlineData(new[] { "quan_ly_chi_nhanh" }, false)]
    public void Nhan_dien_admin(string[] roles, bool expected)
        => StaffAssignmentRules.IsAdmin(roles).Should().Be(expected);

    // PO Lark 09/12: nhan dien quan tri theo ten vai tro giong JWT is_super_admin.
    [Theory]
    [InlineData("quan_tri_phap_nhan", "Quản trị viên toàn pháp nhân", true)]
    [InlineData("custom_admin", "Quan tri cap phap nhan", true)]
    [InlineData("admin", "Quản trị viên", true)]
    [InlineData("bac_si", "Bác sĩ", false)]
    [InlineData("nhan_su_chi_nhanh", "Nhân sự chi nhánh", false)]
    public void Nhan_dien_admin_theo_ma_va_ten(string code, string name, bool expected)
        => StaffAssignmentRules.IsAdmin(new[] { code }, new[] { name }).Should().Be(expected);

    [Fact]
    public void Quan_tri_theo_ten_gan_duoc_vai_tro_cap_phap_nhan()
        => StaffAssignmentRules.CheckGrantAuthority(new[] { "quan_tri_phap_nhan" }, "ke_toan",
            StaffAssignmentRules.IsAdmin(new[] { "quan_tri_phap_nhan" }, new[] { "Quản trị viên toàn pháp nhân" }),
            new[] { "x" }).Should().BeNull();

    // ─── Review r1 (ban 2) M2: khong xoa vai tro co tu nguon khac ───────────────────────────
    [Theory]
    [InlineData(1, false, true)]   // INSERT IGNORE chen that → bang gan cap
    [InlineData(0, true, true)]    // vai tro da do dong gan khac cap → cung so huu
    [InlineData(0, false, false)]  // vai tro co san tu man Quan ly nguoi dung → khong danh dau
    public void Danh_dau_granted(int inserted, bool owned, bool expected)
        => StaffAssignmentRules.ShouldMarkGranted(inserted, owned).Should().Be(expected);

    [Theory]
    [InlineData(true, 0, true)]    // chinh bang gan cap, khong con dong hieu luc → thu hoi
    [InlineData(true, 1, false)]   // con dong hieu luc cung vai tro → giu (chuyen so huu)
    [InlineData(false, 0, false)]  // dong chua cap (tuong lai / vai tro tu nguon khac) → khong dung user_roles
    public void Thu_hoi_user_roles(bool granted, int otherEffective, bool expected)
        => StaffAssignmentRules.ShouldRemoveUserRole(granted, otherEffective).Should().Be(expected);

    // ─── M5: khong go admin cuoi cung ───────────────────────────────────────────────
    [Fact]
    public void Go_admin_cuoi_cung_bi_chan()
        => StaffAssignmentRules.CheckLastAdmin("admin", true, 0)!.Value.Code.Should().Be("LAST_ADMIN_FORBIDDEN");

    [Theory]
    [InlineData("admin", true, 1)]     // con admin khac
    [InlineData("admin", false, 0)]    // con dong gan khac → khong xoa user_roles
    [InlineData("le_tan", true, 0)]    // khong phai admin
    public void Go_vai_tro_hop_le(string role, bool willRemove, int others)
        => StaffAssignmentRules.CheckLastAdmin(role, willRemove, others).Should().BeNull();

    // ─── M1: activate chi cho chi nhanh Chuan bi; PATCH status khong bat lai chi nhanh Dong/Tam ngung ──
    [Theory]
    [InlineData((string?)null)]
    [InlineData("DRAFT")]
    [InlineData("CONFIGURING")]
    [InlineData("READY_CHECK")]
    [InlineData("ACTIVE")]
    public void Activate_cho_phep(string? status)
        => BranchLifecycleRules.CheckActivate(status).Should().BeNull();

    [Theory]
    [InlineData("CLOSED", "BRANCH_CLOSED_CANNOT_REOPEN")]
    [InlineData("SUSPENDED", "BRANCH_INVALID_TRANSITION")]
    public void Activate_bi_chan(string status, string code)
        => BranchLifecycleRules.CheckActivate(status)!.Value.Code.Should().Be(code);

    [Theory]
    [InlineData("CLOSED", true, false)]
    [InlineData("SUSPENDED", true, false)]
    [InlineData("CLOSED", false, true)]   // tat is_active cho chi nhanh da dong: vo hai
    [InlineData("ACTIVE", true, true)]
    [InlineData(null, true, true)]
    public void Patch_status(string? status, bool isActive, bool allowed)
        => (BranchLifecycleRules.CheckSetActiveFlag(status, isActive) == null).Should().Be(allowed);

    // ─── M2: thao tac theo chi nhanh trong body phai nam trong pham vi ─────────────────────
    [Theory]
    [InlineData(false, false, 7, false)]  // chi duoc D1 → D7 bi chan
    [InlineData(false, false, 1, true)]
    [InlineData(true, false, 7, true)]    // co branch.cross_view
    [InlineData(false, true, 7, true)]    // che do Tat ca chi nhanh
    public void Pham_vi_chi_nhanh(bool crossView, bool ignore, int branchId, bool expected)
        => BranchAdminScope.CanAccess(crossView, ignore, new[] { 1 }, branchId).Should().Be(expected);

    // ─── M3: PATCH cau hinh phap nhan ───────────────────────────────────────────────
    [Theory]
    [InlineData(null, "0101234567", "0101234567")]  // khong gui → giu nguyen MST
    [InlineData("", "0101234567", null)]            // chuoi rong → xoa
    [InlineData("   ", "X", null)]
    [InlineData(" 0109999999 ", "0101234567", "0109999999")]
    public void Patch_truong_chuoi(string? incoming, string? current, string? expected)
        => LegalEntityConfigRules.Patch(incoming, current).Should().Be(expected);
}
