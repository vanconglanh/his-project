using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.Pharmacy.Drugs;

// --- Commands & Queries -------------------------------------------------
public record ListDrugsQuery(string? Q, string? Status, bool? RequiresPrescription, string? AtcCode, int? CategoryId, int Page, int PageSize, string? ItemType = null)
    : IRequest<Result<PagedResult<DrugMasterResponse>>>;
public record GetDrugQuery(string Id) : IRequest<Result<DrugMasterResponse>>;
public record CreateDrugCommand(DrugMasterRequest Request) : IRequest<Result<DrugMasterResponse>>;
public record UpdateDrugCommand(string Id, DrugMasterRequest Request) : IRequest<Result<DrugMasterResponse>>;
public record DeleteDrugCommand(string Id) : IRequest<Result<bool>>;
public record ImportDrugsCommand(System.IO.Stream ExcelStream, string Mode) : IRequest<Result<DrugImportSummary>>;
public record SearchDrugsQuery(string Q, int Limit, string? ItemType = null, bool WithStock = false, bool RetailOnly = false) : IRequest<Result<IReadOnlyList<DrugMasterResponse>>>;
public record GetEquivalentDrugsQuery(string Id) : IRequest<Result<IReadOnlyList<DrugMasterResponse>>>;
public record GetDrugInteractionsQuery(string Id) : IRequest<Result<IReadOnlyList<DdiRule>>>;
public record ListDrugCategoriesQuery : IRequest<Result<IReadOnlyList<DrugCategory>>>;
public record CreateDrugCategoryCommand(DrugCategoryCreateRequest Request) : IRequest<Result<DrugCategory>>;
public record SyncCucQldCommand(string Mode, DateTime? Since) : IRequest<Result<SyncJobResponse>>;

// --- Handlers -------------------------------------------------------------
public class ListDrugsHandler : IRequestHandler<ListDrugsQuery, Result<PagedResult<DrugMasterResponse>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;

    public ListDrugsHandler(IDapperConnectionFactory db, ICurrentUser currentUser) { _db = db; _currentUser = currentUser; }

    public async Task<Result<PagedResult<DrugMasterResponse>>> Handle(ListDrugsQuery q, CancellationToken ct)
    {
        using var conn = ((IDbConnection)_db.CreateConnection());
        var tenantId = _currentUser.TenantId!.Value;
        var offset = (q.Page - 1) * q.PageSize;

        var where = new List<string> { "d.tenant_id = @tenantId", "d.deleted_at IS NULL" };
        var prm = new DynamicParameters();
        prm.Add("tenantId", tenantId); prm.Add("offset", offset); prm.Add("limit", q.PageSize);

        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            where.Add("(d.name LIKE @q OR d.code LIKE @q OR d.generic_name LIKE @q)");
            prm.Add("q", $"%{q.Q}%");
        }
        if (!string.IsNullOrWhiteSpace(q.Status)) { where.Add("d.status = @status"); prm.Add("status", q.Status); }
        if (q.RequiresPrescription.HasValue) { where.Add("d.requires_prescription = @rx"); prm.Add("rx", q.RequiresPrescription.Value ? 1 : 0); }
        if (!string.IsNullOrWhiteSpace(q.AtcCode)) { where.Add("d.atc_code = @atcCode"); prm.Add("atcCode", q.AtcCode); }
        if (!string.IsNullOrWhiteSpace(q.ItemType)) { where.Add("d.item_type = @itemType"); prm.Add("itemType", q.ItemType); }

        var wc = string.Join(" AND ", where);
        var total = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM diab_his_pha_drugs d WHERE {wc}", prm);

        var rows = await conn.QueryAsync<DrugRow>(
            $@"SELECT d.ID as Id, d.tenant_id as TenantId, d.code as Code,
                      d.name as NameVi, d.name_en as NameEn, d.generic_name as GenericName,
                      d.atc_code as AtcCode, d.strength as Strength, d.unit as Unit,
                      d.form as Form, d.manufacturer as Manufacturer, d.country as Country,
                      d.price as Price, d.category_id as CategoryId,
                      -- BM-73: doc requires_rx (canonical, bo 9005) truoc, fallback sang requires_prescription (legacy)
                      -- tranh phan loai sai khi chi co 1 trong 2 cot duoc ghi
                      COALESCE(d.requires_rx, d.requires_prescription, 0) as RequiresPrescription,
                      d.is_psychotropic as IsPsychotropic, d.is_narcotic as IsNarcotic,
                      d.dtqg_drug_code as DtqgDrugCode, d.status as Status,
                      d.route as Route, d.bhyt_code as BhytCode,
                      d.item_type as ItemType, d.pack_unit as PackUnit, d.pack_factor as PackFactor, d.pack_desc as PackDesc,
                      d.pack_price as PackPrice, d.pack_price_overridden as PackPriceOverridden, d.min_stock as MinStock,
                      d.track_lot as TrackLot, d.usage_kind as UsageKind, d.tpcn_ingredients as TpcnIngredients,
                      d.tpcn_announce_no as TpcnAnnounceNo, d.storage_condition as StorageCondition,
                      d.mandatory_warning as MandatoryWarning, d.allow_retail as AllowRetail,
                      d.created_at as CreatedAt, d.updated_at as UpdatedAt,
                      (SELECT COUNT(*) FROM diab_his_pha_ddi_rules r WHERE (r.drug1_id = d.ID OR r.drug2_id = d.ID) AND r.deleted_at IS NULL) as InteractionsCount
               FROM diab_his_pha_drugs d WHERE {wc}
               ORDER BY d.name ASC LIMIT @limit OFFSET @offset", prm);

        var items = rows.Select(MapDrug).ToList();
        return Result<PagedResult<DrugMasterResponse>>.Success(new PagedResult<DrugMasterResponse>(items, q.Page, q.PageSize, total));
    }

    private static DrugMasterResponse MapDrug(DrugRow r) =>
        new(r.Id?.ToString() ?? "", r.TenantId, r.Code ?? "", r.NameVi ?? "", r.NameEn, r.GenericName,
            r.AtcCode, r.Strength, r.Unit ?? "", r.Form, r.Manufacturer, r.Country,
            r.Price, r.CategoryId, Convert.ToBoolean(r.RequiresPrescription), Convert.ToBoolean(r.IsPsychotropic), Convert.ToBoolean(r.IsNarcotic),
            r.DtqgDrugCode, r.Status ?? "ACTIVE", r.InteractionsCount, r.CreatedAt, r.UpdatedAt,
            r.Route, r.BhytCode, r.DrugCategory, r.ItemType ?? "THUOC", r.PackUnit, r.PackFactor ?? 1, r.PackDesc, r.PackPrice,
            Convert.ToBoolean(r.PackPriceOverridden ?? 0), r.MinStock, Convert.ToBoolean(r.TrackLot ?? 1), r.UsageKind ?? "SALE",
            r.TpcnIngredients, r.TpcnAnnounceNo, r.StorageCondition, r.MandatoryWarning, Convert.ToBoolean(r.AllowRetail ?? 0));
}

