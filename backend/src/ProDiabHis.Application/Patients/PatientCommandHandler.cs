using MediatR;
using Microsoft.EntityFrameworkCore;
using ProDiabHis.Application.Auth;
using ProDiabHis.Application.Common;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.Patients;

public class CreatePatientCommandHandler : IRequestHandler<CreatePatientCommand, Result<CreatePatientResult>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _currentUser;
    private readonly IEncryptionService _enc;
    private readonly IPiiProtector _pii;
    private readonly IAuditService _audit;

    /// <summary>Nguong tuoi (thang) bat buoc phai co thong tin nguoi giam ho (FR-101)</summary>
    private const int GuardianRequiredMaxAgeMonths = 72;

    private readonly Codes.ICodeResolver? _codes;

    public CreatePatientCommandHandler(IApplicationDbContext db, ITenantProvider tenant,
        ICurrentUser currentUser, IEncryptionService enc, IPiiProtector pii, IAuditService audit,
        Codes.ICodeResolver? codes = null)
    {
        _codes = codes;
        _db = db; _tenant = tenant; _currentUser = currentUser; _enc = enc; _pii = pii; _audit = audit;
    }

    public async Task<Result<CreatePatientResult>> Handle(CreatePatientCommand command, CancellationToken cancellationToken)
    {
        var req = command.Request;

        // ── BM-94: dich vu kham (neu co) phai ton tai trong tenant hien tai (query filter tenant) ──
        if (req.ExamServiceId.HasValue &&
            !await _db.BillingServices.AsNoTracking().AnyAsync(s => s.Id == req.ExamServiceId.Value && s.IsActive, cancellationToken))
            return Result<CreatePatientResult>.Failure("EXAM_SERVICE_NOT_FOUND", "Không tìm thấy dịch vụ khám");

        // ── BR: benh nhan < 72 thang tuoi phai co it nhat 1 guardian hop le (FullName + Phone) ──
        if (!await CustomerSourceCheck.IsAllowedAsync(_codes, req.CustomerSource, cancellationToken))
            return Result<CreatePatientResult>.Failure("CUSTOMER_SOURCE_INVALID", "Nguồn khách không có trong danh mục hoặc đã ngừng dùng");

        var yearOnly = req.DobYearOnly == true;
        var dobNorm = PatientMappingHelper.NormalizeDob(req.DateOfBirth, yearOnly);
        var ageMonths = PatientMappingHelper.CalcAgeInMonths(PatientMappingHelper.YoungestDob(dobNorm, yearOnly));
        if (ageMonths is not null && ageMonths < GuardianRequiredMaxAgeMonths)
        {
            var hasValidGuardian = req.Guardians?.Any(g =>
                !string.IsNullOrWhiteSpace(g.FullName) && !string.IsNullOrWhiteSpace(g.Phone)) ?? false;
            if (!hasValidGuardian)
                return Result<CreatePatientResult>.Failure(
                    "GUARDIAN_INFO_REQUIRED",
                    "Bệnh nhân dưới 72 tháng tuổi bắt buộc phải có thông tin người giám hộ (họ tên và số điện thoại)");
        }

        // ── BR: dedup theo CCCD hoac theo (SDT + ho ten + ngay sinh) ──
        if (!req.ConfirmCreateDespiteDuplicate)
        {
            var candidates = new List<PatientDuplicateCandidate>();

            if (!string.IsNullOrWhiteSpace(req.IdNumber))
            {
                var idHash = PatientMappingHelper.ComputeIdNumberHash(req.IdNumber);
                var byIdNumber = await _db.Patients.AsNoTracking()
                    .Where(p => p.TenantId == _tenant.TenantId && p.IdNumberHash == idHash)
                    .Select(p => new PatientDuplicateCandidate(p.Id, p.Code, p.FullName, p.DateOfBirth, p.Phone, "CCCD_TRUNG"))
                    .ToListAsync(cancellationToken);
                candidates.AddRange(byIdNumber);
            }

            if (!string.IsNullOrWhiteSpace(req.Phone) && req.DateOfBirth is not null)
            {
                // BUG FIX: p.Phone la cot da ma hoa AES-256-GCM (nonce ngau nhien moi lan ma hoa)
                // nen KHONG the so sanh truc tiep p.Phone == req.Phone (gan nhu khong bao gio khop
                // -> dedup vo hieu). Phai so sanh qua blind index (HMAC-SHA256 deterministic).
                var phoneBidx = _pii.BlindIndex(req.Phone, PiiField.Phone);
                var byPhoneNameDob = await _db.Patients.AsNoTracking()
                    .Where(p => p.TenantId == _tenant.TenantId
                        && p.PhoneBidx == phoneBidx
                        && p.FullName == req.FullName
                        // Mot ben chi biet nam sinh -> so theo nam, khong bo sot ho so trung
                        && (p.DateOfBirth == dobNorm
                            || ((p.DobYearOnly || yearOnly) && p.DateOfBirth != null
                                && p.DateOfBirth.Value.Year == dobNorm!.Value.Year)))
                    .Select(p => new PatientDuplicateCandidate(p.Id, p.Code, p.FullName, p.DateOfBirth, p.Phone, "SDT_HOTEN_NGAYSINH_TRUNG"))
                    .ToListAsync(cancellationToken);
                candidates.AddRange(byPhoneNameDob);
            }

            var distinctCandidates = candidates
                .GroupBy(c => c.Id)
                .Select(g => g.First())
                .ToList();

            if (distinctCandidates.Count > 0)
                return Result<CreatePatientResult>.Success(
                    new CreatePatientResult(Patient: null, PossibleDuplicate: true, DuplicateCandidates: distinctCandidates));
        }

        var prefix = $"BNT{_tenant.TenantId:D2}";
        // IgnoreQueryFilters: phai tinh seq tren CA benh nhan da soft-delete —
        // unique key uq_patients_code_tenant van tinh dong deleted_at != null nen
        // KHONG duoc tai su dung ma cua benh nhan da xoa (gay Duplicate entry 500).
        var existingCodes = await _db.Patients.AsNoTracking().IgnoreQueryFilters()
            .Where(p => p.TenantId == _tenant.TenantId && p.Code.StartsWith(prefix))
            .Select(p => p.Code)
            .ToListAsync(cancellationToken);

        var seq = existingCodes.Count > 0
            ? existingCodes
                .Select(c => { long.TryParse(c[prefix.Length..], out var n); return n; })
                .DefaultIfEmpty(0).Max() + 1
            : 1;
        var code = $"{prefix}{seq:D6}";

        var codeExists = await _db.Patients.IgnoreQueryFilters()
            .AnyAsync(p => p.TenantId == _tenant.TenantId && p.Code == code, cancellationToken);
        if (codeExists)
            return Result<CreatePatientResult>.Failure("PATIENT_CODE_EXISTS", "Mã bệnh nhân đã tồn tại");

        string? idNumEnc = null, idNumMasked = null, idNumBidx = null, idNumHash = null;
        if (!string.IsNullOrEmpty(req.IdNumber))
        {
            idNumEnc = _enc.Encrypt(req.IdNumber);
            idNumMasked = PatientMappingHelper.MaskIdNumber(req.IdNumber);
            idNumBidx = _pii.BlindIndex(req.IdNumber, PiiField.IdNumber);
            idNumHash = PatientMappingHelper.ComputeIdNumberHash(req.IdNumber);
        }

        var now = DateTime.UtcNow;
        var patient = new Patient
        {
            Id = Guid.NewGuid(),
            TenantId = _tenant.TenantId,
            Code = code,
            FullName = req.FullName,
            Gender = req.Gender,
            DateOfBirth = dobNorm,
            DobYearOnly = yearOnly && dobNorm is not null,
            IdNumberEnc = idNumEnc,
            IdNumberMasked = idNumMasked,
            IdNumberBidx = idNumBidx,
            IdNumberHash = idNumHash,
            Phone = req.Phone,
            PhoneMasked = PatientMappingHelper.MaskPhone(req.Phone),
            PhoneBidx = _pii.BlindIndex(req.Phone, PiiField.Phone),
            Email = req.Email,
            ProvinceCode = req.Address?.ProvinceCode,
            DistrictCode = req.Address?.DistrictCode,
            WardCode = req.Address?.WardCode,
            Street = req.Address?.Street,
            Occupation = req.Occupation,
            Ethnicity = req.Ethnicity,
            BloodType = req.BloodType,
            Status = PatientStatus.Active,
            IdCardIssuedDate = req.IdCardIssuedDate,
            IdCardIssuedPlace = req.IdCardIssuedPlace,
            Nationality = req.Nationality,
            PatientType = req.PatientType,
            MaritalStatus = req.MaritalStatus,
            VisitType = req.VisitType,
            CustomerSource = string.IsNullOrWhiteSpace(req.CustomerSource) ? null : req.CustomerSource,
            CustomerSourceDetail = string.IsNullOrWhiteSpace(req.CustomerSourceDetail) ? null : req.CustomerSourceDetail.Trim(),
            ExamServiceId = req.ExamServiceId,
            CreatedAt = now,
            CreatedBy = _currentUser.UserId,
            UpdatedAt = now
        };

        _db.Patients.Add(patient);

        if (req.Guardians is { Count: > 0 })
        {
            foreach (var g in req.Guardians.Where(g => !string.IsNullOrWhiteSpace(g.FullName) && !string.IsNullOrWhiteSpace(g.Phone)))
            {
                string? guardianIdEnc = null, guardianIdMasked = null;
                if (!string.IsNullOrEmpty(g.IdNumber))
                {
                    guardianIdEnc = _enc.Encrypt(g.IdNumber);
                    guardianIdMasked = PatientMappingHelper.MaskIdNumber(g.IdNumber);
                }

                _db.PatientGuardians.Add(new PatientGuardian
                {
                    Id = Guid.NewGuid(),
                    TenantId = _tenant.TenantId,
                    PatientId = patient.Id,
                    FullName = g.FullName,
                    Relationship = g.Relationship,
                    Phone = g.Phone,
                    IdNumberEnc = guardianIdEnc,
                    IdNumberMasked = guardianIdMasked,
                    CreatedAt = now,
                    CreatedBy = _currentUser.UserId,
                    UpdatedAt = now
                });
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("CREATE", "Patient", patient.Id.ToString(), new { code }, cancellationToken);

        var response = PatientEntityMapper.ToResponse(patient);
        return Result<CreatePatientResult>.Success(
            new CreatePatientResult(Patient: response, PossibleDuplicate: false, DuplicateCandidates: new List<PatientDuplicateCandidate>()));
    }
}

public class UpdatePatientCommandHandler : IRequestHandler<UpdatePatientCommand, Result<PatientResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IEncryptionService _enc;
    private readonly IAuditService _audit;

    private readonly IPiiProtector _pii;
    private readonly Codes.ICodeResolver? _codes;

    public UpdatePatientCommandHandler(IApplicationDbContext db, ITenantProvider tenant,
        ICurrentUser currentUser, IEncryptionService enc, IPiiProtector pii, IAuditService audit,
        Codes.ICodeResolver? codes = null)
    {
        _codes = codes;
        _db = db; _currentUser = currentUser; _enc = enc; _pii = pii; _audit = audit;
    }

    public async Task<Result<PatientResponse>> Handle(UpdatePatientCommand command, CancellationToken cancellationToken)
    {
        var patient = await _db.Patients
            .FirstOrDefaultAsync(p => p.Id == command.PatientId, cancellationToken);

        if (patient is null)
            return Result<PatientResponse>.Failure("PATIENT_NOT_FOUND", "Không tìm thấy bệnh nhân");

        var req = command.Request;

        // Giu nguyen gia tri cu (vd nguon da ngung dung, gioi tinh OTHER cu) thi cho qua; chi chan khi DOI sang gia tri khong hop le
        if (!string.IsNullOrEmpty(req.CustomerSource) && req.CustomerSource != patient.CustomerSource
            && !await CustomerSourceCheck.IsAllowedAsync(_codes, req.CustomerSource, cancellationToken))
            return Result<PatientResponse>.Failure("CUSTOMER_SOURCE_INVALID", "Nguồn khách không có trong danh mục hoặc đã ngừng dùng");
        if (req.Gender is not (null or "" or Gender.Male or Gender.Female) && req.Gender != patient.Gender)
            return Result<PatientResponse>.Failure("GENDER_INVALID", "Giới tính phải là Nam hoặc Nữ");

        var yearOnly = req.DobYearOnly ?? (patient.DobYearOnly && req.DateOfBirth == patient.DateOfBirth);
        if (!string.IsNullOrEmpty(req.IdNumber))
        {
            patient.IdNumberEnc = _enc.Encrypt(req.IdNumber);
            patient.IdNumberMasked = PatientMappingHelper.MaskIdNumber(req.IdNumber);
            patient.IdNumberBidx = _pii.BlindIndex(req.IdNumber, PiiField.IdNumber);
            patient.IdNumberHash = PatientMappingHelper.ComputeIdNumberHash(req.IdNumber);
        }

        patient.FullName = req.FullName;
        patient.Gender = req.Gender;
        patient.DateOfBirth = PatientMappingHelper.NormalizeDob(req.DateOfBirth, yearOnly);
        patient.DobYearOnly = yearOnly && req.DateOfBirth is not null;
        patient.Phone = req.Phone;
        patient.PhoneMasked = PatientMappingHelper.MaskPhone(req.Phone);
        patient.PhoneBidx = _pii.BlindIndex(req.Phone, PiiField.Phone);
        patient.Email = req.Email;
        patient.ProvinceCode = req.Address?.ProvinceCode;
        patient.DistrictCode = req.Address?.DistrictCode;
        patient.WardCode = req.Address?.WardCode;
        patient.Street = req.Address?.Street;
        patient.Occupation = req.Occupation;
        patient.Ethnicity = req.Ethnicity;
        patient.BloodType = req.BloodType;
        if (!string.IsNullOrEmpty(req.Status)) patient.Status = req.Status;
        if (req.IdCardIssuedDate.HasValue) patient.IdCardIssuedDate = req.IdCardIssuedDate;
        if (!string.IsNullOrEmpty(req.IdCardIssuedPlace)) patient.IdCardIssuedPlace = req.IdCardIssuedPlace;
        if (!string.IsNullOrEmpty(req.Nationality)) patient.Nationality = req.Nationality;
        if (!string.IsNullOrEmpty(req.PatientType)) patient.PatientType = req.PatientType;
        if (req.MaritalStatus != null) patient.MaritalStatus = req.MaritalStatus;
        if (req.VisitType != null) patient.VisitType = req.VisitType;
        if (req.ExamServiceId.HasValue)
        {
            if (!await _db.BillingServices.AsNoTracking().AnyAsync(s => s.Id == req.ExamServiceId.Value && s.IsActive, cancellationToken))
                return Result<PatientResponse>.Failure("EXAM_SERVICE_NOT_FOUND", "Không tìm thấy dịch vụ khám");
            patient.ExamServiceId = req.ExamServiceId;
        }
        if (req.CustomerSource != null)
        {
            patient.CustomerSource = string.IsNullOrWhiteSpace(req.CustomerSource) ? null : req.CustomerSource;
            patient.CustomerSourceDetail = string.IsNullOrWhiteSpace(req.CustomerSourceDetail) ? null : req.CustomerSourceDetail.Trim();
        }
        patient.UpdatedBy = _currentUser.UserId;

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("UPDATE", "Patient", patient.Id.ToString(), null, cancellationToken);

        return Result<PatientResponse>.Success(PatientEntityMapper.ToResponse(patient));
    }
}

