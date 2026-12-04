using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.Billing;

// K-404/K-405: hoa don gop 4 nhom (Phi kham, Chi dinh, Thuoc, TPCN) cho man Cho lap hoa don.
// Dong Phi kham + Chi dinh lay tu IBillingCalculator (cung nguon voi tao hoa don that, khong lay dong thuoc);
// dong Thuoc/TPCN lay tu RxChargeSql (co Khong thu theo dong). Tong chi tinh dong DANG THU.
// Giu nguyen thu tu "phat roi moi thu": dong thuoc cua don CHUA phat hien kem co AwaitingDispense,
// khong tinh vao tong hoa don (se vao hoa don khi duoc si da phat).

public class EncounterInvoiceLineDto
{
    public string Id { get; set; } = "";
    public string Group { get; set; } = "";
    public string Source { get; set; } = "";          // SERVICE | RX
    public string Name { get; set; } = "";
    public string? Unit { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
    public bool Charged { get; set; }
    public string? NoChargeReason { get; set; }
    public string? StockLabel { get; set; }
    public decimal? StockOnHand { get; set; }
    public string? PrescriptionStatus { get; set; }
    public bool AwaitingDispense { get; set; }
}

public class EncounterInvoiceBillingRef
{
    public string Id { get; set; } = "";
    public string? BillNo { get; set; }
    public string Status { get; set; } = "";
    public decimal PatientPayable { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal Balance { get; set; }
}

public record EncounterInvoicePreviewResponse(
    string EncounterId,
    IReadOnlyList<EncounterInvoiceLineDto> Lines,
    InvoiceTotals Totals,
    decimal AwaitingDispenseTotal,
    EncounterInvoiceBillingRef? Billing);

public record EncounterPaymentStatusResponse(string EncounterId, bool Unpaid, decimal Outstanding, string? BillingId, string? BillingStatus);

public record GetEncounterInvoicePreviewQuery(string EncounterId) : IRequest<Result<EncounterInvoicePreviewResponse>>;
public record GetEncounterPaymentStatusQuery(string EncounterId) : IRequest<Result<EncounterPaymentStatusResponse>>;

/// <summary>Logic thuan (unit test duoc) cho hoa don gop va nhan Chua thanh toan.</summary>
public static class EncounterInvoiceRules
{
    /// <summary>Tong hoa don: bo dong cho phat (don chua phat) — cac dong con lai tinh theo InvoiceChargeRules.</summary>
    public static InvoiceTotals Totals(IEnumerable<EncounterInvoiceLineDto> lines) =>
        InvoiceChargeRules.Compute(lines.Where(l => !l.AwaitingDispense).Select(ToInvoiceLine));

    public static decimal AwaitingDispenseTotal(IEnumerable<EncounterInvoiceLineDto> lines) =>
        lines.Where(l => l.AwaitingDispense && l.Charged).Sum(l => l.Amount);

    public static InvoiceLine ToInvoiceLine(EncounterInvoiceLineDto l) =>
        new(l.Id, l.Group, l.Name, l.Quantity, l.UnitPrice, l.Charged, l.NoChargeReason, l.StockLabel, l.Amount);