public class GetDrugHandler : IRequestHandler<GetDrugQuery, Result<DrugMasterResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;

    public GetDrugHandler(IDapperConnectionFactory db, ICurrentUser currentUser) { _db = db; _currentUser = currentUser; }

    public async Task<Result<DrugMasterResponse>> Handle(GetDrugQuery q, CancellationToken ct)
    {
        using var conn = ((IDbConnection)_db.CreateConnection());
        var tenantId = _currentUser.TenantId!.Value;

        var row = await conn.QueryFirstOrDefaultAsync<DrugRow>(
            @"SELECT d.ID as Id, d.tenant_id as TenantId, d.code as Code,
                     d.name as NameVi, d.name_en as NameEn, d.generic_name as GenericName,
                     d.atc_code as AtcCode, d.strength as Strength, d.unit as Unit,
                     d.form as Form, d.manufacturer as Manufacturer, d.country as Country,
                     d.price as Price, d.category_id as CategoryId,
                     COALESCE(d.requires_rx, d.requires_prescription, 0) as RequiresPrescription,
                     d.is_psychotropic as IsPsychotropic, d.is_narcotic as IsNarcotic,
                     d.dtqg_drug_code as DtqgDrugCode, d.status as Status,
                     d.route as Route, d.bhyt_code as BhytCode,
                      d.item_type as ItemType, d.pack_unit as PackUnit, d.pack_factor as PackFactor, d.pack_desc as PackDesc,
                      d.pack_price as PackPrice, d.pack_price_overridden as PackPriceOverridden, d.min_stock as MinStock,
                      d.track_lot as TrackLot, d.usage_kind as UsageKind, d.tpcn_ingredients as TpcnIngredients,
                      d.tpcn_announce_no as TpcnAnnounceNo, d.storage_condition as StorageCondition,
                      d.mandatory_warning as MandatoryWarning, d.allow_retail as AllowRetail,
                     d.created_at as CreatedAt, d.updated_at as UpdatedAt,
                     (SELECT COUNT(*) FROM diab_his_pha_ddi_rules r WHERE (r.drug1_id = d.ID OR r.drug2_id = d.ID) AND r.deleted_at IS NULL) as InteractionsCount
              FROM diab_his_pha_drugs d
              WHERE d.id = @id AND d.tenant_id = @tenantId AND d.deleted_at IS NULL",
            new { id = q.Id, tenantId });

        if (row == null)
            return Result<DrugMasterResponse>.Failure("DRUG_NOT_FOUND", "Không tìm thấy thuốc.");

        return Result<DrugMasterResponse>.Success(new DrugMasterResponse(
            row.Id?.ToString() ?? "", row.TenantId, row.Code ?? "", row.NameVi ?? "", row.NameEn, row.GenericName,
            row.AtcCode, row.Strength, row.Unit ?? "", row.Form, row.Manufacturer, row.Country,
            row.Price, row.CategoryId, Convert.ToBoolean(row.RequiresPrescription), Convert.ToBoolean(row.IsPsychotropic), Convert.ToBoolean(row.IsNarcotic),
            row.DtqgDrugCode, row.Status ?? "ACTIVE", row.InteractionsCount, row.CreatedAt, row.UpdatedAt,
            row.Route, row.BhytCode, row.DrugCategory, row.ItemType ?? "THUOC", row.PackUnit, row.PackFactor ?? 1, row.PackDesc, row.PackPrice,
            Convert.ToBoolean(row.PackPriceOverridden ?? 0), row.MinStock, Convert.ToBoolean(row.TrackLot ?? 1), row.UsageKind ?? "SALE",
            row.TpcnIngredients, row.TpcnAnnounceNo, row.StorageCondition, row.MandatoryWarning, Convert.ToBoolean(row.AllowRetail ?? 0)));
    }
}

