using ProDiabHis.Application.Encounters;
using Xunit;

namespace ProDiabHis.UnitTests.Encounters;

// HIS-002: bac si chi xem luot kham cua minh (enforce o backend); admin/le tan/dieu duong khong bi gioi han.
public class EncounterDoctorScopeTests
{
    [Fact]
    public void BacSi_BiGioiHan() =>
        Assert.True(EncounterDoctorScope.IsDoctorOnly(new[] { "bac_si" }, new[] { "Bác sĩ" }));

    [Fact]
    public void BacSiKiemAdmin_KhongGioiHan() =>
        Assert.False(EncounterDoctorScope.IsDoctorOnly(new[] { "bac_si", "admin" }, new[] { "Bác sĩ", "Quản trị viên" }));

    [Fact]
    public void AdminTheoTenRole_KhongGioiHan() =>
        Assert.False(EncounterDoctorScope.IsDoctorOnly(new[] { "bac_si" }, new[] { "Quản trị viên" }));

    [Theory]
    [InlineData("le_tan")]
    [InlineData("dieu_duong")]
    [InlineData("ke_toan")]
    public void RoleKhac_KhongGioiHan(string role) =>
        Assert.False(EncounterDoctorScope.IsDoctorOnly(new[] { role }, Array.Empty<string>()));
}
