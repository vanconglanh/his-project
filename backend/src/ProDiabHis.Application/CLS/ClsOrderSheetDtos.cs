using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.CLS;

// Tab Chi dinh: bang dich vu cua luot kham, luu 1 lan (them, sua, xoa, chi dinh truoc).

public record SheetPlanRequest(string Mode, DateOnly? Date);

/// <param name="Plan">Co gia tri: luu thanh chi dinh truoc, khong tao chi dinh hom nay</param>
/// <param name="FromPlannedId">Dong nay lay tu mot chi dinh truoc (dong do chuyen CONVERTED)</param>
public record SheetAddRequest(string Kind, string Code, int Quantity, string? Note, bool IsFree,
    SheetPlanRequest? Plan = null, Guid? FromPlannedId = null);

public record SheetUpdateRequest(Guid Id, string Kind, int Quantity, string? Note);

public record SheetRemoveRequest(Guid Id, string Kind);

public record SheetPlannedUpdateRequest(Guid Id, int Quantity, string? Note, SheetPlanRequest Plan);

public record SaveClsOrderSheetRequest(
    IReadOnlyList<SheetAddRequest>? Adds,
    IReadOnlyList<SheetUpdateRequest>? Updates,
    IReadOnlyList<SheetRemoveRequest>? Removes,
    IReadOnlyList<SheetPlannedUpdateRequest>? PlannedUpdates,
    IReadOnlyList<Guid>? PlannedRemoves);

public record SheetItemResponse(Guid Id, string Kind, string Code, string Name, string GroupKey, string GroupName,
    int Quantity, string? Note, decimal UnitPrice, bool IsFree, string Status, bool Locked, string? LockReason,
    Guid? RoundId, int? RoundNo);

public record PlannedServiceResponse(Guid Id, Guid EncounterId, string Kind, string Code, string Name,
    string GroupKey, string GroupName, int Quantity, string? Note, decimal UnitPrice, bool IsFree,
    string Mode, DateOnly? Date);

public record SheetFollowUpResponse(bool IsEnabled, DateOnly Date);

public record ClsOrderSheetResponse(
    IReadOnlyList<SheetItemResponse> Items,
    IReadOnlyList<PlannedServiceResponse> Planned,
    /// <summary>Chi dinh truoc tu cac luot kham cu, den hen; bac si bam them moi vao bang</summary>
    IReadOnlyList<PlannedServiceResponse> Due,
    SheetFollowUpResponse FollowUp);

public record ClsCatalogEntry(string Code, string Name, string Kind, string GroupKey, string GroupName, decimal UnitPrice);

public record ClsCatalogPackageItem(string Code, string Kind, int Quantity);

public record ClsCatalogPackage(Guid Id, string Name, IReadOnlyList<ClsCatalogPackageItem> Items, IReadOnlyList<string> Unmapped);

public record ClsCatalogResponse(IReadOnlyList<ClsCatalogEntry> Items, IReadOnlyList<ClsCatalogPackage> Packages);

public record GetClsOrderSheetQuery(Guid EncounterId) : IRequest<Result<ClsOrderSheetResponse>>;

public record SaveClsOrderSheetCommand(Guid EncounterId, SaveClsOrderSheetRequest Request)
    : IRequest<Result<ClsOrderSheetResponse>>, IEncounterScopedCommand;

public record GetClsCatalogQuery : IRequest<Result<ClsCatalogResponse>>;

public record ListPlannedServicesQuery(Guid EncounterId) : IRequest<Result<IReadOnlyList<PlannedServiceResponse>>>;

/// <summary>Le tan: chi dinh truoc theo ngay rieng da den hen cua benh nhan</summary>
public record ListDuePlannedServicesQuery(Guid PatientId) : IRequest<Result<IReadOnlyList<PlannedServiceResponse>>>;

public record ReleaseFollowUpPlannedCommand(Guid EncounterId) : IRequest<Result<int>>, IEncounterScopedCommand;

/// <summary>Gia dich vu CLS theo danh muc.</summary>
public interface IClsPriceLookup
{
    Task<decimal> GetAsync(string kind, string code, CancellationToken ct = default);
}

/// <summary>Dung cho module Tai kham: cac dich vu dang gan voi lich tai kham cua luot kham.</summary>
public interface IPlannedServices
{
    Task<IReadOnlyList<PlannedServiceResponse>> ListFollowUpLinkedAsync(Guid encounterId, CancellationToken ct = default);

    /// <summary>Dua cac dich vu gan lich tai kham ve thuc hien hom nay. Tra so dich vu da chuyen.</summary>
    Task<Result<int>> ReleaseFollowUpLinkedAsync(Guid encounterId, CancellationToken ct = default);
}