public class CreateDrugHandler : IRequestHandler<CreateDrugCommand, Result<DrugMasterResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;

    public CreateDrugHandler(IDapperConnectionFactory db, ICurrentUser currentUser) { _db = db; _currentUser = currentUser; }

    public async Task<Result<DrugMasterResponse>> Handle(CreateDrugCommand cmd, CancellationToken ct)
    {
        using var conn = ((IDbConnection)_db.CreateConnection());
        var tenantId = _currentUser.TenantId!.Value;
        var r = cmd.Request;

        var itemType = DrugItemRules.NormalizeType(r.ItemType);
        var pack = DrugItemRules.ResolvePack(r);
        // HIS-044 / K-104: ma hang tu sinh TH/TP/VT + so thu tu, khong nhan ma nhap tay.
        if (conn.State != ConnectionState.Open) conn.Open();
        using var tx = conn.BeginTransaction();
        var code = await DrugItemRules.NextCodeAsync(conn, tx, tenantId, itemType);

        var newId = Guid.NewGuid().ToString();
        await conn.ExecuteAsync(
            // BUG-03: ghi ca `name` (cot chuan 9005) LAN `name_vi` (giu dong bo).
            @"INSERT INTO diab_his_pha_drugs (id, tenant_id, code, name, name_vi, name_en, generic_name, atc_code, strength, unit, form,
              manufacturer, country, price, category_id, requires_prescription, is_psychotropic, is_narcotic, dtqg_drug_code, status,
              item_type, pack_unit, pack_factor, pack_desc, pack_price, pack_price_overridden, min_stock, track_lot, usage_kind,
              tpcn_ingredients, tpcn_announce_no, storage_condition, mandatory_warning, allow_retail, created_at, updated_at)
              VALUES (@newId, @tenantId, @code, @nameVi, @nameVi, @nameEn, @genericName, @atcCode, @strength, @unit, @form,
              @manufacturer, @country, @price, @categoryId, @rx, @psycho, @narcotic, @dtqgCode, @status,
              @itemType, @packUnit, @packFactor, @packDesc, @packPrice, @packOverridden, @minStock, @trackLot, @usageKind,
              @tpcnIngredients, @tpcnAnnounceNo, @storageCondition, @mandatoryWarning, @allowRetail, NOW(), NOW())",
            new { newId, tenantId, code, nameVi = r.NameVi, nameEn = r.NameEn, genericName = r.GenericName,
                  atcCode = r.AtcCode, strength = r.Strength, unit = r.Unit, form = r.Form,
                  manufacturer = r.Manufacturer, country = r.Country, price = pack.UnitPrice, categoryId = r.CategoryId,
                  rx = itemType == "THUOC" && r.RequiresPrescription ? 1 : 0, psycho = r.IsPsychotropic ? 1 : 0,
                  narcotic = r.IsNarcotic ? 1 : 0, dtqgCode = r.DtqgDrugCode, status = r.Status,
                  itemType, packUnit = r.PackUnit, packFactor = pack.Factor, packDesc = r.PackDesc,
                  packPrice = pack.PackPrice, packOverridden = pack.Overridden ? 1 : 0, minStock = r.MinStock,
                  trackLot = (r.TrackLot ?? true) ? 1 : 0, usageKind = r.UsageKind == "CONSUME" ? "CONSUME" : "SALE",
                  tpcnIngredients = r.TpcnIngredients, tpcnAnnounceNo = r.TpcnAnnounceNo,
                  storageCondition = r.StorageCondition, mandatoryWarning = r.MandatoryWarning,
                  allowRetail = (r.AllowRetail ?? false) ? 1 : 0 }, tx);
        tx.Commit();

        return await new GetDrugHandler(_db, _currentUser).Handle(new GetDrugQuery(newId), ct);
    }
}

