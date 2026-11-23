using FluentAssertions;
using FluentValidation.TestHelper;
using ProDiabHis.Application.Patients;
using Xunit;

namespace ProDiabHis.UnitTests.Patients;

/// <summary>BM-91: nguồn khách + chi tiết nguồn.</summary>
public class PatientCustomerSourceValidatorTests
{
    private static CreatePatientRequest Create(string? src, string? detail) => new(
        "Nguyen Van Test", "MALE", new DateOnly(1990, 5, 20), null, null, null, null,
        null, null, null, null, null, CustomerSource: src, CustomerSourceDetail: detail);

    private static UpdatePatientRequest Update(string? src, string? detail) => new(
        "Nguyen Van Test", "MALE", new DateOnly(1990, 5, 20), null, null, null, null,
        null, null, null, null, CustomerSource: src, CustomerSourceDetail: detail);

    [Theory]
    [InlineData("WALK_IN", null)]
    [InlineData("MKT", null)]
    [InlineData("REFERRAL", "BS Minh")]
    [InlineData("B2B", "Cong ty ABC")]
    [InlineData(null, null)]
    public void Create_Valid_Combinations_Pass(string? s, string? d) =>
        new CreatePatientRequestValidator().TestValidate(Create(s, d)).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Create_Malformed_Source_Rejected() =>
        new CreatePatientRequestValidator().TestValidate(Create("nguồn lạ!", null))
            .ShouldHaveValidationErrorFor(x => x.CustomerSource);

    [Theory]
    [InlineData("REFERRAL")]
    [InlineData("B2B")]
    public void Create_Referral_Or_B2B_Requires_Detail(string s) =>
        new CreatePatientRequestValidator().TestValidate(Create(s, " "))
            .ShouldHaveValidationErrorFor(x => x.CustomerSourceDetail);

    [Fact]
    public void Update_Malformed_Source_Rejected() =>
        new UpdatePatientRequestValidator().TestValidate(Update("nguồn lạ!", null))
            .ShouldHaveValidationErrorFor(x => x.CustomerSource);

    [Fact]
    public void Update_B2B_Requires_Detail() =>
        new UpdatePatientRequestValidator().TestValidate(Update("B2B", null))
            .ShouldHaveValidationErrorFor(x => x.CustomerSourceDetail);

    [Fact]
    public void Update_Referral_With_Detail_Passes() =>
        new UpdatePatientRequestValidator().TestValidate(Update("REFERRAL", "REF001"))
            .ShouldNotHaveAnyValidationErrors();

    private sealed class FakeCodes(params string[] codes) : ProDiabHis.Application.Codes.ICodeResolver
    {
        public Task<IReadOnlyList<ProDiabHis.Application.Codes.CodeItem>> GetAsync(string g, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ProDiabHis.Application.Codes.CodeItem>>(
                codes.Select(c => new ProDiabHis.Application.Codes.CodeItem(c, c)).ToList());
        public Task<bool> IsValidAsync(string g, string? c, CancellationToken ct = default) => Task.FromResult(codes.Contains(c));
        public Task<string> LabelAsync(string g, string c, CancellationToken ct = default) => Task.FromResult(c);
    }

    [Fact]
    public async Task Source_Checked_Against_Catalog()
    {
        (await CustomerSourceCheck.IsAllowedAsync(new FakeCodes("BV_Q2"), "BV_Q2", default)).Should().BeTrue();
        (await CustomerSourceCheck.IsAllowedAsync(new FakeCodes("BV_Q2"), "WALK_IN", default)).Should().BeFalse();
        (await CustomerSourceCheck.IsAllowedAsync(null, "ABC", default)).Should().BeFalse();
        (await CustomerSourceCheck.IsAllowedAsync(null, null, default)).Should().BeTrue();
    }
}
