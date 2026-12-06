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
    [InlineData(true, 0, true)]    // het han / go, khong con dong nao tai chi nhanh → go user_branches
    [InlineData(true, 1, false)]   // con dong hieu luc khac tai chi nhanh → giu
    [InlineData(false, 0, false)]  // go dong tuong lai → chua tung mo chi nhanh, khong dung user_branches co san
    public void Go_quyen_vao_chi_nhanh(bool tookEffect, int remaining, bool expected)
        => StaffAssignmentRules.ShouldReleaseUserBranch(tookEffect, remaining).Should().Be(expected);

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
