using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.Encounters;

public record ListEncountersQuery(
    string? PatientId,
    string? DoctorId,
    string? RoomId,
    string? Status,
    string? EncounterType,
    DateOnly? DateFrom,
    DateOnly? DateTo,
    int Page,
    int PageSize,
    /// <summary>HIS-002: tim theo ten benh nhan (khong phan biet hoa thuong).</summary>
    string? Q = null)
    : IRequest<Result<PagedResult<EncounterResponse>>>;

/// <summary>
/// HIS-002: pham vi xem danh sach luot kham theo bac si (enforce o backend).
/// Bac si (khong kiem admin) CHI thay luot cua chinh minh + luot dang cho chua phan bac si
/// (hang cho chung truoc khi "Bat dau kham"); tham so doctor_id client gui len bi bo qua.
/// </summary>
public static class EncounterDoctorScope
{
    public static bool IsDoctorOnly(IReadOnlyList<string> roleCodes, IReadOnlyList<string> roleNames)
    {
        var isDoctor = roleCodes.Any(r => r.Equals("bac_si", StringComparison.OrdinalIgnoreCase));
        var isAdmin = roleCodes.Any(r => r.Equals("admin", StringComparison.OrdinalIgnoreCase))
            || roleNames.Any(r => r.Contains("admin", StringComparison.OrdinalIgnoreCase)
                               || r.Contains("Quản trị", StringComparison.OrdinalIgnoreCase));
        return isDoctor && !isAdmin;
    }
}

public record GetEncounterDetailQuery(Guid EncounterId)
    : IRequest<Result<EncounterDetailResponse>>;

public record GetEncounterTimelineQuery(Guid EncounterId)
    : IRequest<Result<IReadOnlyList<TimelineEventDto>>>;

public record GetOver12hAlertsQuery()
    : IRequest<Result<IReadOnlyList<Over12hAlertDto>>>;