public class UpdateDrugHandler : IRequestHandler<UpdateDrugCommand, Result<DrugMasterResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;

    public UpdateDrugHandler(IDapperConnectionFactory db, ICurrentUser currentUser) { _db = db; _currentUser = currentUser; }

    public async Task<Result<DrugMasterResponse>> Handle(UpdateDrugCommand cmd, CancellationToken ct)
    {
        using var conn = ((IDbConnection)_db.CreateConnection());
        var tenantId = _currentUser.TenantId!.Value;
        var r = cmd.Request;

        var exists = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM diab_his_pha_drugs WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
            new { id = cmd.Id, tenantId });
        if (exists == 0)
            return Result<DrugMasterResponse>.Failure("DRUG_NOT_FOUND", "Không tìm thấy thuốc.");

        var pack = DrugItemRules.ResolvePack(r);
        await conn.ExecuteAsync(
            @"UPDATE diab_his_pha_drugs SET name=@nameVi, name_vi=@nameVi, name_en=@nameEn, generic_name=@genericName,
              atc_code=@atcCode, strength=@strength, unit=@unit, form=@form, manufacturer=@manufacturer,
              country=@country, price=@price, category_id=@categoryId, requires_prescription=@rx,
              is_psychotropic=@psycho, is_narcotic=@narcotic, dtqg_drug_code=@dtqgCode, status=@status,
              item_type=COALESCE(@itemType, item_type), pack_unit=@packUnit, pack_factor=@packFactor, pack_desc=@packDesc,
              pack_price=@packPrice, pack_price_overridden=@packOverridden, min_stock=@minStock,
              track_lot=COALESCE(@trackLot, track_lot), usage_kind=COALESCE(@usageKind, usage_kind),
              tpcn_ingredients=@tpcnIngredients, tpcn_announce_no=@tpcnAnnounceNo, storage_condition=@storageCondition,
              mandatory_warning=@mandatoryWarning, allow_retail=COALESCE(@allowRetail, allow_retail), updated_at=NOW()
              WHERE id=@id AND tenant_id=@tenantId",
            new { nameVi = r.NameVi, nameEn = r.NameEn, genericName = r.GenericName, atcCode = r.AtcCode,
                  strength = r.Strength, unit = r.Unit, form = r.Form, manufacturer = r.Manufacturer,
                  country = r.Country, price = pack.UnitPrice, categoryId = r.CategoryId,
                  rx = r.RequiresPrescription ? 1 : 0, psycho = r.IsPsychotropic ? 1 : 0,
                  narcotic = r.IsNarcotic ? 1 : 0, dtqgCode = r.DtqgDrugCode, status = r.Status,
                  itemType = r.ItemType is null ? null : DrugItemRules.NormalizeType(r.ItemType),
                  packUnit = r.PackUnit, packFactor = pack.Factor, packDesc = r.PackDesc,
                  packPrice = pack.PackPrice, packOverridden = pack.Overridden ? 1 : 0, minStock = r.MinStock,
                  trackLot = r.TrackLot is null ? (int?)null : (r.TrackLot.Value ? 1 : 0),
                  usageKind = r.UsageKind is null ? null : (r.UsageKind == "CONSUME" ? "CONSUME" : "SALE"),
                  tpcnIngredients = r.TpcnIngredients, tpcnAnnounceNo = r.TpcnAnnounceNo,
                  storageCondition = r.StorageCondition, mandatoryWarning = r.MandatoryWarning,
                  allowRetail = r.AllowRetail is null ? (int?)null : (r.AllowRetail.Value ? 1 : 0),
                  id = cmd.Id, tenantId });

        return await new GetDrugHandler(_db, _currentUser).Handle(new GetDrugQuery(cmd.Id), ct);
    }
}

