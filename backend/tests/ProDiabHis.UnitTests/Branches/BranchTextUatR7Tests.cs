using System.Text;
using FluentAssertions;
using ProDiabHis.Application.Branches;
using Xunit;

namespace ProDiabHis.UnitTests.Branches;

/// <summary>UAT vong 7 ticket #35 (BUG-R7-1): ten chi nhanh luu dang NFD phai duoc chuan hoa NFC.</summary>
public class BranchTextUatR7Tests
{
    private const string D7Name = "PHÒNG KHÁM NỘI TỔNG HỢP THUỘC CHI NHÁNH QUẬN 7";

    [Fact]
    public void Ten_NFD_duoc_chuyen_sang_NFC()
    {
        var nfd = D7Name.Normalize(NormalizationForm.FormD);
        nfd.Length.Should().BeGreaterThan(D7Name.Length);

        var result = BranchText.Nfc(nfd);

        result.Should().Be(D7Name);
        result!.IsNormalized(NormalizationForm.FormC).Should().BeTrue();
    }

    [Fact]
    public void Ten_NFD_sau_chuan_hoa_tim_duoc_bang_tu_khoa_NFC()
        => BranchText.Nfc(D7Name.Normalize(NormalizationForm.FormD))!
            .Contains("QUẬN 7", StringComparison.Ordinal).Should().BeTrue();

    [Fact]
    public void Ten_da_NFC_giu_nguyen()
        => BranchText.Nfc(D7Name).Should().BeSameAs(D7Name);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Null_hoac_rong_giu_nguyen(string? value)
        => BranchText.Nfc(value).Should().Be(value);

    [Fact]
    public void Ten_khong_dau_giu_nguyen()
        => BranchText.Nfc("QA R3 Branch 01").Should().Be("QA R3 Branch 01");
}
