using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Pharmacy.Dispensing;

namespace ProDiabHis.Application.Billing;

// K-404/K-405: Khong thu / Thu lai theo dong va theo nhom cho hang ke don (nhom Thuoc, TPCN) cua 1 luot kham.
// Chi dinh cua bac si KHONG bi sua (khong xoa/doi so luong) — chi doi charge_status cua dong.

public record RxChargeLineDto(string PrescriptionItemId, string PrescriptionId, string Group, string? DrugId, string Name,
    string? Unit, decimal Quantity, decimal UnitPrice, decimal Amount, bool Charged, string? NoChargeReason,
    string StockLabel, decimal? StockOnHand, string PrescriptionStatus);

public record RxChargesResponse(string EncounterId, IReadOnlyList<RxChargeLineDto> Lines, InvoiceTotals Totals);

public record SetRxChargeRequest(IReadOnlyList<string>? ItemIds, string? Group, bool Charge, string? Reason);

public record GetEncounterRxChargesQuery(string EncounterId) : IRequest<Result<RxChargesResponse>>;
public record SetEncounterRxChargeCommand(string EncounterId, SetRxChargeRequest Request) : IRequest<Result<RxChargesResponse>>;

internal static class RxChargeSql
{
    public static async Task<List<RxChargeLineDto>> LoadAsync(IDbConnection conn, string encounterId, int tenantId,
        int branchId, bool ignoreBranch, int? writeBranch)
    {
        var rows = (await conn.QueryAsync<dynamic>(
            $@"SELECT pi.id, pi.prescription_id, pi.drug_id, pi.drug_name, pi.unit, pi.quantity, COALESCE(pi.unit_price,0) AS unit_price,
                      COALESCE(pi.charge_status,'CHARGE') AS charge_status, pi.no_charge_reason,
                      d.item_type, d.min_stock, p.status AS pres_status
               FROM diab_his_pha_prescription_items pi
               INNER JOIN diab_his_pha_prescriptions p ON p.id = pi.prescription_id AND p.tenant_id = pi.tenant_id
               LEFT JOIN diab_his_pha_drugs d ON d.id = pi.drug_id
               WHERE pi.tenant_id = @tenantId AND p.encounter_id = @encounterId AND pi.deleted_at IS NULL AND p.deleted_at IS NULL
                 AND p.status <> 'CANCELLED' AND {BranchSql.Condition("p")}
               ORDER BY p.created_at, pi.created_at",
            new { tenantId, encounterId, branchId, ignoreBranch })).ToList();

        var result = new List<RxChargeLineDto>();
        foreach (var r in rows)
        {
            string? drugId = r.drug_id?.ToString();
            decimal? onHand = null;
            if (drugId != null)
            {
                try
                {
                    onHand = await conn.ExecuteScalarAsync<decimal?>(
                        $@"SELECT COALESCE(SUM(quantity),0) FROM diab_his_pha_stock
                           WHERE tenant_id = @tenantId AND drug_id = @drugId AND exp_date > CURDATE() AND {BranchSql.WriteCondition("")}",
                        new { tenantId, drugId, writeBranch });
                }
                catch { onHand = null; /* khong lay duoc ton -> Chua ro ton */ }
            }
            var label = StockLabels.Classify(drugId != null, onHand, (int?)r.min_stock);
            decimal qty = (decimal)r.quantity, price = (decimal)r.unit_price;
            result.Add(new RxChargeLineDto(r.id.ToString(), r.prescription_id.ToString(), InvoiceGroups.ForItemType((string?)r.item_type),
                drugId, (string?)r.drug_name ?? "", (string?)r.unit, qty, price, Math.Round(qty * price, 0, MidpointRounding.AwayFromZero),
                (string)r.charge_status != "NO_CHARGE", (string?)r.no_charge_reason, label, onHand, (string)r.pres_status));
        }
        return result;
    }

    public static RxChargesResponse Build(string encounterId, List<RxChargeLineDto> lines) =>
        new(encounterId, lines, InvoiceChargeRules.Compute(lines.Select(l =>
            new InvoiceLine(l.PrescriptionItemId, l.Group, l.Name, l.Quantity, l.UnitPrice, l.Charged, l.NoChargeReason, l.StockLabel))));
}

