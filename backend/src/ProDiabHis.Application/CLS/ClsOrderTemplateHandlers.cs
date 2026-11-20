using System.Text.Json;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.CLS;

/// <summary>
/// Handlers cho bo chi dinh mau CLS (BM-12). Bang diab_his_cls_order_templates.
/// MOI query/insert/delete deu filter tenant_id + doctor_id = ICurrentUser.UserId hien tai -
/// bac si A khong bao gio doc/xoa duoc bo mau cua bac si B (PO: "rieng tung bac si").
/// </summary>
public static class ClsOrderTemplateSql
{
    public const string Table = "diab_his_cls_order_templates";

    public static object? TryParseJson(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize<object>(json); } catch { return null; }
    }

    /// <summary>Doc ma dich vu trong items_json (chap nhan ca "code" lan "test_code"/"procedure_code").</summary>
    public static List<string> ExtractCodes(string? json)
    {
        var codes = new List<string>();
        if (string.IsNullOrEmpty(json)) return codes;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return codes;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var c = GetString(el, "code") ?? GetString(el, "test_code") ?? GetString(el, "procedure_code");
                if (!string.IsNullOrWhiteSpace(c)) codes.Add(c.Trim());
            }
        }
        catch (JsonException) { }
        return codes;
    }

    /// <summary>
    /// HIS-009/014/008: chuan hoa items cua bo mau ve dung shape ClsCatalogItem FE can
    /// (code, name, kind, sample_type, modality, default_price, bhyt_price, is_free), lay
    /// ten/gia/loai tu DANH MUC hien tai theo ma. Bo mau import tu SUNS
    /// (docs/migration/import_suns_master.py) chi luu {code, type:"LAB", is_free} - thieu
    /// name/kind/default_price -> FE hien moi ma, gia "— đ", tong tien sai, va khi luu dot
    /// FE loc theo kind nen gui 2 mang rong -> dot rong "0 dich vu". Ma khong con trong danh
    /// muc bi bo (khong the chi dinh duoc).
    /// </summary>
    public static List<Dictionary<string, object?>> NormalizeItems(
        string? json, IReadOnlyDictionary<string, ClsCatalogItem> catalog)
    {
        var result = new List<Dictionary<string, object?>>();
        if (string.IsNullOrEmpty(json)) return result;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var code = (GetString(el, "code") ?? GetString(el, "test_code") ?? GetString(el, "procedure_code"))?.Trim();
                if (string.IsNullOrEmpty(code) || !seen.Add(code)) continue;
                if (!catalog.TryGetValue(code, out var cat)) continue;
                var isFree = el.ValueKind == JsonValueKind.Object
                    && el.TryGetProperty("is_free", out var f) && f.ValueKind == JsonValueKind.True;
                result.Add(new Dictionary<string, object?>
                {
                    ["code"] = cat.Code,
                    ["name"] = cat.Name,
                    ["kind"] = cat.Kind,
                    ["sample_type"] = cat.SampleType,
                    ["modality"] = cat.Modality,
                    ["default_price"] = cat.DefaultPrice ?? 0m,
                    ["bhyt_price"] = cat.BhytPrice,
                    ["is_free"] = isFree,
                });
            }
        }
        catch (JsonException) { }
        return result;
    }

    private static string? GetString(JsonElement el, string prop)
        => el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    public static async Task<Dictionary<string, ClsCatalogItem>> LoadCatalogAsync(
        System.Data.IDbConnection conn, IEnumerable<string> codes)
    {
        var dict = new Dictionary<string, ClsCatalogItem>(StringComparer.OrdinalIgnoreCase);
        var list = codes.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Count == 0) return dict;
        var labs = await conn.QueryAsync<dynamic>(
            "SELECT code, name, sample_type, default_price, bhyt_price FROM diab_his_dict_lab_tests WHERE is_active=1 AND code IN @Codes",
            new { Codes = list });
        foreach (var r in labs)
            dict[(string)r.code] = new ClsCatalogItem((string)r.code, (string)r.name, "LAB",
                (string?)r.sample_type, null, (decimal?)r.default_price, (decimal?)r.bhyt_price);
        var rads = await conn.QueryAsync<dynamic>(
            "SELECT code, name, modality, default_price, bhyt_price FROM diab_his_dict_rad_procedures WHERE is_active=1 AND code IN @Codes",
            new { Codes = list });
        foreach (var r in rads)
            if (!dict.ContainsKey((string)r.code))
                dict[(string)r.code] = new ClsCatalogItem((string)r.code, (string)r.name, "RAD",
                    null, (string?)r.modality, (decimal?)r.default_price, (decimal?)r.bhyt_price);
        return dict;
    }
}

