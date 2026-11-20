using FluentValidation.TestHelper;
using ProDiabHis.Application.Catalog;
using ProDiabHis.Application.Patients;
using Xunit;

namespace ProDiabHis.UnitTests.Patients;

public class PatientAddressValidatorTests
{
    // Catalog gia lap: chi ton tai tinh 79, huyen 760, xa 26743.
    private class FakeCatalog : IAdministrativeCatalog
    {
        public Task<IReadOnlyList<AdministrativeUnitDto>> GetProvincesAsync(CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<AdministrativeUnitDto>> GetDistrictsAsync(string provinceCode, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<AdministrativeUnitDto>> GetWardsAsync(string districtCode, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<WardInProvinceDto>> GetWardsByProvinceAsync(string provinceCode, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> ProvinceExistsAsync(string code, CancellationToken ct = default) => Task.FromResult(code == "79");
        public Task<bool> DistrictExistsAsync(string code, CancellationToken ct = default) => Task.FromResult(code == "760");
        public Task<bool> WardExistsAsync(string code, CancellationToken ct = default) => Task.FromResult(code == "26743");
    }

    private static readonly AddressDtoValidator V = new(new FakeCatalog());

    [Fact]
    public async Task MaVaTenHopLe_KhongLoi()
    {
        (await V.TestValidateAsync(new AddressDto("79", "760", "26743", null))).ShouldNotHaveAnyValidationErrors();
        // Du lieu cu luu ten tinh -> bo qua existence check.
        (await V.TestValidateAsync(new AddressDto("Hồ Chí Minh", null, "", null))).ShouldNotHaveAnyValidationErrors();
        (await V.TestValidateAsync(new AddressDto(null, null, null, null))).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task MaSoKhongCoTrongDanhMuc_BaoLoi()
    {
        var r = await V.TestValidateAsync(new AddressDto("99", "999", "99999", null));
        r.ShouldHaveValidationErrorFor(x => x.ProvinceCode).WithErrorMessage("Mã tỉnh/thành không hợp lệ (không có trong danh mục)");
        r.ShouldHaveValidationErrorFor(x => x.DistrictCode);
        r.ShouldHaveValidationErrorFor(x => x.WardCode);
    }

    [Fact]
    public async Task HIS018_KhongCoQuanHuyen_VanHopLe()
    {
        // Danh muc 2 cap: chi tinh + phuong/xa, district rong/null khong bao loi.
        (await V.TestValidateAsync(new AddressDto("79", null, "26743", "123 Lê Lợi"))).ShouldNotHaveAnyValidationErrors();
        (await V.TestValidateAsync(new AddressDto("79", "", "26743", "123 Lê Lợi"))).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task QuaDai_BaoLoiMaxLength()
    {
        var r = await V.TestValidateAsync(new AddressDto(new string('1', 101), null, null, null));
        r.ShouldHaveValidationErrorFor(x => x.ProvinceCode).WithErrorMessage("Mã tỉnh/thành không được vượt quá 100 ký tự");
    }

    [Fact]
    public async Task UpdateValidator_ChayRuleDiaChi()
    {
        var req = new UpdatePatientRequest("Nguyen Van A", null, null, null, null, null,
            new AddressDto("99", null, null, null), null, null, null, null);
        (await new UpdatePatientRequestValidator(new FakeCatalog()).TestValidateAsync(req))
            .ShouldHaveValidationErrorFor("Address.ProvinceCode");
    }
}
