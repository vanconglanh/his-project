using FluentAssertions;
using ProDiabHis.Application.Pharmacy.Prescriptions;
using Xunit;

namespace ProDiabHis.UnitTests.Pharmacy;

public class SavePrescriptionTests
{
    private static SavePrescriptionItem Item(string? drugId = "d1", string? name = null, decimal m = 1, decimal n = 1, decimal a = 1,
        int days = 5, decimal qty = 0, bool manual = false) =>
        new(drugId, name, "Viên", "Viên", m, n, a, 0, "Uống sau ăn", null, days, qty, manual);

    private static SavePrescriptionCommand Cmd(Guid? id, int? version, params SavePrescriptionItem[] items) =>
        new(id, new SavePrescriptionRequest(Guid.NewGuid(), null, null, 5, version, items));

    [Theory]
    [InlineData(false, 99, 15)]
    [InlineData(true, 20, 20)]
    public void SoLuong_TuTinh_TruKhiSuaTay(bool manual, int sent, int expected) =>
        PrescriptionSaveRules.Quantity(Item(qty: sent, manual: manual)).Should().Be(expected);

    [Fact]
    public void SoLuong_KhongCoLieu_GiuSoNhapTay() =>
        PrescriptionSaveRules.Quantity(Item(m: 0, n: 0, a: 0, qty: 3)).Should().Be(3);

    [Theory]
    [InlineData("IV", "uong", null, "IV")]
    [InlineData(null, "tiem_duoi_da", "Uống sau ăn", "SC")]
    [InlineData(null, null, "Uống sau ăn no", "ORAL")]
    [InlineData(null, null, "Sau ăn", "")]
    [InlineData("", "", null, "")]
    public void DuongDung_KhongMacDinhUong(string? sent, string? catalog, string? usage, string expected) =>
        PrescriptionSaveRules.Route(sent, catalog, usage).Should().Be(expected);

    [Fact]
    public void Validator_ChapNhanThuocNgoaiDanhMuc_CoTen()
    {
        var v = new SavePrescriptionCommandValidator();
        v.Validate(Cmd(null, null, Item(null, "Men vi sinh"))).IsValid.Should().BeTrue();
        v.Validate(Cmd(null, null, Item(null, " "))).IsValid.Should().BeFalse();
        v.Validate(Cmd(null, null)).IsValid.Should().BeTrue("xoa het thuoc roi luu la hop le");
    }

    [Fact]
    public void Validator_SuaToaCu_BatBuocPhienBan()
    {
        var v = new SavePrescriptionCommandValidator();
        v.Validate(Cmd(Guid.NewGuid(), null, Item())).IsValid.Should().BeFalse();
        v.Validate(Cmd(Guid.NewGuid(), 0, Item())).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validator_ChanSoNgayVaLieuSai()
    {
        var v = new SavePrescriptionCommandValidator();
        v.Validate(Cmd(null, null, Item(days: 0))).IsValid.Should().BeFalse();
        v.Validate(Cmd(null, null, Item(m: -1))).IsValid.Should().BeFalse();
    }

    [Fact]
    public void LieuDangChu_GiuSoLe() =>
        PrescriptionSaveRules.DosageText(Item(m: 0.5m)).Should().Be("0.5-1-1-0");
}
