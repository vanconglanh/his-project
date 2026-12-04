using Dapper;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ProDiabHis.Application.Auth;
using ProDiabHis.Application.Common;
using ProDiabHis.Domain.Entities;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ProDiabHis.Application.Billing;

// ---- Commands + Queries ----

public record CreateBillingCommand(CreateBillingRequest Request) : IRequest<Result<BillingResponse>>;
public record GetBillingQuery(Guid Id) : IRequest<Result<BillingResponse>>;
public record ListBillingsQuery(
    string? Status, Guid? PatientId, Guid? EncounterId,
    DateOnly? FromDate, DateOnly? ToDate, string? Payer,
    int Page, int PageSize)
    : IRequest<Result<PagedResult<BillingResponse>>>;
public record UpdateBillingCommand(Guid Id, UpdateBillingRequest Request) : IRequest<Result<BillingResponse>>;
public record AddBillingItemCommand(Guid BillingId, BillingItemUpsertRequest Request) : IRequest<Result<BillingResponse>>;
public record DeleteBillingItemCommand(Guid ItemId) : IRequest<Result>;
public record FinalizeBillingCommand(Guid Id) : IRequest<Result<BillingResponse>>;
public record VoidBillingCommand(Guid Id, VoidBillingRequest Request) : IRequest<Result<BillingResponse>>;
public record ApplyBhytCommand(Guid Id, ApplyBhytRequest Request) : IRequest<Result<BillingResponse>>;
public record GetBillingByEncounterQuery(Guid EncounterId) : IRequest<Result<List<BillingResponse>>>;
public record ExportBillingPdfQuery(Guid Id) : IRequest<Result<byte[]>>;
public record AdjustExamFeeCommand(Guid BillingId, AdjustExamFeeRequest Request) : IRequest<Result<BillingResponse>>;

// ---- Mapping helpers ----

internal static class BillingMapper
{
    public static BillingItemDto ToItemDto(BillingItem i) => new(
        i.Id, i.ItemType, i.RefId, i.Code, i.Name,
        i.Quantity, i.UnitPrice, i.VatRate, i.DiscountPercent,
        i.LineTotal, i.BhytApplicable, i.BhytAmount,
        i.BaseUnitPrice, i.PriceSource, i.PriceOverrideId,
        i.IsExamFee, i.CoveredBySubscriptionId, i.AdjustReason, i.DiscountAmount);

    public static BillingResponse ToDto(Domain.Entities.Billing b, PatientSummaryDto? patient = null)
    {
        var items = b.Items.Select(ToItemDto).ToList();
        return new BillingResponse(
            b.Id, b.TenantId, b.EncounterId, b.PatientId, patient,
            b.BillNo, items, b.Subtotal, b.VatTotal, b.DiscountAmount,
            b.BhytAmount, b.PatientPayable, b.PaidAmount, b.Balance,
            b.Status, b.PaymentDueDate, b.Payer, b.Note,
            b.CreatedAt, b.CreatedBy, b.FinalizedAt, b.VoidReason);
    }

    public static void Recalculate(Domain.Entities.Billing b)
    {
        b.Subtotal = b.Items.Sum(i => i.LineTotal);
        b.VatTotal = b.Items.Sum(i => i.LineTotal * i.VatRate / 100);
        b.PatientPayable = b.Subtotal + b.VatTotal - b.DiscountAmount - b.BhytAmount;
        b.Balance = b.PatientPayable - b.PaidAmount;
    }
}

// ---- Handlers ----