    /// <summary>
    /// Con khoan chua thu: (a) da co hoa don hieu luc con so du &gt; 0, hoac (b) chua co hoa don ma con dong dang thu
    /// (ke ca thuoc dang cho phat). Hoa don VOID coi nhu chua co.
    /// </summary>
    public static (bool Unpaid, decimal Outstanding) PaymentStatus(EncounterInvoiceBillingRef? billing, decimal billableTotal, decimal awaitingTotal)
    {
        if (billing != null && billing.Status != Domain.Entities.BillingStatus.Void)
        {
            var due = Math.Max(billing.PatientPayable - billing.PaidAmount, 0);
            // Thuoc phat sau khi da lap hoa don (chua vao hoa don) van la khoan chua thu.
            var outstanding = due + awaitingTotal;
            return (outstanding > 0, outstanding);
        }
        var total = billableTotal + awaitingTotal;
        return (total > 0, total);
    }
}

internal static class EncounterInvoiceLoader
{
    public static async Task<(List<EncounterInvoiceLineDto> Lines, EncounterInvoiceBillingRef? Billing)> LoadAsync(
        IDapperConnectionFactory db, IBillingCalculator calculator, IBranchProvider branch, int tenantId,
        string encounterId, CancellationToken ct)
    {
        var lines = new List<EncounterInvoiceLineDto>();
        if (Guid.TryParse(encounterId, out var encGuid))
        {
            var items = await calculator.BuildItemsFromEncounterAsync(encGuid, tenantId, includeDispensing: false, ct);
            foreach (var it in items)
                lines.Add(new EncounterInvoiceLineDto
                {
                    Id = it.Id.ToString(),
                    Group = InvoiceGroups.ForBillingItemType(it.ItemType),
                    Source = "SERVICE",
                    Name = it.Name,
                    Quantity = it.Quantity,
                    UnitPrice = it.UnitPrice,
                    Amount = Math.Round(it.LineTotal, 0, MidpointRounding.AwayFromZero),
                    Charged = true,
                });
        }

        using var conn = (IDbConnection)db.CreateConnection();
        var (branchId, ignore) = BranchSql.Params(branch);
        var rx = await RxChargeSql.LoadAsync(conn, encounterId, tenantId, branchId, ignore, BranchSql.WriteBranch(branch));
        lines.AddRange(rx.Select(r => new EncounterInvoiceLineDto
        {
            Id = r.PrescriptionItemId,
            Group = r.Group,
            Source = "RX",
            Name = r.Name,
            Unit = r.Unit,
            Quantity = r.Quantity,
            UnitPrice = r.UnitPrice,
            Amount = r.Amount,
            Charged = r.Charged,
            NoChargeReason = r.NoChargeReason,
            StockLabel = r.StockLabel,
            StockOnHand = r.StockOnHand,
            PrescriptionStatus = r.PrescriptionStatus,
            AwaitingDispense = r.PrescriptionStatus != "DISPENSED",
        }));

        var billing = await conn.QueryFirstOrDefaultAsync<EncounterInvoiceBillingRef>(
            @"SELECT CAST(id AS CHAR) AS Id, bill_no AS BillNo, status AS Status,
                     COALESCE(patient_payable,0) AS PatientPayable, COALESCE(paid_amount,0) AS PaidAmount, COALESCE(balance,0) AS Balance
              FROM diab_his_bil_billing
              WHERE tenant_id = @tenantId AND encounter_id = @encounterId AND deleted_at IS NULL AND status <> 'VOID'
              ORDER BY created_at DESC LIMIT 1",
            new { tenantId, encounterId });
        return (lines, billing);
    }
}

public class GetEncounterInvoicePreviewHandler : IRequestHandler<GetEncounterInvoicePreviewQuery, Result<EncounterInvoicePreviewResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly IBillingCalculator _calculator;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;

    public GetEncounterInvoicePreviewHandler(IDapperConnectionFactory db, IBillingCalculator calculator, ICurrentUser user, IBranchProvider branch)
    { _db = db; _calculator = calculator; _user = user; _branch = branch; }

    public async Task<Result<EncounterInvoicePreviewResponse>> Handle(GetEncounterInvoicePreviewQuery q, CancellationToken ct)
    {
        var (lines, billing) = await EncounterInvoiceLoader.LoadAsync(_db, _calculator, _branch, _user.TenantId!.Value, q.EncounterId, ct);
        return Result<EncounterInvoicePreviewResponse>.Success(new EncounterInvoicePreviewResponse(
            q.EncounterId, lines, EncounterInvoiceRules.Totals(lines), EncounterInvoiceRules.AwaitingDispenseTotal(lines), billing));
    }
}

public class GetEncounterPaymentStatusHandler : IRequestHandler<GetEncounterPaymentStatusQuery, Result<EncounterPaymentStatusResponse>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly IBillingCalculator _calculator;
    private readonly ICurrentUser _user;
    private readonly IBranchProvider _branch;

    public GetEncounterPaymentStatusHandler(IDapperConnectionFactory db, IBillingCalculator calculator, ICurrentUser user, IBranchProvider branch)
    { _db = db; _calculator = calculator; _user = user; _branch = branch; }

    public async Task<Result<EncounterPaymentStatusResponse>> Handle(GetEncounterPaymentStatusQuery q, CancellationToken ct)
    {
        var (lines, billing) = await EncounterInvoiceLoader.LoadAsync(_db, _calculator, _branch, _user.TenantId!.Value, q.EncounterId, ct);
        // Dong thuoc da phat ma hoa don da lap truoc do -> da nam trong hoa don; chi tinh dong cho phat la khoan moi.
        var (unpaid, outstanding) = EncounterInvoiceRules.PaymentStatus(billing,
            EncounterInvoiceRules.Totals(lines).GrandTotal, EncounterInvoiceRules.AwaitingDispenseTotal(lines));
        return Result<EncounterPaymentStatusResponse>.Success(new EncounterPaymentStatusResponse(
            q.EncounterId, unpaid, outstanding, billing?.Id, billing?.Status));
    }
}