public class DeletePatientCommandHandler : IRequestHandler<DeletePatientCommand, Result<bool>>
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;

    public DeletePatientCommandHandler(IApplicationDbContext db, ICurrentUser currentUser, IAuditService audit)
    {
        _db = db; _currentUser = currentUser; _audit = audit;
    }

    public async Task<Result<bool>> Handle(DeletePatientCommand command, CancellationToken cancellationToken)
    {
        var patient = await _db.Patients
            .FirstOrDefaultAsync(p => p.Id == command.PatientId, cancellationToken);

        if (patient is null)
            return Result<bool>.Failure("PATIENT_NOT_FOUND", "Không tìm thấy bệnh nhân");

        patient.DeletedAt = DateTime.UtcNow;
        patient.DeletedBy = _currentUser.UserId;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("DELETE", "Patient", patient.Id.ToString(), null, cancellationToken);
        return Result<bool>.Success(true);
    }
}

public class UploadAvatarCommandHandler : IRequestHandler<UploadAvatarCommand, Result<string>>
{
    private readonly IApplicationDbContext _db;
    private readonly IFileStorage _storage;

    public UploadAvatarCommandHandler(IApplicationDbContext db, IFileStorage storage)
    {
        _db = db; _storage = storage;
    }

    public async Task<Result<string>> Handle(UploadAvatarCommand command, CancellationToken cancellationToken)
    {
        if (command.SizeBytes > 2 * 1024 * 1024)
            return Result<string>.Failure("AVATAR_FILE_TOO_LARGE", "Ảnh đại diện vượt quá 2MB");

        var allowed = new[] { "image/jpeg", "image/png" };
        if (!allowed.Contains(command.ContentType))
            return Result<string>.Failure("AVATAR_INVALID_FORMAT", "Chỉ chấp nhận ảnh PNG hoặc JPEG");

        var patient = await _db.Patients
            .FirstOrDefaultAsync(p => p.Id == command.PatientId, cancellationToken);
        if (patient is null)
            return Result<string>.Failure("PATIENT_NOT_FOUND", "Không tìm thấy bệnh nhân");

        var ext = command.ContentType == "image/png" ? ".png" : ".jpg";
        var objectKey = $"avatars/{patient.TenantId}/{command.PatientId}{ext}";

        await _storage.UploadAsync(FileBuckets.Avatars, objectKey, command.FileStream, command.ContentType, cancellationToken);
        var signedUrl = await _storage.GetSignedUrlAsync(FileBuckets.Avatars, objectKey, 900, cancellationToken);

        patient.AvatarUrl = objectKey;
        await _db.SaveChangesAsync(cancellationToken);

        return Result<string>.Success(signedUrl);
    }
}