public class CreateBillingHandler : IRequestHandler<CreateBillingCommand, Result<BillingResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IBillingCalculator _calculator;
    private readonly IDapperConnectionFactory _dapper;

    public CreateBillingHandler(
        IApplicationDbContext db, ITenantProvider tenant, ICurrentUser user,
        IBillingCalculator calculator, IDapperConnectionFactory dapper)
    {
        _db = db; _tenant = tenant; _user = user;
        _calculator = calculator; _dapper = dapper;
    }

    public async Task<Result<BillingResponse>> Handle(CreateBillingCommand cmd, CancellationToken ct)
    {
        var req = cmd.Request;
        var tenantId = _tenant.TenantId;

        // Check existing DRAFT/FINALIZED for same encounter
        var existing = await _db.Billings
            .AnyAsync(b => b.EncounterId == req.EncounterId && b.TenantId == tenantId
                && b.Status != BillingStatus.Void, ct);
        if (existing)
            return Result<BillingResponse>.Failure("BILLING_ALREADY_EXISTS",
                "Da co hoa don cho luot kham nay");

        var items = await _calculator.BuildItemsFromEncounterAsync(
            req.EncounterId, tenantId, req.IncludeDispensing, ct);

        // Generate bill_no
        var billNo = $"HD-{DateTime.Now:yyyyMM}-{Guid.NewGuid().ToString("N")[..5].ToUpper()}";

        var billing = new Domain.Entities.Billing
        {
            TenantId = tenantId,
            EncounterId = req.EncounterId,
            PatientId = await GetPatientIdFromEncounterAsync(req.EncounterId, tenantId),
            BillNo = billNo,
            Payer = req.Payer,
            Note = req.Note,
            Status = BillingStatus.Draft,
            CreatedBy = _user.UserId,
            Items = items
        };

        BillingMapper.Recalculate(billing);
        _db.Billings.Add(billing);
        await _db.SaveChangesAsync(ct);

        return Result<BillingResponse>.Success(BillingMapper.ToDto(billing));
    }

    private async Task<Guid> GetPatientIdFromEncounterAsync(Guid encounterId, int tenantId)
    {
        using var conn = _dapper.CreateConnection();
        // BAO MAT (cross-tenant): rang buoc tenant_id de khong lay luot kham cua tenant khac.
        var pid = await conn.ExecuteScalarAsync<string?>(
            "SELECT patient_id FROM diab_his_enc_encounters WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
            new { id = encounterId.ToString(), tenantId });
        return pid != null ? Guid.Parse(pid) : Guid.Empty;
    }
}

public class GetBillingHandler : IRequestHandler<GetBillingQuery, Result<BillingResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly IDapperConnectionFactory _dapper;

    public GetBillingHandler(IApplicationDbContext db, ITenantProvider tenant, IDapperConnectionFactory dapper)
    {
        _db = db; _tenant = tenant; _dapper = dapper;
    }

    public async Task<Result<BillingResponse>> Handle(GetBillingQuery query, CancellationToken ct)
    {
        var b = await _db.Billings
            .Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == query.Id && x.TenantId == _tenant.TenantId, ct);
        if (b == null) return Result<BillingResponse>.Failure("BILLING_NOT_FOUND", "Không tìm thấy hoá đơn");

        var patient = await GetPatientSummaryAsync(b.PatientId);
        return Result<BillingResponse>.Success(BillingMapper.ToDto(b, patient));
    }

    internal async Task<PatientSummaryDto?> GetPatientSummaryAsync(Guid patientId)
    {
        using var conn = _dapper.CreateConnection();
        // BAO MAT (cross-tenant): loc them tenant_id de khong lo ho so benh nhan tenant khac
        // ngay ca khi hoa don tham chieu patient_id ngoai tenant (defense-in-depth).
        var row = await conn.QueryFirstOrDefaultAsync<dynamic>(
            "SELECT full_name, date_of_birth AS dob, dob_year_only, gender, phone_enc FROM diab_his_pat_patients WHERE id = @id AND tenant_id = @tenantId AND deleted_at IS NULL",
            new { id = patientId.ToString(), tenantId = _tenant.TenantId });
        if (row == null) return null;
        return new PatientSummaryDto(
            (string)row.full_name,
            row.dob == null ? (DateOnly?)null : DateOnly.FromDateTime((DateTime)row.dob),
            (string?)row.gender,
            PiiCrypto.Unprotect((string?)row.phone_enc),
            null, Convert.ToBoolean((object)row.dob_year_only));
    }
}

