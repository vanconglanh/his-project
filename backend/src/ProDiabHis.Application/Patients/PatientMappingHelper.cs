using System.Security.Cryptography;
using System.Text;

namespace ProDiabHis.Application.Patients;

/// <summary>Helper map DB row → DTO</summary>
public static class PatientMappingHelper
{
    /// <summary>
    /// Chuan hoa + SHA-256 mot so CCCD/CMND de dung lam khoa tim trung nhanh
    /// (khong the index truc tiep cot ma hoa AES-256-GCM vi no non-deterministic).
    /// </summary>
    public static string? ComputeIdNumberHash(string? idNumber)
    {
        if (string.IsNullOrWhiteSpace(idNumber)) return null;
        var normalized = idNumber.Trim();
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>Tinh so thang tuoi tu ngay sinh — dung cho quy tac guardian bat buoc &lt; 72 thang tuoi</summary>
    public static int? CalcAgeInMonths(DateOnly? dob)
    {
        if (dob is null) return null;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var months = (today.Year - dob.Value.Year) * 12 + (today.Month - dob.Value.Month);
        if (today.Day < dob.Value.Day) months--;
        return months < 0 ? 0 : months;
    }

    /// <summary>Chi biet nam -> chuan hoa ve 01/01 de moi noi dung chung mot quy uoc</summary>
    public static DateOnly? NormalizeDob(DateOnly? dob, bool yearOnly) =>
        dob is { } d && yearOnly ? new DateOnly(d.Year, 1, 1) : dob;

    /// <summary>Ngay dung xet quy tac tuoi toi thieu: chi biet nam -> lay 31/12 (tuoi nho nhat co the)</summary>
    public static DateOnly? YoungestDob(DateOnly? dob, bool yearOnly) =>
        dob is { } d && yearOnly ? new DateOnly(d.Year, 12, 31) : dob;

    /// <summary>Hien thi ngay sinh: yyyy neu chi biet nam, nguoc lai dd/MM/yyyy</summary>
    public static string? FormatDob(DateOnly? dob, bool yearOnly) =>
        dob?.ToString(yearOnly ? "yyyy" : "dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Mask CMND: giu 2 ki tu dau va 2 ki tu cuoi, an phan giua</summary>
    public static string? MaskIdNumber(string? plain)
    {
        if (string.IsNullOrEmpty(plain) || plain.Length <= 4) return plain;
        return plain[..2] + new string('*', plain.Length - 4) + plain[^2..];
    }

    /// <summary>Mask ma the BHYT: giu 5 ki tu dau, an phan con lai</summary>
    public static string? MaskCardNo(string? plain)
    {
        if (string.IsNullOrEmpty(plain) || plain.Length <= 5) return plain;
        return plain[..5] + new string('*', plain.Length - 5);
    }

    /// <summary>Mask so dien thoai: giu 2 dau + 3 cuoi</summary>
    public static string? MaskPhone(string? plain)
    {
        if (string.IsNullOrEmpty(plain) || plain.Length <= 5) return plain;
        return plain[..2] + new string('*', plain.Length - 5) + plain[^3..];
    }

    /// <summary>Tinh tuoi tu ngay sinh</summary>
    public static int? CalcAge(DateOnly? dob)
    {
        if (dob is null) return null;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var age = today.Year - dob.Value.Year;
        if (dob.Value.AddYears(age) > today) age--;
        return age;
    }

    public static PatientResponse MapRow(dynamic row)
    {
        // Hang muc 6: street/phone/reception_note luu o cot *_enc -> giai ma khi map
        string? street = Common.PiiCrypto.Unprotect((string?)row.street_enc);
        var address = (row.province_code != null || row.district_code != null ||
                       row.ward_code != null || street != null)
            ? new AddressDto(
                (string?)row.province_code,
                (string?)row.district_code,
                (string?)row.ward_code,
                street)
            : null;

        DateOnly? dob = row.date_of_birth is DateTime dt
            ? DateOnly.FromDateTime(dt)
            : null;

        DateOnly? idCardIssuedDate = row.id_card_issued_date is DateTime icd
            ? DateOnly.FromDateTime(icd)
            : null;

        return new PatientResponse(
            Id: row.id is Guid g ? g : Guid.Parse((string)row.id),
            TenantId: (int)(row.tenant_id ?? 0),
            Code: (string)row.code,
            FullName: (string)row.full_name,
            Gender: (string?)row.gender,
            DateOfBirth: dob,
            Age: CalcAge(dob),
            IdNumber: MaskIdNumber((string?)row.id_number_masked),
            Phone: Common.PiiCrypto.Unprotect((string?)row.phone_enc),
            Email: (string?)row.email,
            Address: address,
            Occupation: (string?)row.occupation,
            Ethnicity: (string?)row.ethnicity,
            AvatarUrl: (string?)row.avatar_url,
            ReceptionNote: Common.PiiCrypto.Unprotect((string?)row.reception_note_enc),
            BloodType: (string?)row.blood_type,
            AllergiesSummary: (string?)row.allergies_summary,
            BhytCardNo: (string?)row.bhyt_card_no_masked,
            BhytValidTo: null,
            Status: (string?)row.status ?? "ACTIVE",
            CreatedAt: (DateTime)row.created_at,
            UpdatedAt: (DateTime)row.updated_at,
            IdCardIssuedDate: idCardIssuedDate,
            IdCardIssuedPlace: (string?)row.id_card_issued_place,
            Nationality: (string?)row.nationality ?? "VN",
            PatientType: (string?)row.patient_type ?? "SERVICE",
            MaritalStatus: (string?)row.marital_status,
            VisitType: (string?)row.visit_type,
            CustomerSource: (string?)row.customer_source,
            CustomerSourceDetail: (string?)row.customer_source_detail,
            ExamServiceId: Guid.TryParse((string?)row.exam_service_id, out var examSvcId) ? examSvcId : null);
    }
}