public class UpdateReceptionNoteCommandHandler : IRequestHandler<UpdateReceptionNoteCommand, Result<PatientResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;

    public UpdateReceptionNoteCommandHandler(IApplicationDbContext db, ICurrentUser currentUser, IAuditService audit)
    {
        _db = db; _currentUser = currentUser; _audit = audit;
    }

    public async Task<Result<PatientResponse>> Handle(UpdateReceptionNoteCommand command, CancellationToken cancellationToken)
    {
        var patient = await _db.Patients
            .FirstOrDefaultAsync(p => p.Id == command.PatientId, cancellationToken);

        if (patient is null)
            return Result<PatientResponse>.Failure("PATIENT_NOT_FOUND", "Không tìm thấy bệnh nhân");

        patient.ReceptionNote = command.ReceptionNote;
        patient.UpdatedBy = _currentUser.UserId;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync("UPDATE_RECEPTION_NOTE", "Patient", patient.Id.ToString(), null, cancellationToken);
        return Result<PatientResponse>.Success(PatientEntityMapper.ToResponse(patient));
    }
}

public class AddAllergyCommandHandler : IRequestHandler<AddAllergyCommand, Result<AllergyResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _currentUser;

    public AddAllergyCommandHandler(IApplicationDbContext db, ITenantProvider tenant, ICurrentUser currentUser)
    {
        _db = db; _tenant = tenant; _currentUser = currentUser;
    }

    public async Task<Result<AllergyResponse>> Handle(AddAllergyCommand command, CancellationToken cancellationToken)
    {
        var patient = await _db.Patients
            .FirstOrDefaultAsync(p => p.Id == command.PatientId, cancellationToken);
        if (patient is null)
            return Result<AllergyResponse>.Failure("PATIENT_NOT_FOUND", "Không tìm thấy bệnh nhân");

        var allergy = new Allergy
        {
            Id = Guid.NewGuid(),
            TenantId = _tenant.TenantId,
            PatientId = command.PatientId.ToString(),
            Allergen = command.Request.Allergen,
            Reaction = command.Request.Reaction,
            Severity = command.Request.Severity,
            OnsetDate = command.Request.OnsetDate,
            Note = command.Request.Note,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = _currentUser.UserId,
            UpdatedAt = DateTime.UtcNow
        };

        _db.Allergies.Add(allergy);
        patient.AllergiesSummary = command.Request.Allergen;
        await _db.SaveChangesAsync(cancellationToken);

        return Result<AllergyResponse>.Success(new AllergyResponse(
            allergy.Id, allergy.PatientId, allergy.Allergen, allergy.Reaction,
            allergy.Severity, allergy.OnsetDate, allergy.Note, allergy.CreatedAt));
    }
}