public class DeleteDrugHandler : IRequestHandler<DeleteDrugCommand, Result<bool>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;

    public DeleteDrugHandler(IDapperConnectionFactory db, ICurrentUser currentUser) { _db = db; _currentUser = currentUser; }

    public async Task<Result<bool>> Handle(DeleteDrugCommand cmd, CancellationToken ct)
    {
        using var conn = ((IDbConnection)_db.CreateConnection());
        var tenantId = _currentUser.TenantId!.Value;

        var rows = await conn.ExecuteAsync(
            "UPDATE diab_his_pha_drugs SET deleted_at = NOW(), updated_at = NOW() WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
            new { id = cmd.Id, tenantId });

        return rows == 0
            ? Result<bool>.Failure("DRUG_NOT_FOUND", "Không tìm thấy thuốc.")
            : Result<bool>.Success(true);
    }
}

public class ImportDrugsHandler : IRequestHandler<ImportDrugsCommand, Result<DrugImportSummary>>
{
    private readonly IExcelImporter _importer;
    private readonly ICurrentUser _currentUser;

    public ImportDrugsHandler(IExcelImporter importer, ICurrentUser currentUser) { _importer = importer; _currentUser = currentUser; }

    public async Task<Result<DrugImportSummary>> Handle(ImportDrugsCommand cmd, CancellationToken ct)
    {
        var tenantId = _currentUser.TenantId!.Value;
        var importResult = await _importer.ImportDrugsAsync(cmd.ExcelStream, cmd.Mode, tenantId, 0, ct);
        var summary = new DrugImportSummary(
            importResult.TotalRows, importResult.Inserted, importResult.Updated, importResult.Failed,
            importResult.Errors.Select(e => new DrugImportRowError(e.Row, e.Message)).ToList());
        return Result<DrugImportSummary>.Success(summary);
    }
}

