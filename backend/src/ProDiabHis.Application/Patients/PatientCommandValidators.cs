using System.Text.RegularExpressions;
using FluentValidation;
using ProDiabHis.Application.Catalog;

namespace ProDiabHis.Application.Patients;

public class CreatePatientCommandValidator : AbstractValidator<CreatePatientCommand>
{
    public CreatePatientCommandValidator(IAdministrativeCatalog? catalog = null)
    {
        RuleFor(x => x.Request).SetValidator(new CreatePatientRequestValidator(catalog));
    }
}

public class UpdatePatientCommandValidator : AbstractValidator<UpdatePatientCommand>
{
    public UpdatePatientCommandValidator(IAdministrativeCatalog? catalog = null)
    {
        RuleFor(x => x.Request).SetValidator(new UpdatePatientRequestValidator(catalog));
    }
}

/// <summary>
/// Validate dia chi benh nhan (tinh/huyen/xa). Luon gioi han 100 ky tu (khop cot DB).
/// Chi kiem tra ton tai trong danh muc khi gia tri la chuoi toan chu so (tu dropdown moi);
/// du lieu cu co the luu TEN tinh (vd "Ho Chi Minh") thi bo qua existence de van sua duoc ho so cu.
/// catalog = null (unit test khong co DB) thi chi kiem tra do dai.
/// </summary>
public class AddressDtoValidator : AbstractValidator<AddressDto>
{
    private static readonly Regex DigitsOnly = new(@"^[0-9]+$", RegexOptions.Compiled);

    private static bool NeedsCatalogCheck(string? v) =>
        !string.IsNullOrWhiteSpace(v) && v.Length <= 100 && DigitsOnly.IsMatch(v);

    public AddressDtoValidator(IAdministrativeCatalog? catalog)
    {
        RuleFor(x => x.ProvinceCode).MaximumLength(100)
            .WithMessage("Mã tỉnh/thành không được vượt quá 100 ký tự");
        RuleFor(x => x.DistrictCode).MaximumLength(100)
            .WithMessage("Mã quận/huyện không được vượt quá 100 ký tự");
        RuleFor(x => x.WardCode).MaximumLength(100)
            .WithMessage("Mã phường/xã không được vượt quá 100 ký tự");

        if (catalog == null) return;

        RuleFor(x => x.ProvinceCode)
            .MustAsync((code, ct) => catalog.ProvinceExistsAsync(code!, ct))
            .WithMessage("Mã tỉnh/thành không hợp lệ (không có trong danh mục)")
            .When(x => NeedsCatalogCheck(x.ProvinceCode));

        RuleFor(x => x.DistrictCode)
            .MustAsync((code, ct) => catalog.DistrictExistsAsync(code!, ct))
            .WithMessage("Mã quận/huyện không hợp lệ (không có trong danh mục)")
            .When(x => NeedsCatalogCheck(x.DistrictCode));

        RuleFor(x => x.WardCode)
            .MustAsync((code, ct) => catalog.WardExistsAsync(code!, ct))
            .WithMessage("Mã phường/xã không hợp lệ (không có trong danh mục)")
            .When(x => NeedsCatalogCheck(x.WardCode));
    }
}