public class ListBillingsHandler : IRequestHandler<ListBillingsQuery, Result<PagedResult<BillingResponse>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ITenantProvider _tenant;

    public ListBillingsHandler(IDapperConnectionFactory db, ITenantProvider tenant)
    {
        _db = db; _tenant = tenant;
    }

    public async Task<Result<PagedResult<BillingResponse>>> Handle(ListBillingsQuery query, CancellationToken ct)
    {
        using var conn = _db.CreateConnection();
        var where = "WHERE b.tenant_id = @tenantId AND b.deleted_at IS NULL";
        var p = new DynamicParameters();
        p.Add("tenantId", _tenant.TenantId);

        if (!string.IsNullOrEmpty(query.Status)) { where += " AND b.status = @status"; p.Add("status", query.Status); }
        if (query.PatientId.HasValue) { where += " AND b.patient_id = @pid"; p.Add("pid", query.PatientId.ToString()); }
        if (query.EncounterId.HasValue) { where += " AND b.encounter_id = @eid"; p.Add("eid", query.EncounterId.ToString()); }
        if (query.FromDate.HasValue) { where += " AND DATE(b.created_at) >= @from"; p.Add("from", query.FromDate.Value.ToString("yyyy-MM-dd")); }
        if (query.ToDate.HasValue) { where += " AND DATE(b.created_at) <= @to"; p.Add("to", query.ToDate.Value.ToString("yyyy-MM-dd")); }
        if (!string.IsNullOrEmpty(query.Payer)) { where += " AND b.payer = @payer"; p.Add("payer", query.Payer); }

        var total = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM diab_his_bil_billing b {where}", p);
        var offset = (query.Page - 1) * query.PageSize;
        p.Add("limit", query.PageSize); p.Add("offset", offset);

        var rows = await conn.QueryAsync<dynamic>(
            $@"SELECT b.* FROM diab_his_bil_billing b {where}
               ORDER BY b.created_at DESC LIMIT @limit OFFSET @offset", p);

        // GHI CHU: MySqlConnector mac dinh doc cot CHAR(36) chua gia tri dang UUID thanh
        // System.Guid (khong phai string) khi query khong generic (dynamic row). Ep kieu truc tiep
        // (string?)r.id se nem RuntimeBinderException "Cannot convert type 'System.Guid' to 'string'".
        // Dung ToGuidOrEmpty/ToGuidOrNull de nhan ca 2 truong hop (Guid hoac string) mot cach an toan.
        var rowList = rows.ToList();

        // BUG FIX (UX): truoc day patient_summary luon = null o danh sach hoa don -> man
        // Thu ngan/Hoa don khong biet dang thu/xem cua benh nhan nao (cot "Benh nhan" trong
        // rong). GetBillingHandler (xem 1 hoa don) da co goi GetPatientSummaryAsync, nhung
        // ListBillingsHandler thi khong. Batch load 1 lan cho ca trang thay vi N+1 query.
        var patientIds = rowList
            .Select(r => (string?)r.patient_id)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct()
            .ToList();
        var patientMap = new Dictionary<string, PatientSummaryDto>();
        if (patientIds.Count > 0)
        {
            // BAO MAT (cross-tenant): rang buoc tenant_id de batch load ten benh nhan khong
            // vo tinh lay ho so tenant khac neu co patient_id la (defense-in-depth).
            var patientRows = await conn.QueryAsync<dynamic>(
                "SELECT id, full_name, date_of_birth AS dob, dob_year_only, gender, phone_enc FROM diab_his_pat_patients WHERE id IN @ids AND tenant_id = @tenantId AND deleted_at IS NULL",
                new { ids = patientIds, tenantId = _tenant.TenantId });
            foreach (var pr in patientRows)
            {
                patientMap[(string)pr.id] = new PatientSummaryDto(
                    (string)pr.full_name,
                    pr.dob == null ? (DateOnly?)null : DateOnly.FromDateTime((DateTime)pr.dob),
                    (string?)pr.gender,
                    PiiCrypto.Unprotect((string?)pr.phone_enc),
                    null, Convert.ToBoolean((object)pr.dob_year_only));
            }
        }

        var items = rowList.Select(r =>
        {
            var pid = (string?)r.patient_id;
            var patient = pid != null && patientMap.TryGetValue(pid, out var p) ? p : null;
            return new BillingResponse(
            ToGuidOrEmpty(r.id),
            (int)r.tenant_id,
            ToGuidOrNull(r.encounter_id),
            ToGuidOrEmpty(r.patient_id),
            patient,
            (string?)r.bill_no, new List<BillingItemDto>(),
            r.subtotal == null ? 0m : (decimal)r.subtotal,
            r.vat_total == null ? 0m : (decimal)r.vat_total,
            r.discount_amount == null ? 0m : (decimal)r.discount_amount,
            r.bhyt_amount == null ? 0m : (decimal)r.bhyt_amount,
            r.patient_payable == null ? 0m : (decimal)r.patient_payable,
            r.paid_amount == null ? 0m : (decimal)r.paid_amount,
            r.balance == null ? 0m : (decimal)r.balance,
            (string)r.status,
            r.payment_due_date == null ? (DateOnly?)null : DateOnly.FromDateTime((DateTime)r.payment_due_date),
            (string)r.payer, (string?)r.note,
            (DateTime)r.created_at,
            ToGuidOrNull(r.created_by),
            r.finalized_at == null ? null : (DateTime?)r.finalized_at,
            (string?)r.void_reason);
        }).ToList();

        return Result<PagedResult<BillingResponse>>.Success(
            new PagedResult<BillingResponse>(items, query.Page, query.PageSize, total));
    }

    /// <summary>
    /// Nhan gia tri tho tu dynamic row Dapper (co the la Guid hoac string tuy MySqlConnector suy dien)
    /// va tra ve Guid?; null neu khong parse duoc / gia tri null.
    /// </summary>
    private static Guid? ToGuidOrNull(object? value) => value switch
    {
        null => null,
        Guid g => g,
        string s when Guid.TryParse(s, out var parsed) => parsed,
        _ => null
    };

    private static Guid ToGuidOrEmpty(object? value) => ToGuidOrNull(value) ?? Guid.Empty;
}