public class SearchDrugsHandler : IRequestHandler<SearchDrugsQuery, Result<IReadOnlyList<DrugMasterResponse>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;
    private readonly IBranchProvider _branch;

    public SearchDrugsHandler(IDapperConnectionFactory db, ICurrentUser currentUser, IBranchProvider branch)
    {
        _db = db; _currentUser = currentUser; _branch = branch;
    }

    public async Task<Result<IReadOnlyList<DrugMasterResponse>>> Handle(SearchDrugsQuery q, CancellationToken ct)
    {
        using var conn = ((IDbConnection)_db.CreateConnection());
        var tenantId = _currentUser.TenantId!.Value;
        var prm = new DynamicParameters();
        prm.Add("tenantId", tenantId);
        prm.Add("q", $"%{q.Q}%");
        prm.Add("limit", Math.Min(q.Limit, 50));

        // An/hien thuoc theo chi nhanh (migration 9185): loc bo thuoc bi tat o chi nhanh hien tai.
        // Chi ap dung khi co branch context cu the va khong bo qua filter (admin cross-view thay tat ca).
        var visibilityFilter = "";
        if (!_branch.IgnoreBranchFilter && _branch.BranchId > 0)
        {
            visibilityFilter = " AND " + BranchItemVisibilitySql.VisibleCondition(
                "diab_his_pha_drug_branch_prices", "drug_id", "d.ID");
            prm.Add("vTenantId", tenantId);
            prm.Add("vBranchId", _branch.BranchId);
            prm.Add("vAsOf", DateTime.Today.ToString("yyyy-MM-dd"));
        }

        // K-403: loc theo loai hang (toa TPCN chi tim TPCN, toa thuoc khong lay TPCN); K-407: chi hang ban le.
        var typeFilter = "";
        if (q.ItemType == "TPCN") typeFilter += " AND d.item_type = 'TPCN'";
        else if (q.ItemType == "NOT_TPCN") typeFilter += " AND d.item_type <> 'TPCN'";
        else if (!string.IsNullOrWhiteSpace(q.ItemType)) { typeFilter += " AND d.item_type = @itemType"; prm.Add("itemType", q.ItemType); }
        if (q.RetailOnly) typeFilter += " AND d.allow_retail = 1";

        var rows = await conn.QueryAsync<DrugRow>(
            $@"SELECT d.ID as Id, d.tenant_id as TenantId, d.code as Code,
                     d.name as NameVi, d.name_en as NameEn, d.generic_name as GenericName,
                     d.atc_code as AtcCode, d.strength as Strength, d.unit as Unit,
                     d.form as Form, d.manufacturer as Manufacturer, d.country as Country,
                     d.price as Price, d.category_id as CategoryId,
                     COALESCE(d.requires_rx, d.requires_prescription, 0) as RequiresPrescription,
                     d.is_psychotropic as IsPsychotropic, d.is_narcotic as IsNarcotic,
                     d.dtqg_drug_code as DtqgDrugCode, d.status as Status,
                     d.created_at as CreatedAt, d.updated_at as UpdatedAt, 0 as InteractionsCount, d.drug_category as DrugCategory, d.route as Route,
                     d.item_type as ItemType, d.pack_unit as PackUnit, d.pack_factor as PackFactor, d.pack_desc as PackDesc,
                     d.pack_price as PackPrice, d.pack_price_overridden as PackPriceOverridden, d.min_stock as MinStock,
                     d.track_lot as TrackLot, d.usage_kind as UsageKind, d.allow_retail as AllowRetail
              FROM diab_his_pha_drugs d
              WHERE d.tenant_id = @tenantId AND d.deleted_at IS NULL AND d.status = 'ACTIVE'
                AND (d.name LIKE @q OR d.code LIKE @q OR d.generic_name LIKE @q)
                {visibilityFilter}{typeFilter}
              ORDER BY d.name LIMIT @limit",
            prm);

        var items = rows.Select(r => new DrugMasterResponse(r.Id?.ToString() ?? "", r.TenantId, r.Code ?? "", r.NameVi ?? "", r.NameEn, r.GenericName,
            r.AtcCode, r.Strength, r.Unit ?? "", r.Form, r.Manufacturer, r.Country, r.Price, r.CategoryId,
            Convert.ToBoolean(r.RequiresPrescription), Convert.ToBoolean(r.IsPsychotropic), Convert.ToBoolean(r.IsNarcotic), r.DtqgDrugCode,
            r.Status ?? "ACTIVE", 0, r.CreatedAt, r.UpdatedAt, r.Route, null, r.DrugCategory,
            r.ItemType ?? "THUOC", r.PackUnit, r.PackFactor ?? 1, r.PackDesc, r.PackPrice,
            Convert.ToBoolean(r.PackPriceOverridden ?? 0), r.MinStock, Convert.ToBoolean(r.TrackLot ?? 1), r.UsageKind ?? "SALE",
            AllowRetail: Convert.ToBoolean(r.AllowRetail ?? 0))).ToList();

        // K-401/K-402: ton con han cua kho chi nhanh dang kham. Loi khi lay ton -> nhan "Chua ro ton", van ke duoc.
        if (q.WithStock && items.Count > 0)
        {
            Dictionary<string, decimal>? stock = null;
            if (!BranchSql.IsAllBranchesMode(_branch))
            {
                try
                {
                    var writeBranch = BranchSql.WriteBranch(_branch);
                    stock = (await conn.QueryAsync<(string DrugId, decimal Qty)>(
                        $@"SELECT CAST(drug_id AS CHAR) AS DrugId, COALESCE(SUM(quantity),0) AS Qty FROM diab_his_pha_stock
                           WHERE tenant_id = @tenantId AND drug_id IN @ids AND exp_date > CURDATE() AND {BranchSql.WriteCondition("")}
                           GROUP BY drug_id",
                        new { tenantId, ids = items.Select(i => i.Id).ToArray(), writeBranch }))
                        .ToDictionary(x => x.DrugId, x => x.Qty);
                }
                catch { stock = null; }
            }
            items = items.Select(i =>
            {
                decimal? onHand = stock == null ? null : stock.GetValueOrDefault(i.Id, 0m);
                return i with { StockOnHand = onHand, StockLabel = ProDiabHis.Application.Pharmacy.Dispensing.StockLabels.Classify(true, onHand, i.MinStock) };
            }).ToList();
        }

        return Result<IReadOnlyList<DrugMasterResponse>>.Success(items);
    }
}

