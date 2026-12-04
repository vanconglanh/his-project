using Dapper;
using MediatR;
using ProDiabHis.Application.Auth;
using ProDiabHis.Application.Common;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.Billing;

// K-407: Ban le TPCN (khong co toa). Gio hang theo quy cach dong goi; "Chuyen thu ngan" tao hoa don NHAP.
// Chi hang allow_retail = 1. Khong tru kho o buoc nay: tru kho FEFO khi hoa don duoc thu du (RetailStockService).

public record RetailCartItem(string DrugId, decimal Packs);
public record RetailCheckoutRequest(Guid PatientId, IReadOnlyList<RetailCartItem> Items, string? Note = null);
public record RetailCheckoutCommand(RetailCheckoutRequest Request) : IRequest<Result<BillingResponse>>;

/// <summary>Gia ban theo quy cach (thuan tuy): uu tien pack_price, khong co thi gia don vi x he so.</summary>
public static class RetailPricing
{
    public static decimal PackPrice(decimal? packPrice, decimal? unitPrice, int packFactor) =>
        packPrice is > 0 ? packPrice.Value : (unitPrice ?? 0m) * Math.Max(packFactor, 1);
}

public class RetailCheckoutHandler : IRequestHandler<RetailCheckoutCommand, Result<BillingResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUser _user;
    private readonly IDapperConnectionFactory _dapper;
    private readonly IBranchProvider _branch;

    public RetailCheckoutHandler(IApplicationDbContext db, ICurrentUser user, IDapperConnectionFactory dapper, IBranchProvider branch)
    { _db = db; _user = user; _dapper = dapper; _branch = branch; }

    private sealed class RetailDrug
    {
        public string Id { get; set; } = "";
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? Unit { get; set; }
        public string? PackUnit { get; set; }
        public int PackFactor { get; set; }
        public decimal? PackPrice { get; set; }
        public decimal? Price { get; set; }
    }

    public async Task<Result<BillingResponse>> Handle(RetailCheckoutCommand cmd, CancellationToken ct)
    {
        if (BranchSql.IsAllBranchesMode(_branch))
            return Result<BillingResponse>.Failure(BranchRequiredException.Code, BranchRequiredException.DefaultMessage);
        var req = cmd.Request;
        var items = (req.Items ?? []).Where(i => i.Packs > 0).ToList();
        if (items.Count == 0)
            return Result<BillingResponse>.Failure("VALIDATION_ERROR", "Giỏ hàng trống.");
        if (req.PatientId == Guid.Empty)
            return Result<BillingResponse>.Failure("VALIDATION_ERROR", "Vui lòng chọn khách hàng.");

        var tenantId = _user.TenantId!.Value;
        using var conn = _dapper.CreateConnection();
        var patientOk = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM diab_his_pat_patients WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
            new { id = req.PatientId.ToString(), tenantId });
        if (patientOk == 0)
            return Result<BillingResponse>.Failure("PATIENT_NOT_FOUND", "Không tìm thấy khách hàng.");

        var ids = items.Select(i => i.DrugId).Distinct().ToArray();
        var drugs = (await conn.QueryAsync<RetailDrug>(
            @"SELECT CAST(id AS CHAR) AS Id, code AS Code, name AS Name, unit AS Unit, pack_unit AS PackUnit,
                     COALESCE(pack_factor,1) AS PackFactor, pack_price AS PackPrice, price AS Price
              FROM diab_his_pha_drugs
              WHERE tenant_id = @tenantId AND id IN @ids AND deleted_at IS NULL AND status = 'ACTIVE' AND allow_retail = 1",
            new { tenantId, ids })).ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);
        var missing = ids.FirstOrDefault(id => !drugs.ContainsKey(id));
        if (missing != null)
            return Result<BillingResponse>.Failure("RETAIL_ITEM_NOT_ALLOWED", "Có mặt hàng không được phép bán lẻ hoặc đã ngừng kinh doanh.");

        var billing = new Domain.Entities.Billing
        {
            TenantId = tenantId,
            BranchId = BranchSql.WriteBranch(_branch),
            PatientId = req.PatientId,
            EncounterId = null,
            BillNo = $"BL-{DateTime.Now:yyyyMM}-{Guid.NewGuid().ToString("N")[..5].ToUpper()}",
            Payer = "SELF",
            Note = string.IsNullOrWhiteSpace(req.Note) ? "Bán lẻ" : $"Bán lẻ: {req.Note.Trim()}",
            Status = BillingStatus.Draft,
            CreatedBy = _user.UserId,
        };
        foreach (var it in items)
        {
            var d = drugs[it.DrugId];
            var packUnit = string.IsNullOrWhiteSpace(d.PackUnit) ? d.Unit : d.PackUnit;
            var price = RetailPricing.PackPrice(d.PackPrice, d.Price, d.PackFactor);
            billing.Items.Add(new BillingItem
            {
                TenantId = tenantId,
                ItemType = "DRUG",
                RefId = Guid.TryParse(d.Id, out var g) ? g : null,
                Code = d.Code,
                Name = $"{d.Name} ({packUnit}{(d.PackFactor > 1 ? $" {d.PackFactor} {d.Unit}" : "")})",
                Quantity = it.Packs,
                UnitPrice = price,
                LineTotal = Math.Round(price * it.Packs, 0, MidpointRounding.AwayFromZero),
            });
        }

        BillingMapper.Recalculate(billing);
        _db.Billings.Add(billing);
        await _db.SaveChangesAsync(ct);
        return Result<BillingResponse>.Success(BillingMapper.ToDto(billing));
    }
}
