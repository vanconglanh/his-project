using System.Text.Json.Serialization;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.CLS;

// HIS-008#6: In phieu chi dinh GOP.
// Nguyen nhan loi cu: moi dot in = 2 file PDF rieng (XN + CDHA) va 2 lenh print() qua iframe an
// chay noi tiep; trinh duyet chi giu 1 hop thoai in -> luc ra phieu XN, luc ra phieu CDHA, cac
// chi dinh con lai "mat" khoi phieu. Nay: 1 PDF duy nhat gom moi loai chi dinh bac si chon
// (XN, Sieu am, X-quang, Dien tim, CT, MRI, ...) cua 1 hoac nhieu dot -> xem truoc roi in 1 lan.

/// <summary>1 chi dinh co the in (dung cho hop thoai chon loai + xem truoc).</summary>
public record ClsSlipItemDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("group")] string Group,
    [property: JsonPropertyName("group_label")] string GroupLabel,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("round_id")] string? RoundId,
    [property: JsonPropertyName("round_no")] int? RoundNo);

public record GetClsSlipItemsQuery(Guid EncounterId, IReadOnlyList<Guid>? RoundIds)
    : IRequest<Result<IReadOnlyList<ClsSlipItemDto>>>;

public record GetCombinedClsSlipPdfQuery(Guid EncounterId, IReadOnlyList<Guid>? RoundIds, IReadOnlyList<string>? Groups)
    : IRequest<Result<byte[]>>;

public static class ClsSlipGroups
{
    /// <summary>Thu tu in tren phieu: XN truoc, sau do cac loai CDHA/tham do chuc nang.</summary>
    private static readonly string[] Order = { "LAB", "US", "XRAY", "ECG", "CT", "MRI", "ENDO", "OTHER" };

    public static string Label(string group) => group switch
    {
        "LAB" => "XÉT NGHIỆM",
        "US" => "SIÊU ÂM",
        "XRAY" => "X-QUANG",
        "ECG" => "ĐIỆN TIM",
        "CT" => "CHỤP CẮT LỚP VI TÍNH (CT)",
        "MRI" => "CỘNG HƯỞNG TỪ (MRI)",
        "ENDO" => "NỘI SOI",
        "EEG" => "ĐIỆN NÃO",
        "DEXA" => "ĐO LOÃNG XƯƠNG",
        "OTHER" => "THĂM DÒ CHỨC NĂNG / KHÁC",
        _ => group.ToUpperInvariant(),
    };

    public static int Rank(string group)
    {
        var i = Array.IndexOf(Order, group);
        return i < 0 ? Order.Length - 1 : i;
    }

    public static string FromModality(string? modality) =>
        string.IsNullOrWhiteSpace(modality) ? "OTHER" : modality.Trim().ToUpperInvariant();
}

internal class ClsSlipRow
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Modality { get; set; }
    public string? SampleType { get; set; }
    public string? BodyPart { get; set; }
    public bool Contrast { get; set; }
    public int Quantity { get; set; } = 1;
    public string Priority { get; set; } = "NORMAL";
    public string? Note { get; set; }
    public string? RoundId { get; set; }
    public int? RoundNo { get; set; }
    public DateTime CreatedAt { get; set; }

    public string Group => Kind == "LAB" ? "LAB" : ClsSlipGroups.FromModality(Modality);
}

internal static class ClsSlipLoader
{
    /// <summary>Lay TOAN BO chi dinh XN + CDHA cua luot kham (loc theo dot neu co), khong bo sot loai nao.</summary>
    public static async Task<List<ClsSlipRow>> LoadAsync(System.Data.IDbConnection conn, string encId, int tenantId,
        IReadOnlyList<Guid>? roundIds)
    {
        var ids = roundIds is { Count: > 0 } ? roundIds.Select(x => x.ToString()).ToArray() : null;
        var roundFilter = ids == null ? "" : " AND o.round_id IN @ids";
        var sql = $@"
SELECT o.id AS Id, 'LAB' AS Kind, o.test_name AS Name, NULL AS Modality, o.sample_type AS SampleType,
       NULL AS BodyPart, 0 AS Contrast, o.priority AS Priority, o.note AS Note,
       o.round_id AS RoundId, r.round_no AS RoundNo, o.created_at AS CreatedAt, o.quantity AS Quantity
FROM diab_his_cli_lab_orders o
LEFT JOIN diab_his_cls_order_rounds r ON r.id = o.round_id AND r.tenant_id = o.tenant_id
WHERE o.encounter_id = @encId AND o.tenant_id = @tenantId AND o.deleted_at IS NULL{roundFilter}
UNION ALL
SELECT o.id, 'RAD', o.procedure_name, o.modality, NULL, o.body_part, o.contrast, o.priority, o.note,
       o.round_id, r.round_no, o.created_at, o.quantity
FROM diab_his_cli_rad_orders o
LEFT JOIN diab_his_cls_order_rounds r ON r.id = o.round_id AND r.tenant_id = o.tenant_id
WHERE o.encounter_id = @encId AND o.tenant_id = @tenantId AND o.deleted_at IS NULL{roundFilter}";
        var rows = (await conn.QueryAsync<ClsSlipRow>(sql, new { encId, tenantId, ids })).ToList();
        return rows
            .OrderBy(r => ClsSlipGroups.Rank(r.Group))
            .ThenBy(r => r.RoundNo ?? 0)
            .ThenBy(r => r.CreatedAt)
            .ToList();
    }
}