public class GetEquivalentDrugsHandler : IRequestHandler<GetEquivalentDrugsQuery, Result<IReadOnlyList<DrugMasterResponse>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;

    public GetEquivalentDrugsHandler(IDapperConnectionFactory db, ICurrentUser currentUser) { _db = db; _currentUser = currentUser; }

    public async Task<Result<IReadOnlyList<DrugMasterResponse>>> Handle(GetEquivalentDrugsQuery q, CancellationToken ct)
    {
        using var conn = ((IDbConnection)_db.CreateConnection());
        var tenantId = _currentUser.TenantId!.Value;

        var atcCode = await conn.ExecuteScalarAsync<string>(
            "SELECT atc_code FROM diab_his_pha_drugs WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
            new { id = q.Id, tenantId });

        if (string.IsNullOrWhiteSpace(atcCode))
            return Result<IReadOnlyList<DrugMasterResponse>>.Success([]);

        var rows = await conn.QueryAsync<DrugRow>(
            @"SELECT d.ID as Id, d.tenant_id as TenantId, d.code as Code,
                     d.name as NameVi, d.name_en as NameEn, d.generic_name as GenericName,
                     d.atc_code as AtcCode, d.strength as Strength, d.unit as Unit,
                     d.form as Form, d.manufacturer as Manufacturer, d.country as Country,
                     d.price as Price, d.category_id as CategoryId,
                     COALESCE(d.requires_rx, d.requires_prescription, 0) as RequiresPrescription,
                     d.is_psychotropic as IsPsychotropic, d.is_narcotic as IsNarcotic,
                     d.dtqg_drug_code as DtqgDrugCode, d.status as Status,
                     d.created_at as CreatedAt, d.updated_at as UpdatedAt, 0 as InteractionsCount
              FROM diab_his_pha_drugs d
              WHERE d.tenant_id = @tenantId AND d.atc_code = @atcCode AND d.id != @id AND d.deleted_at IS NULL
              LIMIT 20",
            new { tenantId, atcCode, id = q.Id });

        var items = rows.Select(r => new DrugMasterResponse(r.Id?.ToString() ?? "", r.TenantId, r.Code ?? "", r.NameVi ?? "", r.NameEn, r.GenericName,
            r.AtcCode, r.Strength, r.Unit ?? "", r.Form, r.Manufacturer, r.Country, r.Price, r.CategoryId,
            Convert.ToBoolean(r.RequiresPrescription), Convert.ToBoolean(r.IsPsychotropic), Convert.ToBoolean(r.IsNarcotic), r.DtqgDrugCode,
            r.Status ?? "ACTIVE", 0, r.CreatedAt, r.UpdatedAt)).ToList();

        return Result<IReadOnlyList<DrugMasterResponse>>.Success(items);
    }
}

public class GetDrugInteractionsHandler : IRequestHandler<GetDrugInteractionsQuery, Result<IReadOnlyList<DdiRule>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;

    public GetDrugInteractionsHandler(IDapperConnectionFactory db, ICurrentUser currentUser) { _db = db; _currentUser = currentUser; }

    public async Task<Result<IReadOnlyList<DdiRule>>> Handle(GetDrugInteractionsQuery q, CancellationToken ct)
    {
        using var conn = ((IDbConnection)_db.CreateConnection());

        var rows = await conn.QueryAsync<dynamic>(
            @"SELECT r.id, r.drug1_id, d1.name as drug1_name, r.drug2_id, d2.name as drug2_name,
                     r.severity, r.description, r.evidence_level
              FROM diab_his_pha_ddi_rules r
              JOIN diab_his_pha_drugs d1 ON d1.id = r.drug1_id
              JOIN diab_his_pha_drugs d2 ON d2.id = r.drug2_id
              WHERE (r.drug1_id = @id OR r.drug2_id = @id) AND r.deleted_at IS NULL",
            new { id = q.Id });

        var rules = rows.Select(r => new DdiRule(
            ((object)r.id).ToString()!, ((object)r.drug1_id).ToString()!, (string)r.drug1_name,
            ((object)r.drug2_id).ToString()!, (string)r.drug2_name,
            (string)r.severity, (string)r.description, (string)r.evidence_level)).ToList();

        return Result<IReadOnlyList<DdiRule>>.Success(rules);
    }
}

public class ListDrugCategoriesHandler : IRequestHandler<ListDrugCategoriesQuery, Result<IReadOnlyList<DrugCategory>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;

    public ListDrugCategoriesHandler(IDapperConnectionFactory db, ICurrentUser currentUser) { _db = db; _currentUser = currentUser; }

    public async Task<Result<IReadOnlyList<DrugCategory>>> Handle(ListDrugCategoriesQuery q, CancellationToken ct)
    {
        using var conn = ((IDbConnection)_db.CreateConnection());
        var tenantId = _currentUser.TenantId!.Value;

        var rows = await conn.QueryAsync<dynamic>(
            "SELECT id, code, name, parent_id FROM diab_his_pha_drug_categories WHERE tenant_id = @tenantId AND deleted_at IS NULL ORDER BY name",
            new { tenantId });

        var cats = rows.Select(r => new DrugCategory((string)r.id, (string)r.code, (string)r.name, (string?)r.parent_id)).ToList();
        return Result<IReadOnlyList<DrugCategory>>.Success(cats);
    }
}

