using Dapper;
using MediatR;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Encounters.FollowUps;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.CLS;

public class GetClsOrderSheetQueryHandler : IRequestHandler<GetClsOrderSheetQuery, Result<ClsOrderSheetResponse>>
{
    /// <summary>Khach den som vai ngay van thay dich vu hen theo lich tai kham</summary>
    private const int EarlyDays = 7;

    private readonly ClsOrderSheetStore _store;
    private readonly IFollowUpService _followUp;

    public GetClsOrderSheetQueryHandler(ClsOrderSheetStore store, IFollowUpService followUp)
    { _store = store; _followUp = followUp; }

    public async Task<Result<ClsOrderSheetResponse>> Handle(GetClsOrderSheetQuery q, CancellationToken ct)
    {
        var enc = await _store.FindEncounterAsync(q.EncounterId);
        if (enc is null) return Result<ClsOrderSheetResponse>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");

        var state = await _followUp.GetEffectiveAsync(q.EncounterId, ct);
        if (state is null) return Result<ClsOrderSheetResponse>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");
        var items = (await _store.LoadOrdersAsync(q.EncounterId)).Select(o =>
        {
            var (key, name) = ClsOrderSheetRules.Group(o.Kind, o.Modality);
            return new SheetItemResponse(Guid.Parse(o.Id), o.Kind, o.Code, o.Name, key, name, o.Quantity, o.Note,
                o.UnitPrice, o.IsFree, o.Status, o.LockReason is not null, o.LockReason,
                o.RoundId is null ? null : Guid.Parse(o.RoundId), o.RoundNo);
        }).ToList();
        var planned = (await _store.LoadPlannedAsync(q.EncounterId)).Select(p => p.ToResponse(state.Date)).ToList();

        var today = VnToday();
        var due = new List<PlannedServiceResponse>();
        foreach (var g in (await _store.LoadPlannedOfPatientAsync(enc.Value.PatientId, enc.Value.Id)).GroupBy(p => p.EncounterId))
        {
            var source = g.Any(p => p.Mode == PlannedServiceMode.FollowUp)
                ? (await _followUp.GetEffectiveAsync(Guid.Parse(g.Key), ct))?.Date : (DateOnly?)null;
            due.AddRange(g.Select(p => p.ToResponse(source)).Where(p => p.Date is null
                || p.Date <= (p.Mode == PlannedServiceMode.FollowUp ? today.AddDays(EarlyDays) : today)));
        }

        return Result<ClsOrderSheetResponse>.Success(new ClsOrderSheetResponse(items, planned, due,
            new SheetFollowUpResponse(state.IsEnabled, state.Date)));
    }

    internal static DateOnly VnToday() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
}

public class SaveClsOrderSheetCommandHandler : IRequestHandler<SaveClsOrderSheetCommand, Result<ClsOrderSheetResponse>>
{
    private readonly ClsOrderSheetStore _store;
    private readonly IFollowUpService _followUp;
    private readonly IMediator _mediator;

    public SaveClsOrderSheetCommandHandler(ClsOrderSheetStore store, IFollowUpService followUp, IMediator mediator)
    { _store = store; _followUp = followUp; _mediator = mediator; }

    public async Task<Result<ClsOrderSheetResponse>> Handle(SaveClsOrderSheetCommand cmd, CancellationToken ct)
    {
        var enc = await _store.FindEncounterAsync(cmd.EncounterId);
        if (enc is null) return Result<ClsOrderSheetResponse>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");

        // Dong chi dinh truoc khong doi cach/ngay thi khong kiem tra lai (vd ngay rieng da toi)
        var current = (await _store.LoadPlannedAsync(cmd.EncounterId)).ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        var plans = (cmd.Request.Adds ?? []).Where(a => a.Plan is not null).Select(a => a.Plan!)
            .Concat((cmd.Request.PlannedUpdates ?? []).Where(u => !current.TryGetValue(u.Id.ToString(), out var p)
                || p.Mode != u.Plan.Mode
                || (u.Plan.Mode == PlannedServiceMode.Date
                    && (p.PlannedDate is null || DateOnly.FromDateTime(p.PlannedDate.Value) != u.Plan.Date)))
                .Select(u => u.Plan)).ToList();
        if (plans.Count > 0)
        {
            var enabled = (await _followUp.GetEffectiveAsync(cmd.EncounterId, ct))?.IsEnabled == true;
            foreach (var plan in plans)
            {
                var check = ClsOrderSheetRules.ValidatePlan(plan, enabled, GetClsOrderSheetQueryHandler.VnToday());
                if (!check.IsSuccess)
                    return Result<ClsOrderSheetResponse>.Failure(check.ErrorCode!, check.ErrorMessage!);
            }
        }

        var saved = await _store.SaveAsync(cmd.EncounterId, enc.Value.PatientId, cmd.Request, ct);
        if (!saved.IsSuccess)
            return Result<ClsOrderSheetResponse>.Failure(saved.ErrorCode!, saved.ErrorMessage!, saved.ErrorDetails);
        if (plans.Any(x => x.Mode == PlannedServiceMode.FollowUp))
            await _followUp.EnsureSavedAsync(cmd.EncounterId, ct);
        return await _mediator.Send(new GetClsOrderSheetQuery(cmd.EncounterId), ct);
    }
}

