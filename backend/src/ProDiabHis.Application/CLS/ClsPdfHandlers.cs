using Dapper;
using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.CLS;

// BM-17: RoundId optional - khi co RoundId, phieu chi in dung cac chi dinh cua dot do.
public record GetLabOrdersPdfQuery(Guid EncounterId, Guid? RoundId = null) : IRequest<Result<byte[]>>;
public record GetRadOrdersPdfQuery(Guid EncounterId, Guid? RoundId = null) : IRequest<Result<byte[]>>;

internal class ClsSlipEncounterRow
{
    public string PatientId { get; set; } = "";
    public int? BranchId { get; set; }
    public string? DoctorFullName { get; set; }
}

// HIS-041: phieu XN / CDHA rieng chi la phieu gop loc theo loai, chung 1 mau in.
public class GetLabOrdersPdfQueryHandler : IRequestHandler<GetLabOrdersPdfQuery, Result<byte[]>>
{
    private readonly ClsSlipPrinter _printer;
    public GetLabOrdersPdfQueryHandler(ClsSlipPrinter printer) => _printer = printer;

    public Task<Result<byte[]>> Handle(GetLabOrdersPdfQuery q, CancellationToken ct) =>
        _printer.PrintAsync(q.EncounterId, q.RoundId is { } r ? new[] { r } : null, x => x.Kind == "LAB",
            "LAB_ORDER_EMPTY", "Chưa có chỉ định xét nghiệm cho lượt khám này", ct);
}

public class GetRadOrdersPdfQueryHandler : IRequestHandler<GetRadOrdersPdfQuery, Result<byte[]>>
{
    private readonly ClsSlipPrinter _printer;
    public GetRadOrdersPdfQueryHandler(ClsSlipPrinter printer) => _printer = printer;

    public Task<Result<byte[]>> Handle(GetRadOrdersPdfQuery q, CancellationToken ct) =>
        _printer.PrintAsync(q.EncounterId, q.RoundId is { } r ? new[] { r } : null, x => x.Kind != "LAB",
            "RAD_ORDER_EMPTY", "Chưa có chỉ định CĐHA cho lượt khám này", ct);
}

/// <summary>Nap chi dinh va in PHIEU CHI DINH theo Figma.</summary>
public class ClsSlipPrinter
{
    private readonly IDapperConnectionFactory _db;
    private readonly ITenantProvider _tenant;
    private readonly Printing.DiabPrintLoader _loader;
    private readonly Printing.IDiabPrintPdfBuilder _builder;

    public ClsSlipPrinter(IDapperConnectionFactory db, ITenantProvider tenant, Printing.DiabPrintLoader loader, Printing.IDiabPrintPdfBuilder builder)
    { _db = db; _tenant = tenant; _loader = loader; _builder = builder; }

    internal async Task<Result<byte[]>> PrintAsync(Guid encounterId, IReadOnlyList<Guid>? roundIds, Func<ClsSlipRow, bool> filter,
        string emptyCode, string emptyMessage, CancellationToken ct)
    {
        using var conn = _db.CreateConnection();
        var tenantId = _tenant.TenantId;
        var encId = encounterId.ToString();
        var enc = await conn.QueryFirstOrDefaultAsync<ClsSlipEncounterRow>(
            @"SELECT e.patient_id AS PatientId, e.branch_id AS BranchId, doc.full_name AS DoctorFullName
              FROM diab_his_enc_encounters e
              LEFT JOIN diab_his_sec_users doc ON doc.id = e.doctor_id
              WHERE e.id = @encId AND e.tenant_id = @tenantId AND e.deleted_at IS NULL", new { encId, tenantId });
        var patient = enc is null ? null : await _loader.PatientAsync(conn, enc.PatientId, tenantId, ct);
        if (enc is null || patient is null)
            return Result<byte[]>.Failure("ENCOUNTER_NOT_FOUND", "Không tìm thấy lượt khám");

        var rows = (await ClsSlipLoader.LoadAsync(conn, encId, tenantId, roundIds)).Where(filter).ToList();
        if (rows.Count == 0) return Result<byte[]>.Failure(emptyCode, emptyMessage);

        var data = new Printing.DiabOrderPrint(
            await Printing.DiabPrintLoader.HeaderAsync(conn, tenantId, enc.BranchId), patient,
            EMR.OutpatientPrintRules.ToVietnamTime(rows.Max(r => r.CreatedAt)),
            await _loader.DiagnosisAsync(encId, tenantId, ct),
            rows.Select(r => new Printing.DiabOrderLine(Printing.DiabPrintRules.Category(r.Group), Printing.DiabPrintRules.WithComponents(r.Name, r.Components), Math.Max(r.Quantity, 1), Remark(r))).ToList(),
            EMR.OutpatientPrintRules.DoctorTitle(enc.DoctorFullName));
        return Result<byte[]>.Success(await _builder.BuildOrdersAsync(data, ct));
    }

    /// <summary>Chi in khi bac si co ghi: muc uu tien, can quang, ghi chu (nguoi thuc hien can biet).</summary>
    private static string? Remark(ClsSlipRow r)
    {
        var parts = new List<string>();
        var p = r.Priority.Trim().ToUpperInvariant();
        if (p == "STAT") parts.Add("Cấp cứu");
        else if (p == "URGENT") parts.Add("Ưu tiên");
        if (r.Contrast) parts.Add("Có thuốc cản quang");
        if (!string.IsNullOrWhiteSpace(r.Note)) parts.Add(r.Note.Trim());
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }
}