public class UpdateBillingHandler : IRequestHandler<UpdateBillingCommand, Result<BillingResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;

    public UpdateBillingHandler(IApplicationDbContext db, ITenantProvider tenant)
    {
        _db = db; _tenant = tenant;
    }

    public async Task<Result<BillingResponse>> Handle(UpdateBillingCommand cmd, CancellationToken ct)
    {
        var b = await _db.Billings.Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == cmd.Id && x.TenantId == _tenant.TenantId, ct);
        if (b == null) return Result<BillingResponse>.Failure("BILLING_NOT_FOUND", "Không tìm thấy hoá đơn");
        if (b.Status != BillingStatus.Draft)
            return Result<BillingResponse>.Failure("BILLING_ALREADY_FINALIZED", "Hoá đơn đã chốt");

        if (cmd.Request.Note != null) b.Note = cmd.Request.Note;
        if (cmd.Request.DiscountAmount.HasValue)
        {
            b.DiscountAmount = cmd.Request.DiscountAmount.Value;
            BillingMapper.Recalculate(b);
        }
        if (cmd.Request.PaymentDueDate.HasValue) b.PaymentDueDate = cmd.Request.PaymentDueDate;
        await _db.SaveChangesAsync(ct);
        return Result<BillingResponse>.Success(BillingMapper.ToDto(b));
    }
}

public class AddBillingItemHandler : IRequestHandler<AddBillingItemCommand, Result<BillingResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly IServicePriceResolver _priceResolver;

    public AddBillingItemHandler(IApplicationDbContext db, ITenantProvider tenant, IServicePriceResolver priceResolver)
    {
        _db = db; _tenant = tenant; _priceResolver = priceResolver;
    }

    public async Task<Result<BillingResponse>> Handle(AddBillingItemCommand cmd, CancellationToken ct)
    {
        var b = await _db.Billings.Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == cmd.BillingId && x.TenantId == _tenant.TenantId, ct);
        if (b == null) return Result<BillingResponse>.Failure("BILLING_NOT_FOUND", "Không tìm thấy hoá đơn");
        if (b.Status != BillingStatus.Draft)
            return Result<BillingResponse>.Failure("BILLING_ALREADY_FINALIZED", "Hoá đơn đã chốt");

        var req = cmd.Request;

        // BR-73: khi dong hoa don la dich vu tham chieu danh muc (Type=SERVICE, RefId=service_id),
        // KHONG tin gia tu client - luon resolve server-side qua IServicePriceResolver (BR-70..76)
        // roi snapshot base_unit_price/price_source/price_override_id de doi soat, khong join lai
        // bang gia khi in lai hoa don cu.
        var unitPrice = req.UnitPrice;
        decimal? baseUnitPrice = null;
        string? priceSource = null;
        Guid? priceOverrideId = null;
        if (req.Type == "SERVICE" && req.RefId.HasValue)
        {
            var resolved = await _priceResolver.ResolveAsync(
                b.TenantId, req.RefId.Value, b.BranchId, DateOnly.FromDateTime(DateTime.UtcNow), ct);
            if (resolved != null)
            {
                unitPrice = resolved.Price;
                baseUnitPrice = resolved.Price;
                priceSource = resolved.PriceSource;
                priceOverrideId = resolved.PriceOverrideId;
            }
        }

        var lineTotal = req.Quantity * unitPrice * (1 - req.DiscountPercent / 100);
        var item = new BillingItem
        {
            BillingId = b.Id,
            TenantId = b.TenantId,
            ItemType = req.Type,
            RefId = req.RefId,
            Code = req.Code,
            Name = req.Name,
            Quantity = req.Quantity,
            UnitPrice = unitPrice,
            VatRate = req.VatRate,
            DiscountPercent = req.DiscountPercent,
            LineTotal = lineTotal,
            BhytApplicable = req.BhytApplicable,
            BaseUnitPrice = baseUnitPrice,
            PriceSource = priceSource,
            PriceOverrideId = priceOverrideId
        };
        b.Items.Add(item);
        // Do BillingItemConfiguration.Ignore(x => x.Billing) khien navigation dependent->principal
        // khong duoc EF theo doi, graph-detection khi SaveChanges khong the tu suy ra item moi la
        // Added (item.Id da duoc client set = Guid.NewGuid() nen EF khong the tu phan biet Added/Modified
        // dua tren key). Phai add tuong minh vao DbSet de dam bao state = Added -> phat sinh INSERT dung.
        _db.BillingItems.Add(item);
        BillingMapper.Recalculate(b);
        await _db.SaveChangesAsync(ct);
        return Result<BillingResponse>.Success(BillingMapper.ToDto(b));
    }
}