public class ClsPriceLookup : IClsPriceLookup
{
    private readonly IDapperConnectionFactory _db;
    public ClsPriceLookup(IDapperConnectionFactory db) => _db = db;

    public async Task<decimal> GetAsync(string kind, string code, CancellationToken ct = default)
    {
        using var conn = _db.CreateConnection();
        var table = kind == ClsOrderKind.Lab ? "diab_his_dict_lab_tests" : "diab_his_dict_rad_procedures";
        return await conn.ExecuteScalarAsync<decimal?>($"SELECT default_price FROM {table} WHERE code=@Code", new { Code = code }) ?? 0m;
    }
}

public class PlannedServices : IPlannedServices
{
    private readonly ClsOrderSheetStore _store;

    // Khong phu thuoc IFollowUpService de module Tai kham goi nguoc lai khong bi vong
    public PlannedServices(ClsOrderSheetStore store) => _store = store;

    public async Task<IReadOnlyList<PlannedServiceResponse>> ListFollowUpLinkedAsync(Guid encounterId, CancellationToken ct = default)
        => (await _store.LoadPlannedAsync(encounterId)).Where(p => p.Mode == PlannedServiceMode.FollowUp)
            .Select(p => p.ToResponse(null)).ToList();

    public async Task<Result<int>> ReleaseFollowUpLinkedAsync(Guid encounterId, CancellationToken ct = default)
    {
        var enc = await _store.FindEncounterAsync(encounterId);
        if (enc is null) return Result<int>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");
        var linked = await ListFollowUpLinkedAsync(encounterId, ct);
        if (linked.Count == 0) return Result<int>.Success(0);

        var adds = linked.Select(p => new SheetAddRequest(p.Kind, p.Code, p.Quantity, p.Note, p.IsFree, null, p.Id)).ToList();
        var saved = await _store.SaveAsync(encounterId, enc.Value.PatientId,
            new SaveClsOrderSheetRequest(adds, null, null, null, null), ct);
        return saved.IsSuccess
            ? Result<int>.Success(linked.Count)
            : Result<int>.Failure(saved.ErrorCode!, saved.ErrorMessage!);
    }
}

public class ReleaseFollowUpPlannedCommandHandler : IRequestHandler<ReleaseFollowUpPlannedCommand, Result<int>>
{
    private readonly IPlannedServices _planned;
    public ReleaseFollowUpPlannedCommandHandler(IPlannedServices planned) => _planned = planned;

    public Task<Result<int>> Handle(ReleaseFollowUpPlannedCommand cmd, CancellationToken ct)
        => _planned.ReleaseFollowUpLinkedAsync(cmd.EncounterId, ct);
}

public class ListPlannedServicesQueryHandler
    : IRequestHandler<ListPlannedServicesQuery, Result<IReadOnlyList<PlannedServiceResponse>>>
{
    private readonly ClsOrderSheetStore _store;
    private readonly IFollowUpService _followUp;

    public ListPlannedServicesQueryHandler(ClsOrderSheetStore store, IFollowUpService followUp)
    { _store = store; _followUp = followUp; }

    public async Task<Result<IReadOnlyList<PlannedServiceResponse>>> Handle(ListPlannedServicesQuery q, CancellationToken ct)
    {
        if (await _store.FindEncounterAsync(q.EncounterId) is null)
            return Result<IReadOnlyList<PlannedServiceResponse>>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");
        var date = (await _followUp.GetEffectiveAsync(q.EncounterId, ct))?.Date;
        return Result<IReadOnlyList<PlannedServiceResponse>>.Success(
            (await _store.LoadPlannedAsync(q.EncounterId)).Select(p => p.ToResponse(date)).ToList());
    }
}