public class DeleteAllergyCommandHandler : IRequestHandler<DeleteAllergyCommand, Result<bool>>
{
    private readonly IApplicationDbContext _db;

    public DeleteAllergyCommandHandler(IApplicationDbContext db) => _db = db;

    public async Task<Result<bool>> Handle(DeleteAllergyCommand command, CancellationToken cancellationToken)
    {
        var allergy = await _db.Allergies
            .FirstOrDefaultAsync(a => a.Id == command.AllergyId, cancellationToken);

        if (allergy is null)
            return Result<bool>.Failure("ALLERGY_NOT_FOUND", "Không tìm thấy dị ứng");

        allergy.DeletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        return Result<bool>.Success(true);
    }
}

public class AddInsuranceCommandHandler : IRequestHandler<AddInsuranceCommand, Result<InsuranceResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _currentUser;
    private readonly IEncryptionService _enc;

    private readonly IPiiProtector _pii;

    public AddInsuranceCommandHandler(IApplicationDbContext db, ITenantProvider tenant,
        ICurrentUser currentUser, IEncryptionService enc, IPiiProtector pii)
    {
        _db = db; _tenant = tenant; _currentUser = currentUser; _enc = enc; _pii = pii;
    }

    public async Task<Result<InsuranceResponse>> Handle(AddInsuranceCommand command, CancellationToken cancellationToken)
    {
        var req = command.Request;
        if (req.ValidTo < DateOnly.FromDateTime(DateTime.Today))
            return Result<InsuranceResponse>.Failure("BHYT_EXPIRED", "Thẻ BHYT đã hết hạn");

        var patient = await _db.Patients
            .FirstOrDefaultAsync(p => p.Id == command.PatientId, cancellationToken);
        if (patient is null)
            return Result<InsuranceResponse>.Failure("PATIENT_NOT_FOUND", "Không tìm thấy bệnh nhân");

        var enc = _enc.Encrypt(req.CardNo);
        var masked = PatientMappingHelper.MaskCardNo(req.CardNo);
        var bidx = _pii.BlindIndex(req.CardNo, PiiField.InsuranceCardNo);
        var now = DateTime.UtcNow;

        var insurance = new Insurance
        {
            Id = Guid.NewGuid(),
            TenantId = _tenant.TenantId,
            PatientId = command.PatientId.ToString(),
            Type = req.Type,
            CardNoEnc = enc,
            CardNoMasked = masked,
            CardNoBidx = bidx,
            ValidFrom = req.ValidFrom,
            ValidTo = req.ValidTo,
            HospitalCode = req.HospitalCode,
            CoveragePercent = req.CoveragePercent,
            CreatedAt = now,
            CreatedBy = _currentUser.UserId,
            UpdatedAt = now
        };

        _db.Insurances.Add(insurance);
        await _db.SaveChangesAsync(cancellationToken);

        return Result<InsuranceResponse>.Success(new InsuranceResponse(
            insurance.Id, insurance.PatientId, insurance.Type, masked,
            req.ValidFrom, req.ValidTo, req.HospitalCode, req.CoveragePercent, now));
    }
}