public class DeleteBillingItemHandler : IRequestHandler<DeleteBillingItemCommand, Result>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;

    public DeleteBillingItemHandler(IApplicationDbContext db, ITenantProvider tenant)
    {
        _db = db; _tenant = tenant;
    }

    public async Task<Result> Handle(DeleteBillingItemCommand cmd, CancellationToken ct)
    {
        var item = await _db.BillingItems.FirstOrDefaultAsync(i => i.Id == cmd.ItemId, ct);
        if (item == null) return Result.Failure("ITEM_NOT_FOUND", "Không tìm thấy mục");

        // Dong phi kham luon phai hien thi -> cam xoa; thu ngan chi dieu chinh tien (AdjustExamFee).
        if (item.IsExamFee)
            return Result.Failure("EXAM_FEE_CANNOT_DELETE",
                "Không thể xoá dòng phí khám. Dùng chức năng điều chỉnh để sửa tiền.");

        var b = await _db.Billings.Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == item.BillingId && x.TenantId == _tenant.TenantId, ct);
        if (b == null || b.Status != BillingStatus.Draft)
            return Result.Failure("BILLING_NOT_EDITABLE", "Không thể xoá mục của hoá đơn này");

        _db.BillingItems.Remove(item);
        b.Items.Remove(item);
        BillingMapper.Recalculate(b);
        await _db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public class FinalizeBillingHandler : IRequestHandler<FinalizeBillingCommand, Result<BillingResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;

    public FinalizeBillingHandler(IApplicationDbContext db, ITenantProvider tenant)
    {
        _db = db; _tenant = tenant;
    }

    public async Task<Result<BillingResponse>> Handle(FinalizeBillingCommand cmd, CancellationToken ct)
    {
        var b = await _db.Billings.Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == cmd.Id && x.TenantId == _tenant.TenantId, ct);
        if (b == null) return Result<BillingResponse>.Failure("BILLING_NOT_FOUND", "Không tìm thấy hoá đơn");
        if (b.Status == BillingStatus.Finalized)
            return Result<BillingResponse>.Failure("BILLING_ALREADY_FINALIZED", "Hoá đơn đã chốt");
        if (b.Status == BillingStatus.Void)
            return Result<BillingResponse>.Failure("BILLING_VOID", "Hoá đơn đã huỷ");

        b.Status = BillingStatus.Finalized;
        b.FinalizedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return Result<BillingResponse>.Success(BillingMapper.ToDto(b));
    }
}

public class VoidBillingHandler : IRequestHandler<VoidBillingCommand, Result<BillingResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;

    private readonly IDapperConnectionFactory _dapper;

    public VoidBillingHandler(IApplicationDbContext db, ITenantProvider tenant, IDapperConnectionFactory dapper)
    {
        _db = db; _tenant = tenant; _dapper = dapper;
    }

    public async Task<Result<BillingResponse>> Handle(VoidBillingCommand cmd, CancellationToken ct)
    {
        var b = await _db.Billings.Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == cmd.Id && x.TenantId == _tenant.TenantId, ct);
        if (b == null) return Result<BillingResponse>.Failure("BILLING_NOT_FOUND", "Không tìm thấy hoá đơn");

        b.Status = BillingStatus.Void;
        b.VoidReason = cmd.Request.Reason;
        await _db.SaveChangesAsync(ct);
        // K-407: huy hoa don ban le da tru kho -> cong lai dung lo.
        await RetailStockService.SyncAsync(_dapper, b, null, null);
        return Result<BillingResponse>.Success(BillingMapper.ToDto(b));
    }
}