public class GetEncounterRxChargesHandler : IRequestHandler<GetEncounterRxChargesQuery, Result<RxChargesResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    public GetEncounterRxChargesHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch) { _db = db; _user = user; _branch = branch; }

    public async Task<Result<RxChargesResponse>> Handle(GetEncounterRxChargesQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var (branchId, ignore) = BranchSql.Params(_branch);
        var lines = await RxChargeSql.LoadAsync(conn, q.EncounterId, _user.TenantId!.Value, branchId, ignore, BranchSql.WriteBranch(_branch));
        return Result<RxChargesResponse>.Success(RxChargeSql.Build(q.EncounterId, lines));
    }
}

public class SetEncounterRxChargeHandler : IRequestHandler<SetEncounterRxChargeCommand, Result<RxChargesResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;
    private readonly IAuditService _audit;
    public SetEncounterRxChargeHandler(IDapperConnectionFactory db, ICurrentUser user, IBranchProvider branch, IAuditService audit)
    { _db = db; _user = user; _branch = branch; _audit = audit; }

    public async Task<Result<RxChargesResponse>> Handle(SetEncounterRxChargeCommand cmd, CancellationToken ct)
    {
        if (BranchSql.IsAllBranchesMode(_branch))
            return Result<RxChargesResponse>.Failure(BranchRequiredException.Code, BranchRequiredException.DefaultMessage);
        var req = cmd.Request;
        var err = InvoiceChargeRules.ValidateNoCharge(req.Charge, req.Reason);
        if (err != null) return Result<RxChargesResponse>.Failure("VALIDATION_ERROR", err);

        using var conn = (IDbConnection)_db.CreateConnection();
        var tenantId = _user.TenantId!.Value;
        var (branchId, ignore) = BranchSql.Params(_branch);
        var writeBranch = BranchSql.WriteBranch(_branch);
        var lines = await RxChargeSql.LoadAsync(conn, cmd.EncounterId, tenantId, branchId, ignore, writeBranch);

        var targets = lines.Where(l =>
                (req.ItemIds is { Count: > 0 } && req.ItemIds.Contains(l.PrescriptionItemId))
                || (!string.IsNullOrWhiteSpace(req.Group) && l.Group == req.Group))
            .ToList();
        if (targets.Count == 0)
            return Result<RxChargesResponse>.Failure("VALIDATION_ERROR", "Không có dòng nào để cập nhật.");
        // Dong da phat thuoc thi khong doi Khong thu (da tru kho).
        if (!req.Charge && targets.Any(t => t.PrescriptionStatus == "DISPENSED"))
            return Result<RxChargesResponse>.Failure("RX_CHARGE_ALREADY_DISPENSED", "Đơn đã phát thuốc, không thể chuyển sang Không thu.");

        await conn.ExecuteAsync(
            @"UPDATE diab_his_pha_prescription_items
                 SET charge_status = @status, no_charge_reason = @reason, no_charge_by = @by, no_charge_at = @at
               WHERE tenant_id = @tenantId AND id IN @ids",
            new
            {
                status = req.Charge ? "CHARGE" : "NO_CHARGE",
                reason = req.Charge ? null : req.Reason!.Trim(),
                by = req.Charge ? null : _user.UserId?.ToString(),
                at = req.Charge ? (DateTime?)null : DateTime.UtcNow,
                tenantId,
                ids = targets.Select(t => t.PrescriptionItemId).ToArray()
            });
        await _audit.LogAsync(req.Charge ? "RX_CHARGE" : "RX_NO_CHARGE", "diab_his_pha_prescription_items", cmd.EncounterId,
            new { items = targets.Select(t => t.PrescriptionItemId), req.Group, req.Reason }, ct);

        lines = await RxChargeSql.LoadAsync(conn, cmd.EncounterId, tenantId, branchId, ignore, writeBranch);
        return Result<RxChargesResponse>.Success(RxChargeSql.Build(cmd.EncounterId, lines));
    }
}