public class UpdateInsuranceCommandHandler : IRequestHandler<UpdateInsuranceCommand, Result<InsuranceResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly IEncryptionService _enc;

    private readonly IPiiProtector _pii;

    public UpdateInsuranceCommandHandler(IApplicationDbContext db, IEncryptionService enc, IPiiProtector pii)
    {
        _db = db; _enc = enc; _pii = pii;
    }

    public async Task<Result<InsuranceResponse>> Handle(UpdateInsuranceCommand command, CancellationToken cancellationToken)
    {
        var insurance = await _db.Insurances
            .FirstOrDefaultAsync(i => i.Id == command.InsuranceId, cancellationToken);

        if (insurance is null)
            return Result<InsuranceResponse>.Failure("INSURANCE_NOT_FOUND", "Không tìm thấy thẻ bảo hiểm");

        var req = command.Request;
        insurance.CardNoEnc = _enc.Encrypt(req.CardNo);
        insurance.CardNoMasked = PatientMappingHelper.MaskCardNo(req.CardNo);
        insurance.CardNoBidx = _pii.BlindIndex(req.CardNo, PiiField.InsuranceCardNo);
        insurance.Type = req.Type;
        insurance.ValidFrom = req.ValidFrom;
        insurance.ValidTo = req.ValidTo;
        insurance.HospitalCode = req.HospitalCode;
        insurance.CoveragePercent = req.CoveragePercent;
        insurance.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);

        return Result<InsuranceResponse>.Success(new InsuranceResponse(
            insurance.Id, insurance.PatientId, req.Type, insurance.CardNoMasked,
            req.ValidFrom, req.ValidTo, req.HospitalCode, req.CoveragePercent, DateTime.UtcNow));
    }
}