public class ApplyBhytHandler : IRequestHandler<ApplyBhytCommand, Result<BillingResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly IBhytCoPayCalculator _calculator;

    public ApplyBhytHandler(IApplicationDbContext db, ITenantProvider tenant, IBhytCoPayCalculator calculator)
    {
        _db = db; _tenant = tenant; _calculator = calculator;
    }

    public async Task<Result<BillingResponse>> Handle(ApplyBhytCommand cmd, CancellationToken ct)
    {
        var b = await _db.Billings.Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == cmd.Id && x.TenantId == _tenant.TenantId, ct);
        if (b == null) return Result<BillingResponse>.Failure("BILLING_NOT_FOUND", "Không tìm thấy hoá đơn");
        if (b.Status == BillingStatus.Void)
            return Result<BillingResponse>.Failure("BILLING_INVALID_BHYT", "Hoá đơn đã huỷ");

        var req = cmd.Request;
        var result = _calculator.Calculate(new BhytCoPayInput(
            req.BhytCardNo, req.CopayRate, req.RightRoute, b.Items.ToList()));

        foreach (var r in result.ItemResults)
        {
            var item = b.Items.FirstOrDefault(i => i.Id == r.ItemId);
            if (item != null) item.BhytAmount = r.BhytAmount;
        }

        b.BhytAmount = result.BhytAmount;
        b.PatientPayable = result.PatientPayable;
        b.RightRoute = req.RightRoute;
        b.Balance = b.PatientPayable - b.PaidAmount;
        await _db.SaveChangesAsync(ct);
        return Result<BillingResponse>.Success(BillingMapper.ToDto(b));
    }
}

public class GetBillingByEncounterHandler : IRequestHandler<GetBillingByEncounterQuery, Result<List<BillingResponse>>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;

    public GetBillingByEncounterHandler(IApplicationDbContext db, ITenantProvider tenant)
    {
        _db = db; _tenant = tenant;
    }

    public async Task<Result<List<BillingResponse>>> Handle(GetBillingByEncounterQuery query, CancellationToken ct)
    {
        var billings = await _db.Billings
            .Include(b => b.Items)
            .Where(b => b.EncounterId == query.EncounterId && b.TenantId == _tenant.TenantId)
            .ToListAsync(ct);
        return Result<List<BillingResponse>>.Success(billings.Select(b => BillingMapper.ToDto(b)).ToList());
    }
}

