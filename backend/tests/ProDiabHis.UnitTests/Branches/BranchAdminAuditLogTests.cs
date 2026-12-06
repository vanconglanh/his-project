using FluentAssertions;
using ProDiabHis.Application.BranchAdmin;
using ProDiabHis.Application.Common;
using Xunit;

namespace ProDiabHis.UnitTests.Branches;

/// <summary>Review doc lap r1 ticket #35: phan trang nhat ky (M1), ghi truy cap o che do Tat ca chi nhanh (M2).</summary>
public class BranchAdminAuditLogTests
{
    // ─── M1: phan trang nhat ky ─────────────────────────────────────────────────────────
    [Theory]
    [InlineData(1, 20, 1, 20)]
    [InlineData(0, 0, 1, 1)]
    [InlineData(-5, -1, 1, 1)]
    [InlineData(3, 1000, 3, 200)]
    public void Chuan_hoa_trang_nhat_ky(int page, int size, int expPage, int expSize)
        => AdminLogPaging.Normalize(page, size).Should().Be((expPage, expSize));

    [Theory]
    [InlineData(1, 20, 0)]
    [InlineData(2, 20, 20)]
    [InlineData(5, 50, 200)]
    public void Offset_nhat_ky(int page, int size, int expected)
        => AdminLogPaging.Offset(page, size).Should().Be(expected);

    [Theory]
    [InlineData(0, 20, 0)]
    [InlineData(20, 20, 1)]
    [InlineData(21, 20, 2)]   // 21 dong → 2 trang → DataTable hien nut phan trang (total_pages > 1)
    [InlineData(45, 20, 3)]
    public void Tong_so_trang_nhat_ky(int total, int size, int expectedPages)
        => PagedResult<AdminChangeLogDto>.Create(new List<AdminChangeLogDto>(), 1, size, total).TotalPages.Should().Be(expectedPages);

    // ─── M2: nhat ky truy cap ho so lien chi nhanh ─────────────────────────────────────
    [Fact]
    public void Chi_nhanh_cu_the_xem_chi_nhanh_khac_thi_ghi()
        => CrossBranchAccessRules.Decide(1, new[] { 1 }, 2)
            .Should().Be((true, (int?)1, CrossBranchAccessRules.DefaultScopeNote));

    [Fact]
    public void Chi_nhanh_cu_the_xem_chinh_chi_nhanh_thi_khong_ghi()
        => CrossBranchAccessRules.Decide(1, new[] { 1, 2 }, 1).ShouldLog.Should().BeFalse();

    [Fact]
    public void Che_do_tat_ca_xem_chi_nhanh_ngoai_pham_vi_gan_thi_ghi_voi_viewer_null()
        => CrossBranchAccessRules.Decide(0, new[] { 1, 2 }, 3)
            .Should().Be((true, (int?)null, CrossBranchAccessRules.AllBranchesScopeNote));

    [Fact]
    public void Che_do_tat_ca_xem_chi_nhanh_duoc_gan_thi_khong_ghi()
        => CrossBranchAccessRules.Decide(0, new[] { 1, 2 }, 2).ShouldLog.Should().BeFalse();

    [Fact]
    public void Che_do_tat_ca_khong_duoc_gan_chi_nhanh_nao_thi_luon_ghi()
        => CrossBranchAccessRules.Decide(0, Array.Empty<int>(), 5).ShouldLog.Should().BeTrue();
}