public class DeleteInsuranceCommandHandler : IRequestHandler<DeleteInsuranceCommand, Result<bool>>
{
    private readonly IApplicationDbContext _db;

    public DeleteInsuranceCommandHandler(IApplicationDbContext db) => _db = db;

    public async Task<Result<bool>> Handle(DeleteInsuranceCommand command, CancellationToken cancellationToken)
    {
        var insurance = await _db.Insurances
            .FirstOrDefaultAsync(i => i.Id == command.InsuranceId, cancellationToken);

        if (insurance is null)
            return Result<bool>.Failure("INSURANCE_NOT_FOUND", "Không tìm thấy thẻ bảo hiểm");

        insurance.DeletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        return Result<bool>.Success(true);
    }
}

public class AddEmergencyContactCommandHandler : IRequestHandler<AddEmergencyContactCommand, Result<EmergencyContactResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _currentUser;

    public AddEmergencyContactCommandHandler(IApplicationDbContext db, ITenantProvider tenant, ICurrentUser currentUser)
    {
        _db = db; _tenant = tenant; _currentUser = currentUser;
    }

    public async Task<Result<EmergencyContactResponse>> Handle(AddEmergencyContactCommand command, CancellationToken cancellationToken)
    {
        var patient = await _db.Patients
            .FirstOrDefaultAsync(p => p.Id == command.PatientId, cancellationToken);
        if (patient is null)
            return Result<EmergencyContactResponse>.Failure("PATIENT_NOT_FOUND", "Không tìm thấy bệnh nhân");

        var req = command.Request;
        var contact = new EmergencyContact
        {
            Id = Guid.NewGuid(),
            TenantId = _tenant.TenantId,
            PatientId = command.PatientId.ToString(),
            FullName = req.FullName,
            Relationship = req.Relationship,
            Phone = req.Phone,
            Address = req.Address,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = _currentUser.UserId,
            UpdatedAt = DateTime.UtcNow
        };

        _db.EmergencyContacts.Add(contact);
        await _db.SaveChangesAsync(cancellationToken);

        return Result<EmergencyContactResponse>.Success(new EmergencyContactResponse(
            contact.Id, contact.PatientId, req.FullName, req.Relationship, req.Phone, req.Address));
    }
}