public class CreateDrugCategoryHandler : IRequestHandler<CreateDrugCategoryCommand, Result<DrugCategory>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;

    public CreateDrugCategoryHandler(IDapperConnectionFactory db, ICurrentUser currentUser) { _db = db; _currentUser = currentUser; }

    public async Task<Result<DrugCategory>> Handle(CreateDrugCategoryCommand cmd, CancellationToken ct)
    {
        using var conn = ((IDbConnection)_db.CreateConnection());
        var tenantId = _currentUser.TenantId!.Value;
        var id = Guid.NewGuid().ToString();

        await conn.ExecuteAsync(
            "INSERT INTO diab_his_pha_drug_categories (id, tenant_id, code, name, parent_id) VALUES (@id, @tenantId, @code, @name, @parentId)",
            new { id, tenantId, code = cmd.Request.Code, name = cmd.Request.Name, parentId = cmd.Request.ParentId });

        return Result<DrugCategory>.Success(new DrugCategory(id, cmd.Request.Code, cmd.Request.Name, cmd.Request.ParentId));
    }
}

public class SyncCucQldHandler : IRequestHandler<SyncCucQldCommand, Result<SyncJobResponse>>
{
    private readonly IDrugCucQldSync _sync;

    public SyncCucQldHandler(IDrugCucQldSync sync) { _sync = sync; }

    public async Task<Result<SyncJobResponse>> Handle(SyncCucQldCommand cmd, CancellationToken ct)
    {
        var jobId = await _sync.EnqueueSyncJobAsync(cmd.Mode, cmd.Since, ct);
        return Result<SyncJobResponse>.Success(new SyncJobResponse(jobId));
    }
}

// --- Internal row types -----------------------------------------------
internal class DrugRow
{
    public string? DrugCategory { get; set; }
    // Id co the la INT (diab_his_pha_drugs.ID legacy) hoac CHAR(36) UUID tuy moi truong.
    // Dung object de Dapper khong throw IConvertible exception, sau do .ToString() khi map.
    public object Id { get; set; } = string.Empty;
    public int TenantId { get; set; }
    public string? Code { get; set; }
    public string? NameVi { get; set; }
    public string? NameEn { get; set; }
    public string? GenericName { get; set; }
    public string? AtcCode { get; set; }
    public string? Strength { get; set; }
    public string? Unit { get; set; }
    public string? Form { get; set; }
    public string? Manufacturer { get; set; }
    public string? Country { get; set; }
    public decimal? Price { get; set; }
    public int? CategoryId { get; set; }
    public int RequiresPrescription { get; set; }
    public int IsPsychotropic { get; set; }
    public int IsNarcotic { get; set; }
    public string? DtqgDrugCode { get; set; }
    public string? Status { get; set; }
    public int InteractionsCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    // Migration 9180
    public string? Route { get; set; }
    public string? BhytCode { get; set; }
    // Migration 9267
    public string? ItemType { get; set; }
    public string? PackUnit { get; set; }
    public int? PackFactor { get; set; }
    public string? PackDesc { get; set; }
    public decimal? PackPrice { get; set; }
    public int? PackPriceOverridden { get; set; }
    public int? MinStock { get; set; }
    public int? TrackLot { get; set; }
    public string? UsageKind { get; set; }
    public string? TpcnIngredients { get; set; }
    public string? TpcnAnnounceNo { get; set; }
    public string? StorageCondition { get; set; }
    public string? MandatoryWarning { get; set; }
    public int? AllowRetail { get; set; }
}

// --- Dem so hang theo loai (tab Tat ca / Thuoc / TPCN / Vat tu tren man Danh muc hang hoa) ---
public record DrugTypeCountsQuery : IRequest<Result<IReadOnlyDictionary<string, int>>>;

public class DrugTypeCountsHandler : IRequestHandler<DrugTypeCountsQuery, Result<IReadOnlyDictionary<string, int>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _currentUser;
    public DrugTypeCountsHandler(IDapperConnectionFactory db, ICurrentUser currentUser) { _db = db; _currentUser = currentUser; }

    public async Task<Result<IReadOnlyDictionary<string, int>>> Handle(DrugTypeCountsQuery q, CancellationToken ct)
    {
        using var conn = ((IDbConnection)_db.CreateConnection());
        var rows = await conn.QueryAsync<(string ItemType, int Cnt)>(
            @"SELECT COALESCE(item_type, 'THUOC') AS ItemType, COUNT(*) AS Cnt FROM diab_his_pha_drugs
              WHERE tenant_id = @tenantId AND deleted_at IS NULL GROUP BY COALESCE(item_type, 'THUOC')",
            new { tenantId = _currentUser.TenantId!.Value });
        var dict = new Dictionary<string, int> { ["THUOC"] = 0, ["TPCN"] = 0, ["VATTU"] = 0 };
        foreach (var r in rows) dict[r.ItemType] = r.Cnt;
        return Result<IReadOnlyDictionary<string, int>>.Success(dict);
    }
}