public class GetClsSlipItemsQueryHandler : IRequestHandler<GetClsSlipItemsQuery, Result<IReadOnlyList<ClsSlipItemDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ITenantProvider _tenant;

    public GetClsSlipItemsQueryHandler(IDapperConnectionFactory db, ITenantProvider tenant)
    { _db = db; _tenant = tenant; }

    public async Task<Result<IReadOnlyList<ClsSlipItemDto>>> Handle(GetClsSlipItemsQuery q, CancellationToken ct)
    {
        using var conn = (System.Data.IDbConnection)_db.CreateConnection();
        var rows = await ClsSlipLoader.LoadAsync(conn, q.EncounterId.ToString(), _tenant.TenantId, q.RoundIds);
        IReadOnlyList<ClsSlipItemDto> items = rows
            .Select(r => new ClsSlipItemDto(r.Id, r.Group, ClsSlipGroups.Label(r.Group), r.Name, r.RoundId, r.RoundNo))
            .ToList();
        return Result<IReadOnlyList<ClsSlipItemDto>>.Success(items);
    }
}

public class GetCombinedClsSlipPdfQueryHandler : IRequestHandler<GetCombinedClsSlipPdfQuery, Result<byte[]>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ITenantProvider _tenant;
    private readonly IClsOrderSlipPdfBuilder _builder;

    public GetCombinedClsSlipPdfQueryHandler(IDapperConnectionFactory db, ITenantProvider tenant, IClsOrderSlipPdfBuilder builder)
    { _db = db; _tenant = tenant; _builder = builder; }

    public async Task<Result<byte[]>> Handle(GetCombinedClsSlipPdfQuery q, CancellationToken ct)
    {
        using var conn = (System.Data.IDbConnection)_db.CreateConnection();
        var tenantId = _tenant.TenantId;
        var encId = q.EncounterId.ToString();

        var (enc, dxCode, dxName, lh) = await ClsPdfQueryHelper.LoadCommonAsync(conn, encId, tenantId);
        if (enc == null)
            return Result<byte[]>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");

        var rows = await ClsSlipLoader.LoadAsync(conn, encId, tenantId, q.RoundIds);
        var wanted = q.Groups is { Count: > 0 }
            ? new HashSet<string>(q.Groups.Select(g => g.Trim().ToUpperInvariant()))
            : null;
        if (wanted != null) rows = rows.Where(r => wanted.Contains(r.Group)).ToList();

        if (rows.Count == 0)
            return Result<byte[]>.Failure("CLS_SLIP_EMPTY", "Không có chỉ định nào thuộc loại đã chọn để in");

        var multiRound = rows.Select(r => r.RoundId).Distinct().Count() > 1;
        var groups = rows
            .GroupBy(r => r.Group)
            .Select(g => new ClsOrderSlipGroup(
                ClsSlipGroups.Label(g.Key),
                g.Select((r, i) => new ClsOrderSlipItemDto(i + 1, r.Name, Detail(r, multiRound), r.Priority, r.Note)).ToList()))
            .ToList();

        var data = new ClsOrderSlipData(
            lh, "PHIẾU CHỈ ĐỊNH CẬN LÂM SÀNG", "(Cận lâm sàng)",
            enc.EncounterNo ?? q.EncounterId.ToString("N")[..8].ToUpper(),
            DateTime.Now,
            enc.PatientCode ?? "", enc.PatientFullName ?? "", enc.PatientGender,
            enc.PatientDob.HasValue ? DateOnly.FromDateTime(enc.PatientDob.Value) : null,
            dxCode, dxName, enc.DoctorFullName,
            groups.SelectMany(g => g.Items).ToList(), enc.PatientDobYearOnly);

        return Result<byte[]>.Success(_builder.BuildCombinedOrderSlip(data, groups));
    }

    private static string? Detail(ClsSlipRow r, bool multiRound)
    {
        var parts = new List<string>();
        if (r.Kind == "LAB")
        {
            if (!string.IsNullOrWhiteSpace(r.SampleType)) parts.Add($"Mẫu bệnh phẩm: {r.SampleType}");
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(r.BodyPart)) parts.Add($"Vùng: {r.BodyPart}");
            if (r.Contrast) parts.Add("Có thuốc cản quang");
        }
        if (r.Quantity > 1) parts.Add($"Số lượng: {r.Quantity}");
        if (multiRound && r.RoundNo.HasValue) parts.Add($"Đợt {r.RoundNo}");
        return parts.Count == 0 ? null : string.Join(" • ", parts);
    }
}