public class CreatePatientRequestValidator : AbstractValidator<CreatePatientRequest>
{
    public CreatePatientRequestValidator(IAdministrativeCatalog? catalog = null)
    {
        RuleFor(x => x.Address!).SetValidator(new AddressDtoValidator(catalog))
            .When(x => x.Address != null);

        RuleFor(x => x.FullName).NotEmpty().WithMessage("Họ tên không được để trống")
            .MinimumLength(2).WithMessage("Họ tên tối thiểu 2 ký tự")
            .MaximumLength(200).WithMessage("Họ tên tối đa 200 ký tự");

        RuleFor(x => x.Gender).Must(g => g is "MALE" or "FEMALE")
            .WithMessage("Giới tính phải là Nam hoặc Nữ")
            .When(x => !string.IsNullOrEmpty(x.Gender));

        // BM-81: khi tao benh nhan moi bat buoc toi thieu ngay sinh.
        RuleFor(x => x.DateOfBirth).NotNull().WithMessage("Vui lòng nhập ngày sinh");

        RuleFor(x => x.IdNumber).Matches(@"^\d{9}$|^\d{12}$")
            .WithMessage("Số CMND/CCCD phải gồm 9 hoặc 12 chữ số")
            .When(x => !string.IsNullOrEmpty(x.IdNumber));

        RuleFor(x => x.Phone).Matches(@"^(\+84|0)\d{9,10}$")
            .WithMessage("Số điện thoại không hợp lệ")
            .When(x => !string.IsNullOrEmpty(x.Phone));

        RuleFor(x => x.Email).EmailAddress().WithMessage("Email không hợp lệ")
            .When(x => !string.IsNullOrEmpty(x.Email));

        RuleFor(x => x.BloodType).MaximumLength(10).WithMessage("Nhóm máu tối đa 10 ký tự")
            .When(x => !string.IsNullOrEmpty(x.BloodType));

        RuleFor(x => x.IdCardIssuedPlace).MaximumLength(100).WithMessage("Nơi cấp CMND/CCCD tối đa 100 ký tự")
            .When(x => !string.IsNullOrEmpty(x.IdCardIssuedPlace));

        RuleFor(x => x.Occupation).MaximumLength(100).WithMessage("Nghề nghiệp tối đa 100 ký tự")
            .When(x => !string.IsNullOrEmpty(x.Occupation));

        RuleFor(x => x.Ethnicity).MaximumLength(50).WithMessage("Dân tộc tối đa 50 ký tự")
            .When(x => !string.IsNullOrEmpty(x.Ethnicity));

        RuleFor(x => x.VisitType).Must(PatientVisitTypes.IsValid)
            .WithMessage("Hình thức đến khám không hợp lệ")
            .When(x => !string.IsNullOrEmpty(x.VisitType));

        // Gia tri thuoc danh muc CUSTOMER_SOURCE cua tenant, kiem o handler (CustomerSourceCheck)
        RuleFor(x => x.CustomerSource).Matches("^[A-Z0-9_]{1,20}$")
            .WithMessage("Mã nguồn khách chỉ gồm chữ hoa, số, gạch dưới, tối đa 20 ký tự")
            .When(x => !string.IsNullOrEmpty(x.CustomerSource));

        RuleFor(x => x.CustomerSourceDetail).NotEmpty()
            .WithMessage("Vui lòng nhập mã/tên người giới thiệu hoặc tên công ty")
            .When(x => CustomerSources.RequiresDetail(x.CustomerSource));

        RuleFor(x => x.CustomerSourceDetail).MaximumLength(255)
            .WithMessage("Chi tiết nguồn khách tối đa 255 ký tự")
            .When(x => !string.IsNullOrEmpty(x.CustomerSourceDetail));

        RuleForEach(x => x.Guardians).SetValidator(new GuardianRequestValidator())
            .When(x => x.Guardians is { Count: > 0 });
    }
}

public class GuardianRequestValidator : AbstractValidator<GuardianRequest>
{
    public GuardianRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().WithMessage("Họ tên người giám hộ không được để trống")
            .MaximumLength(200).WithMessage("Họ tên người giám hộ tối đa 200 ký tự");

        RuleFor(x => x.Relationship).NotEmpty().WithMessage("Quan hệ với bệnh nhân không được để trống")
            .MaximumLength(50).WithMessage("Quan hệ tối đa 50 ký tự");

        RuleFor(x => x.Phone).NotEmpty().WithMessage("Số điện thoại người giám hộ không được để trống")
            .Matches(@"^(\+84|0)\d{9,10}$").WithMessage("Số điện thoại người giám hộ không hợp lệ");

        RuleFor(x => x.IdNumber).Matches(@"^\d{9}$|^\d{12}$")
            .WithMessage("Số CMND/CCCD người giám hộ phải gồm 9 hoặc 12 chữ số")
            .When(x => !string.IsNullOrEmpty(x.IdNumber));
    }
}