public class CreateClsOrderTemplateCommandHandler
    : IRequestHandler<CreateClsOrderTemplateCommand, Result<ClsOrderTemplateResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;

    public CreateClsOrderTemplateCommandHandler(IDapperConnectionFactory db, ITenantProvider tenant,
        ICurrentUser user, IAuditService audit)
    { _db = db; _tenant = tenant; _user = user; _audit = audit; }

    public async Task<Result<ClsOrderTemplateResponse>> Handle(CreateClsOrderTemplateCommand cmd, CancellationToken ct)
    {
        var name = cmd.Request.Name?.Trim();
        if (string.IsNullOrEmpty(name))
            return Result<ClsOrderTemplateResponse>.Failure("VALIDATION_ERROR", "Tên bộ chỉ định mẫu không được để trống");

        string itemsJson;
        try { itemsJson = JsonSerializer.Serialize(cmd.Request.Items); }
        catch { return Result<ClsOrderTemplateResponse>.Failure("VALIDATION_ERROR", "Danh sách dịch vụ không hợp lệ"); }

        if (itemsJson == "null" || itemsJson == "[]")
            return Result<ClsOrderTemplateResponse>.Failure("CLS_TEMPLATE_EMPTY", "Chưa chọn dịch vụ nào để lưu làm bộ mẫu");

        using var conn = _db.CreateConnection();
        var tid = _tenant.TenantId;
        var doctorId = _user.UserId?.ToString();
        if (string.IsNullOrEmpty(doctorId))
            return Result<ClsOrderTemplateResponse>.Failure("UNAUTHORIZED", "Không xác định được người dùng hiện tại");

        var id = Guid.NewGuid().ToString();
        var now = DateTime.UtcNow;
        await conn.ExecuteAsync($@"
            INSERT INTO {ClsOrderTemplateSql.Table}
                (id, tenant_id, doctor_id, name, items_json, created_at, created_by, updated_at, updated_by)
            VALUES (@Id, @TId, @DoctorId, @Name, @Items, @Now, @Uid, @Now, @Uid)",
            new { Id = id, TId = tid, DoctorId = doctorId, Name = name, Items = itemsJson, Now = now, Uid = doctorId });

        await _audit.LogAsync("CREATE", "ClsOrderTemplate", id, new { name }, ct);

        return Result<ClsOrderTemplateResponse>.Success(new ClsOrderTemplateResponse(
            Guid.Parse(id), name, cmd.Request.Items, now));
    }
}

public class ListClsOrderTemplatesQueryHandler
    : IRequestHandler<ListClsOrderTemplatesQuery, Result<ClsOrderTemplateListResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;

    public ListClsOrderTemplatesQueryHandler(IDapperConnectionFactory db, ITenantProvider tenant, ICurrentUser user)
    { _db = db; _tenant = tenant; _user = user; }

    public async Task<Result<ClsOrderTemplateListResponse>> Handle(ListClsOrderTemplatesQuery query, CancellationToken ct)
    {
        using var conn = _db.CreateConnection();
        var tid = _tenant.TenantId;
        var doctorId = _user.UserId?.ToString();
        if (string.IsNullOrEmpty(doctorId))
            return Result<ClsOrderTemplateListResponse>.Failure("UNAUTHORIZED", "Không xác định được người dùng hiện tại");

        var rows = await conn.QueryAsync<dynamic>($@"
            SELECT id, name, items_json, created_at
            FROM {ClsOrderTemplateSql.Table}
            WHERE tenant_id=@TId AND doctor_id=@DoctorId AND deleted_at IS NULL
            ORDER BY created_at DESC",
            new { TId = tid, DoctorId = doctorId });

        var rowList = rows.ToList();
        var catalog = await ClsOrderTemplateSql.LoadCatalogAsync(conn,
            rowList.SelectMany(r => ClsOrderTemplateSql.ExtractCodes((string?)r.items_json)));
        var list = rowList.Select(r => new ClsOrderTemplateResponse(
                Guid.Parse((string)r.id), (string)r.name,
                ClsOrderTemplateSql.NormalizeItems((string?)r.items_json, catalog), (DateTime)r.created_at))
            .ToList();

        return Result<ClsOrderTemplateListResponse>.Success(new ClsOrderTemplateListResponse(list));
    }
}

public class DeleteClsOrderTemplateCommandHandler : IRequestHandler<DeleteClsOrderTemplateCommand, Result>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IAuditService _audit;

    public DeleteClsOrderTemplateCommandHandler(IDapperConnectionFactory db, ITenantProvider tenant,
        ICurrentUser user, IAuditService audit)
    { _db = db; _tenant = tenant; _user = user; _audit = audit; }

    public async Task<Result> Handle(DeleteClsOrderTemplateCommand cmd, CancellationToken ct)
    {
        using var conn = _db.CreateConnection();
        var tid = _tenant.TenantId;
        var doctorId = _user.UserId?.ToString();
        var id = cmd.Id.ToString();

        // Chi xoa duoc bo mau CUA CHINH MINH (doctor_id=@DoctorId) - khong cho bac si khac
        // hoac vai tro nao xoa "ho", dung theo yeu cau PO "rieng tung bac si".
        var affected = await conn.ExecuteAsync($@"
            UPDATE {ClsOrderTemplateSql.Table}
            SET deleted_at=@Now, updated_at=@Now, updated_by=@Uid
            WHERE id=@Id AND tenant_id=@TId AND doctor_id=@DoctorId AND deleted_at IS NULL",
            new { Id = id, TId = tid, DoctorId = doctorId, Now = DateTime.UtcNow, Uid = doctorId });

        if (affected == 0)
            return Result.Failure("CLS_TEMPLATE_NOT_FOUND", "Không tìm thấy bộ chỉ định mẫu");

        await _audit.LogAsync("DELETE", "ClsOrderTemplate", id, null, ct);
        return Result.Success();
    }
}
