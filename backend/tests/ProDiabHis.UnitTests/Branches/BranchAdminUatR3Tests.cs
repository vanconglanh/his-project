using System.Text.Json;
using FluentAssertions;
using ProDiabHis.Application.BranchAdmin;
using ProDiabHis.Application.Branches;
using ProDiabHis.Application.LegalEntities;
using Xunit;

namespace ProDiabHis.UnitTests.Branches;

/// <summary>Sua loi UAT vong 3 ticket #35: validate phap nhan, truong la trong cau hinh, phan trang, pham vi tong quan.</summary>
public class BranchAdminUatR3Tests
{
    // Cung cau hinh JSON voi Program.cs (snake_case)
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private static SaveLegalEntityRequest Req(string? code = "PN02", string? name = "Phòng khám A",
        string? phone = null, string? legalName = null, string? cskcb = null)
        => new(code, name, legalName, null, cskcb, null, phone, null, null);

    // ─── S2-V01c / S2-V03c: code/name null → loi nghiep vu (422), khong phai 400 model binding ─────

    [Fact]
    public void Ma_null_tra_loi_ma_bat_buoc()
        => LegalEntityRules.ValidateSave(Req(code: null)).Should().Be("Mã pháp nhân bắt buộc, tối đa 20 ký tự.");

    [Fact]
    public void Ten_null_tra_loi_ten_bat_buoc()
        => LegalEntityRules.ValidateSave(Req(name: null)).Should().Be("Tên pháp nhân không được để trống.");

    [Fact]
    public void Json_code_null_van_deserialize_duoc()
    {
        var r = JsonSerializer.Deserialize<SaveLegalEntityRequest>("{\"code\":null,\"name\":\"x\"}", Json)!;
        r.Code.Should().BeNull();
        LegalEntityRules.ValidateSave(r).Should().NotBeNull();
    }

    // ─── S1-V30: vuot do dai cot DB → thong bao ro, khong 500 ─────────────────────────────────

    [Fact]
    public void Ten_400_ky_tu_bi_chan()
        => LegalEntityRules.ValidateSave(Req(name: new string('n', 400))).Should().Be("Tên pháp nhân tối đa 255 ký tự.");

    [Fact]
    public void Dien_thoai_50_ky_tu_bi_chan()
        => LegalEntityRules.ValidateSave(Req(phone: new string('9', 50))).Should().Be("Số điện thoại tối đa 30 ký tự.");

    [Fact]
    public void Ten_phap_ly_va_CSKCB_qua_dai_bi_chan()
    {
        LegalEntityRules.ValidateSave(Req(legalName: new string('a', 256))).Should().Contain("Tên pháp lý");
        LegalEntityRules.ValidateSave(Req(cskcb: new string('1', 21))).Should().Contain("Mã CSKCB");
    }

    [Fact]
    public void Du_lieu_hop_le_o_bien_tra_null()
        => LegalEntityRules.ValidateSave(Req(name: new string('n', 255), phone: new string('9', 30))).Should().BeNull();

    // ─── FIG-114-V2: payload sai ten truong (camelCase) khong duoc bo qua roi xoa trang cau hinh ──────

    [Fact]
    public void Cau_hinh_camelCase_bi_tu_choi()
    {
        var r = JsonSerializer.Deserialize<SaveLegalEntityConfigRequest>(
            "{\"printName\":\"A\",\"defaultDebtDays\":-5,\"defaultPettyCash\":-1}", Json)!;
        r.DefaultDebtDays.Should().BeNull();
        LegalEntityConfigRules.CheckUnknownFields(r.UnknownFields)
            .Should().Be("Trường không hợp lệ: defaultDebtDays, defaultPettyCash, printName.");
    }

    [Fact]
    public void Cau_hinh_snake_case_dung_thi_khong_co_truong_la_va_so_am_bi_chan()
    {
        var r = JsonSerializer.Deserialize<SaveLegalEntityConfigRequest>(
            "{\"print_name\":\"A\",\"tax_code\":null,\"license_no\":null,\"dtqg_link_code\":null,\"default_debt_days\":-5,\"default_petty_cash\":-1}", Json)!;
        LegalEntityConfigRules.CheckUnknownFields(r.UnknownFields).Should().BeNull();
        LegalEntityConfigRules.ValidateConfig(r.TaxCode, r.DefaultDebtDays, r.DefaultPettyCash, r.PrintName)
            .Should().Be("Hạn thanh toán công nợ phải từ 0 đến 365 ngày.");
    }

    [Fact]
    public void Ghi_de_chi_nhanh_camelCase_bi_tu_choi()
    {
        var r = JsonSerializer.Deserialize<SaveBranchOverrideRequest>("{\"debtDays\":-1}", Json)!;
        LegalEntityConfigRules.CheckUnknownFields(r.UnknownFields).Should().Contain("debtDays");
    }

    // ─── S4-E08: phan trang danh sach chi nhanh ────────────────────────────────────────────

    [Theory]
    [InlineData(2, 1, 2, 1)]
    [InlineData(0, null, 1, 20)]
    [InlineData(-3, 0, 1, 20)]
    [InlineData(1, 1000, 1, 200)]
    // UAT R6 BUG-R6-1: FE tải hết danh sách bằng page_size=200 qua nhiều trang → server phải giữ nguyên page/size
    [InlineData(2, 200, 2, 200)]
    public void Chuan_hoa_phan_trang(int page, int? size, int expPage, int expSize)
        => BranchListPaging.Normalize(page, size).Should().Be((expPage, expSize));

    // ─── FIG-111: pham vi tong quan theo quyen, khong theo chi nhanh dang chon ─────────────────

    [Theory]
    [InlineData(true, false, false)]   // co branch.cross_view, header dang chon MAIN → van thay moi chi nhanh
    [InlineData(false, true, false)]   // che do Tat ca chi nhanh
    [InlineData(false, false, true)]   // chi duoc gan chi nhanh → gioi han
    public void Pham_vi_tong_quan(bool crossView, bool ignoreFilter, bool scoped)
        => BranchAdminScope.IsScoped(crossView, ignoreFilter).Should().Be(scoped);
}