public class UpdatePatientRequestValidator : AbstractValidator<UpdatePatientRequest>
{
    public UpdatePatientRequestValidator(IAdministrativeCatalog? catalog = null)
    {
        RuleFor(x => x.Address!).SetValidator(new AddressDtoValidator(catalog))
            .When(x => x.Address != null);

        RuleFor(x => x.FullName).NotEmpty().WithMessage("Họ tên không được để trống")
            .MinimumLength(2).WithMessage("Họ tên tối thiểu 2 ký tự")
            .MaximumLength(200).WithMessage("Họ tên tối đa 200 ký tự");

        RuleFor(x => x.IdNumber).Matches(@"^\d{9}$|^\d{12}$")
            .WithMessage("Số CMND/CCCD phải gồm 9 hoặc 12 chữ số")
            .When(x => !string.IsNullOrEmpty(x.IdNumber));

        RuleFor(x => x.Phone).Matches(@"^(\+84|0)\d{9,10}$")
            .WithMessage("Số điện thoại không hợp lệ")
            .When(x => !string.IsNullOrEmpty(x.Phone));

        RuleFor(x => x.Email).EmailAddress().WithMessage("Email không hợp lệ")
            .When(x => !string.IsNullOrEmpty(x.Email));

        RuleFor(x => x.BloodType).MaximumLength(10).WithMessage("Nhóm máu tối đa 10 ký tự")
            .When(x => !string.IsNullOrEmpty(x.BloodType));

        RuleFor(x => x.IdCardIssuedPlace).MaximumLength(100).WithMessage("Nơi cấp CMND/CCCD tối đa 100 ký tự")
            .When(x => !string.IsNullOrEmpty(x.IdCardIssuedPlace));

        RuleFor(x => x.Occupation).MaximumLength(100).WithMessage("Nghề nghiệp tối đa 100 ký tự")
            .When(x => !string.IsNullOrEmpty(x.Occupation));

        RuleFor(x => x.Ethnicity).MaximumLength(50).WithMessage("Dân tộc tối đa 50 ký tự")
            .When(x => !string.IsNullOrEmpty(x.Ethnicity));

        RuleFor(x => x.VisitType).Must(PatientVisitTypes.IsValid)
            .WithMessage("Hình thức đến khám không hợp lệ")
            .When(x => !string.IsNullOrEmpty(x.VisitType));

        // Gia tri thuoc danh muc CUSTOMER_SOURCE cua tenant, kiem o handler (CustomerSourceCheck)
        RuleFor(x => x.CustomerSource).Matches("^[A-Z0-9_]{1,20}$")
            .WithMessage("Mã nguồn khách chỉ gồm chữ hoa, số, gạch dưới, tối đa 20 ký tự")
            .When(x => !string.IsNullOrEmpty(x.CustomerSource));

        RuleFor(x => x.CustomerSourceDetail).NotEmpty()
            .WithMessage("Vui lòng nhập mã/tên người giới thiệu hoặc tên công ty")
            .When(x => CustomerSources.RequiresDetail(x.CustomerSource));

        RuleFor(x => x.CustomerSourceDetail).MaximumLength(255)
            .WithMessage("Chi tiết nguồn khách tối đa 255 ký tự")
            .When(x => !string.IsNullOrEmpty(x.CustomerSourceDetail));
    }
}

/// <summary>BM-90: Hình thức đến khám của bệnh nhân.</summary>
public static class PatientVisitTypes
{
    // Giá trị khớp danh mục master code group VISIT_TYPE (db/migrations/9035, 9227).
    public const string FirstVisit = "FIRST_VISIT";             // Khám lần đầu
    public const string FollowUp = "FOLLOW_UP";                 // Tái khám
    public const string Emergency = "EMERGENCY";               // Cấp cứu
    public const string Specialist = "SPECIALIST";             // Khám chuyên khoa
    public const string ReExamInPackage = "RE_EXAM_IN_PACKAGE"; // Tái khám trong gói (BM-90)

    public static readonly string[] All = { FirstVisit, FollowUp, Emergency, Specialist, ReExamInPackage };

    public static bool IsValid(string? value) => value != null && All.Contains(value);
}

/// <summary>BM-91: Nguồn khách của bệnh nhân.</summary>
public static class CustomerSources
{
    public const string WalkIn = "WALK_IN";     // Vãng lai
    public const string Referral = "REFERRAL";  // Giới thiệu (kèm mã/tên người giới thiệu)
    public const string B2B = "B2B";            // Doanh nghiệp (kèm tên công ty)
    public const string Mkt = "MKT";            // Marketing

    public static readonly string[] All = { WalkIn, Referral, B2B, Mkt };

    public static bool IsValid(string? value) => value != null && All.Contains(value);

    public static bool RequiresDetail(string? value) => value == Referral || value == B2B;
}

/// <summary>Nguon khach phai dang dung trong danh muc CUSTOMER_SOURCE (tenant ghi de duoc).</summary>
public static class CustomerSourceCheck
{
    public static async Task<bool> IsAllowedAsync(Codes.ICodeResolver? codes, string? value, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(value)) return true;
        var items = codes is null ? null : await codes.GetAsync("CUSTOMER_SOURCE", ct);
        // Danh muc chua seed -> giu 4 nguon mac dinh
        return items is { Count: > 0 } ? items.Any(i => i.Code == value) : CustomerSources.IsValid(value);
    }
}