public class UpdateEmergencyContactCommandHandler : IRequestHandler<UpdateEmergencyContactCommand, Result<EmergencyContactResponse>>
{
    private readonly IApplicationDbContext _db;

    public UpdateEmergencyContactCommandHandler(IApplicationDbContext db) => _db = db;

    public async Task<Result<EmergencyContactResponse>> Handle(UpdateEmergencyContactCommand command, CancellationToken cancellationToken)
    {
        var contact = await _db.EmergencyContacts
            .FirstOrDefaultAsync(c => c.Id == command.ContactId, cancellationToken);

        if (contact is null)
            return Result<EmergencyContactResponse>.Failure("CONTACT_NOT_FOUND", "Không tìm thấy liên hệ khẩn cấp");

        var req = command.Request;
        contact.FullName = req.FullName;
        contact.Relationship = req.Relationship;
        contact.Phone = req.Phone;
        contact.Address = req.Address;
        contact.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);

        return Result<EmergencyContactResponse>.Success(new EmergencyContactResponse(
            contact.Id, contact.PatientId, req.FullName, req.Relationship, req.Phone, req.Address));
    }
}

public class DeleteEmergencyContactCommandHandler : IRequestHandler<DeleteEmergencyContactCommand, Result<bool>>
{
    private readonly IApplicationDbContext _db;