public class ListDuePlannedServicesQueryHandler
    : IRequestHandler<ListDuePlannedServicesQuery, Result<IReadOnlyList<PlannedServiceResponse>>>
{
    private readonly ClsOrderSheetStore _store;
    public ListDuePlannedServicesQueryHandler(ClsOrderSheetStore store) => _store = store;

    public async Task<Result<IReadOnlyList<PlannedServiceResponse>>> Handle(ListDuePlannedServicesQuery q, CancellationToken ct)
    {
        var today = GetClsOrderSheetQueryHandler.VnToday();
        var list = (await _store.LoadPlannedOfPatientAsync(q.PatientId.ToString(), null))
            .Where(p => p.Mode == PlannedServiceMode.Date).Select(p => p.ToResponse(null))
            .Where(p => p.Date <= today).ToList();
        return Result<IReadOnlyList<PlannedServiceResponse>>.Success(list);
    }
}

public class GetClsCatalogQueryHandler : IRequestHandler<GetClsCatalogQuery, Result<ClsCatalogResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ITenantProvider _tenant;

    public GetClsCatalogQueryHandler(IDapperConnectionFactory db, ITenantProvider tenant)
    { _db = db; _tenant = tenant; }

    public async Task<Result<ClsCatalogResponse>> Handle(GetClsCatalogQuery q, CancellationToken ct)
    {
        using var conn = _db.CreateConnection();
        var items = new List<ClsCatalogEntry>();
        foreach (var r in await conn.QueryAsync<dynamic>(
            "SELECT code, name, default_price FROM diab_his_dict_lab_tests WHERE is_active=1 ORDER BY name"))
            items.Add(Entry("LAB", (string)r.code, (string)r.name, null, (decimal?)r.default_price));
        foreach (var r in await conn.QueryAsync<dynamic>(
            "SELECT code, name, modality, default_price FROM diab_his_dict_rad_procedures WHERE is_active=1 ORDER BY name"))
            items.Add(Entry("RAD", (string)r.code, (string)r.name, (string?)r.modality, (decimal?)r.default_price));

        // Goi dich vu gom dich vu tinh tien: khop voi danh muc CLS theo ma, khong thay thi theo ten
        var byCode = items.GroupBy(i => i.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var byName = items.GroupBy(i => ClsOrderSheetRules.NormalizeName(i.Name)).ToDictionary(g => g.Key, g => g.First());
        var rows = await conn.QueryAsync<dynamic>(@"
            SELECT p.id AS pid, p.name AS pname, s.code, s.name, i.quantity
            FROM diab_his_bil_service_packages p
            JOIN diab_his_bil_service_package_items i ON i.package_id = p.id
            JOIN diab_his_bil_services s ON s.id = i.service_id AND s.tenant_id = p.tenant_id
            WHERE p.tenant_id=@TId AND p.is_active=1 AND p.deleted_at IS NULL AND s.deleted_at IS NULL
              AND (p.valid_from IS NULL OR p.valid_from <= @Today) AND (p.valid_to IS NULL OR p.valid_to >= @Today)
            ORDER BY p.name, s.name",
            new { TId = _tenant.TenantId, Today = GetClsOrderSheetQueryHandler.VnToday().ToDateTime(TimeOnly.MinValue) });
        var packages = rows.GroupBy(r => ((string)r.pid, (string)r.pname)).Select(g =>
        {
            var mapped = new Dictionary<string, ClsCatalogPackageItem>();
            var unmapped = new List<string>();
            foreach (var r in g)
            {
                string code = (string)r.code, name = (string)r.name;
                var hit = byCode.GetValueOrDefault(code) ?? byName.GetValueOrDefault(ClsOrderSheetRules.NormalizeName(name));
                if (hit is null) unmapped.Add(name);
                else mapped[$"{hit.Kind}:{hit.Code}"] = new ClsCatalogPackageItem(hit.Code, hit.Kind, Math.Max(1, Convert.ToInt32(r.quantity)));
            }
            return new ClsCatalogPackage(Guid.Parse(g.Key.Item1), g.Key.Item2, mapped.Values.ToList(), unmapped);
        }).ToList();

        return Result<ClsCatalogResponse>.Success(new ClsCatalogResponse(items, packages));
    }

    private static ClsCatalogEntry Entry(string kind, string code, string name, string? modality, decimal? price)
    {
        var (key, group) = ClsOrderSheetRules.Group(kind, modality);
        return new ClsCatalogEntry(code, name, kind, key, group, price ?? 0m);
    }
}