/// <summary>Thu ngan dieu chinh dong phi kham tren hoa don nhap (DRAFT): doi loai kham, sua don gia
/// (ke ca 0), giam gia %, kem ly do -> ghi audit log. Khong xoa dong (luon hien thi).</summary>
public class AdjustExamFeeHandler : IRequestHandler<AdjustExamFeeCommand, Result<BillingResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly IServicePriceResolver _priceResolver;
    private readonly IAuditService _audit;

    public AdjustExamFeeHandler(IApplicationDbContext db, ITenantProvider tenant,
        IServicePriceResolver priceResolver, IAuditService audit)
    {
        _db = db; _tenant = tenant; _priceResolver = priceResolver; _audit = audit;
    }

    public async Task<Result<BillingResponse>> Handle(AdjustExamFeeCommand cmd, CancellationToken ct)
    {
        var req = cmd.Request;
        if (string.IsNullOrWhiteSpace(req.Reason))
            return Result<BillingResponse>.Failure("EXAM_FEE_REASON_REQUIRED", "Vui lòng nhập lý do điều chỉnh phí khám");

        var b = await _db.Billings.Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == cmd.BillingId && x.TenantId == _tenant.TenantId, ct);
        if (b == null) return Result<BillingResponse>.Failure("BILLING_NOT_FOUND", "Không tìm thấy hoá đơn");
        if (b.Status != BillingStatus.Draft)
            return Result<BillingResponse>.Failure("BILLING_ALREADY_FINALIZED", "Chỉ điều chỉnh phí khám khi hoá đơn còn nháp");

        var item = b.Items.FirstOrDefault(i => i.IsExamFee);
        if (item == null) return Result<BillingResponse>.Failure("EXAM_FEE_NOT_FOUND", "Hoá đơn không có dòng phí khám");

        var before = new { item.RefId, item.Code, item.Name, item.UnitPrice, item.DiscountPercent, item.LineTotal };

        // 1) Doi loai kham -> resolve lai gia server-side (BR-73).
        if (req.ExamServiceId.HasValue && req.ExamServiceId.Value != item.RefId)
        {
            var svc = await _db.BillingServices
                .FirstOrDefaultAsync(s => s.Id == req.ExamServiceId.Value && s.TenantId == _tenant.TenantId && s.IsActive, ct);
            if (svc == null) return Result<BillingResponse>.Failure("SERVICE_NOT_FOUND", "Không tìm thấy dịch vụ khám");

            var resolved = await _priceResolver.ResolveAsync(
                b.TenantId, svc.Id, b.BranchId, DateOnly.FromDateTime(DateTime.UtcNow), ct);
            item.RefId = svc.Id;
            item.Code = svc.Code;
            item.Name = svc.Name;
            item.VatRate = svc.VatRate;
            item.UnitPrice = resolved?.Price ?? svc.Price;
            item.BaseUnitPrice = resolved?.Price ?? svc.Price;
            item.PriceSource = resolved?.PriceSource;
            item.PriceOverrideId = resolved?.PriceOverrideId;
            // doi loai kham -> huy danh dau "trong goi" (gia do thu ngan quyet dinh)
            item.CoveredBySubscriptionId = null;
            item.CoveredByUsageLogId = null;
        }

        // 2) Sua don gia (cho phep 0).
        if (req.UnitPrice.HasValue)
        {
            item.UnitPrice = req.UnitPrice.Value < 0 ? 0 : req.UnitPrice.Value;
            item.CoveredBySubscriptionId = null; // thu ngan ghi de gia -> khong con "trong goi"
            item.CoveredByUsageLogId = null;
        }

        // 3) Giam gia %.
        if (req.DiscountPercent.HasValue)
        {
            var d = req.DiscountPercent.Value;
            item.DiscountPercent = d < 0 ? 0 : (d > 100 ? 100 : d);
        }

        item.LineTotal = Math.Max(0, ExamFeeLogic.LineTotal(item.UnitPrice, item.DiscountPercent) - item.DiscountAmount);
        item.AdjustReason = req.Reason.Trim();

        BillingMapper.Recalculate(b);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync("ADJUST_EXAM_FEE", "Billing", b.Id.ToString(),
            new { billingId = b.Id, itemId = item.Id, reason = item.AdjustReason, before,
                  after = new { item.RefId, item.Code, item.Name, item.UnitPrice, item.DiscountPercent, item.LineTotal } },
            ct);

        return Result<BillingResponse>.Success(BillingMapper.ToDto(b));
    }
}

public class ExportBillingPdfHandler : IRequestHandler<ExportBillingPdfQuery, Result<byte[]>>
{
    private readonly IApplicationDbContext _db;
    private readonly IDapperConnectionFactory _dapper;
    private readonly ITenantProvider _tenant;
    private readonly IInvoicePdfGenerator _pdfGen;

    public ExportBillingPdfHandler(IApplicationDbContext db, IDapperConnectionFactory dapper,
        ITenantProvider tenant, IInvoicePdfGenerator pdfGen)
    {
        _db = db; _dapper = dapper; _tenant = tenant; _pdfGen = pdfGen;
    }

    public async Task<Result<byte[]>> Handle(ExportBillingPdfQuery query, CancellationToken ct)
    {
        var b = await _db.Billings.Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == query.Id && x.TenantId == _tenant.TenantId, ct);
        if (b == null) return Result<byte[]>.Failure("BILLING_NOT_FOUND", "Không tìm thấy hoá đơn");

        // Dung chung template hoa don (letterhead tenant); hoa don chua chot in nhan "BAN NHAP"
        var (dto, letterhead) = await BillingPrintData.LoadAsync(_dapper, b, _tenant.TenantId);
        var copyLabel = b.Status == BillingStatus.Draft ? "BẢN NHÁP — chưa chốt hoá đơn" : "BẢN XEM";
        var pdf = await _pdfGen.GenerateAsync(dto, copyLabel, false, ct, letterhead);
        return Result<byte[]>.Success(pdf);
    }
}