    public DeleteEmergencyContactCommandHandler(IApplicationDbContext db) => _db = db;

    public async Task<Result<bool>> Handle(DeleteEmergencyContactCommand command, CancellationToken cancellationToken)
    {
        var contact = await _db.EmergencyContacts
            .FirstOrDefaultAsync(c => c.Id == command.ContactId, cancellationToken);

        if (contact is null)
            return Result<bool>.Failure("CONTACT_NOT_FOUND", "Không tìm thấy liên hệ khẩn cấp");

        contact.DeletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        return Result<bool>.Success(true);
    }
}

public class AddConsentCommandHandler : IRequestHandler<AddConsentCommand, Result<ConsentResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _currentUser;

    public AddConsentCommandHandler(IApplicationDbContext db, ITenantProvider tenant, ICurrentUser currentUser)
    {
        _db = db; _tenant = tenant; _currentUser = currentUser;
    }

    public async Task<Result<ConsentResponse>> Handle(AddConsentCommand command, CancellationToken cancellationToken)
    {
        var patient = await _db.Patients
            .FirstOrDefaultAsync(p => p.Id == command.PatientId, cancellationToken);
        if (patient is null)
            return Result<ConsentResponse>.Failure("PATIENT_NOT_FOUND", "Không tìm thấy bệnh nhân");

        var req = command.Request;
        var now = DateTime.UtcNow;
        var consent = new Consent
        {
            Id = Guid.NewGuid(),
            TenantId = _tenant.TenantId,
            PatientId = command.PatientId.ToString(),
            ConsentType = req.ConsentType,
            SignedAt = now,
            SignedBy = req.SignedBy,
            DocumentFileId = req.DocumentFileId,
            CreatedAt = now,
            CreatedBy = _currentUser.UserId,
            UpdatedAt = now
        };

        _db.Consents.Add(consent);
        await _db.SaveChangesAsync(cancellationToken);

        return Result<ConsentResponse>.Success(new ConsentResponse(
            consent.Id, consent.PatientId, consent.ConsentType, now, req.SignedBy, null, null));
    }
}
