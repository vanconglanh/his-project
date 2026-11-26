using FluentAssertions;
using ProDiabHis.Application.CLS;
using Xunit;

namespace ProDiabHis.UnitTests.CLS;

public class ClsOrderSheetRulesTests
{
    private static readonly DateOnly Today = new(2026, 11, 25);

    [Theory]
    [InlineData("ordered", false, null, null, true)]
    [InlineData("ordered", false, "OPEN", "UNPAID", true)]
    [InlineData("ordered", false, "SUBMITTED", "UNPAID", false)]
    [InlineData("ordered", false, "OPEN", "PAID", false)]
    [InlineData("ordered", false, "OPEN", "WAIVED", false)]
    [InlineData("ordered", true, "OPEN", "UNPAID", false)]
    [InlineData("done", false, null, null, false)]
    [InlineData("sample_taken", false, "OPEN", "UNPAID", false)]
    public void Chi_sua_duoc_dich_vu_chua_thuc_hien_chua_thu_tien(string status, bool hasResult, string? round, string? pay, bool editable)
        => (ClsOrderSheetRules.LockReason(status, hasResult, round, pay) is null).Should().Be(editable);

    [Theory]
    [InlineData("OPEN", "UNPAID", true)]
    [InlineData("OPEN", "PAID", false)]
    [InlineData("SUBMITTED", "UNPAID", false)]
    [InlineData("CANCELLED", "UNPAID", false)]
    public void Chi_them_vao_dot_dang_mo_chua_thu(string status, string pay, bool ok)
        => ClsOrderSheetRules.CanReuseRound(status, pay).Should().Be(ok);

    [Fact]
    public void Tat_hen_tai_kham_thi_khong_cho_chon_luot_tai_kham()
    {
        var r = ClsOrderSheetRules.ValidatePlan(new SheetPlanRequest("FOLLOW_UP", null), false, Today);
        r.ErrorCode.Should().Be("FOLLOW_UP_DISABLED");
        r.ErrorMessage.Should().Be("Hẹn tái khám đang tắt. Bật Hẹn tái khám ở tab Tái khám trước.");
        ClsOrderSheetRules.ValidatePlan(new SheetPlanRequest("FOLLOW_UP", null), true, Today).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Ngay_rieng_phai_co_va_sau_hom_nay()
    {
        ClsOrderSheetRules.ValidatePlan(new SheetPlanRequest("DATE", null), true, Today).IsSuccess.Should().BeFalse();
        ClsOrderSheetRules.ValidatePlan(new SheetPlanRequest("DATE", Today), true, Today).IsSuccess.Should().BeFalse();
        ClsOrderSheetRules.ValidatePlan(new SheetPlanRequest("DATE", Today.AddDays(1)), false, Today).IsSuccess.Should().BeTrue();
        ClsOrderSheetRules.ValidatePlan(new SheetPlanRequest("X", Today.AddDays(1)), true, Today).IsSuccess.Should().BeFalse();
    }

    [Theory]
    [InlineData("LAB", null, "LAB")]
    [InlineData("RAD", "XRAY", "XRAY")]
    [InlineData("RAD", "ecg", "ECG")]
    [InlineData("RAD", "US", "IMAGING")]
    [InlineData("RAD", null, "IMAGING")]
    public void Nhom_danh_muc(string kind, string? modality, string key)
        => ClsOrderSheetRules.Group(kind, modality).Key.Should().Be(key);

    [Fact]
    public void So_khop_ten_bo_qua_hoa_thuong_va_khoang_trang()
        => ClsOrderSheetRules.NormalizeName("  Siêu  Âm Bụng ").Should().Be(ClsOrderSheetRules.NormalizeName("siêu âm bụng"));
}
