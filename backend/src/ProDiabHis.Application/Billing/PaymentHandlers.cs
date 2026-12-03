using System.Data;
using Dapper;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ProDiabHis.Application.Auth;
using ProDiabHis.Application.Billing.InterBranchDebts;
using ProDiabHis.Application.Common;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.Billing;

// ---- Commands + Queries ----

public record CreatePaymentCommand(CreatePaymentRequest Request) : IRequest<Result<PaymentResponse>>;
public record GetPaymentQuery(Guid Id) : IRequest<Result<PaymentResponse>>;
public record ListPaymentsQuery(
    Guid? BillingId, string? Method, string? Status,
    DateOnly? FromDate, DateOnly? ToDate, int Page, int PageSize)
    : IRequest<Result<PagedResult<PaymentResponse>>>;
public record RefundPaymentCommand(Guid PaymentId, RefundPaymentRequest Request) : IRequest<Result<PaymentResponse>>;
public record VoidPaymentCommand(Guid PaymentId, VoidPaymentRequest Request) : IRequest<Result<PaymentResponse>>;
public record ListPaymentMethodsQuery : IRequest<Result<List<PaymentMethodDto>>>;
public record GenerateQrCommand(QrGenerateApiRequest Request) : IRequest<Result<QrCodeResponseDto>>;
public record GetQrStatusQuery(Guid QrId) : IRequest<Result<QrCodeResponseDto>>;
public record ProcessQrWebhookCommand(string Provider, string Payload, string Signature)
    : IRequest<Result>;
public record CardChargeCommand(CardChargeApiRequest Request) : IRequest<Result<PaymentResponse>>;
public record GenerateDynamicBillingQrCommand(Guid BillingId) : IRequest<Result<DynamicBillingQrResponse>>;

// ---- Validators ----

public class CreatePaymentValidator : AbstractValidator<CreatePaymentRequest>
{
    public CreatePaymentValidator()
    {
        RuleFor(x => x.BillingId).NotEmpty().WithMessage("Thiếu mã hóa đơn");
        RuleFor(x => x.Amount).GreaterThan(0).WithMessage("Số tiền thanh toán phải lớn hơn 0");
        RuleFor(x => x.Method).NotEmpty().WithMessage("Thiếu phương thức thanh toán");
    }
}

// BUG-04: validator tren khai bao cho CreatePaymentRequest, nhung MediatR pipeline resolve
// IValidator<CreatePaymentCommand> -> KHONG khop -> validator KHONG BAO GIO chay (so tien 0/am/vuot
// deu lot qua). Phai co lop bocap Command bang RuleFor(x => x.Request).SetValidator(...) nhu Patient/
// Appointment. (Kiem tra chan lop loi nay bang ValidatorWrappingArchitectureTests.)
public class CreatePaymentCommandValidator : AbstractValidator<CreatePaymentCommand>
{
    public CreatePaymentCommandValidator()
    {
        RuleFor(x => x.Request).NotNull().WithMessage("Thiếu dữ liệu thanh toán")
            .SetValidator(new CreatePaymentValidator());
    }
}

// ---- Mapping ----

internal static class PaymentMapper
{
    public static PaymentResponse ToDto(Payment p) => new(
        p.Id, p.TenantId, p.BillingId, p.Amount, p.Method,
        p.Reference, p.Status, p.Provider, p.ProviderTxnId,
        p.PaidAt, p.PaidBy, p.CashierShiftId, p.Note,
        p.RefundedAmount, p.CreatedAt);

    public static QrCodeResponseDto ToQrDto(QrCode q) => new(
        q.Id, q.BillingId, q.Provider, q.QrPayload, q.QrUrl,
        q.Amount, q.ExpiresAt, q.PaidAt, q.Status, q.TransactionRef);
}

// ---- Handlers ----

public class CreatePaymentHandler : IRequestHandler<CreatePaymentCommand, Result<PaymentResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly ICashierShiftService _shiftSvc;
    private readonly IBranchProvider _branchProvider;
    private readonly IDapperConnectionFactory _dapper;

    public CreatePaymentHandler(
        IApplicationDbContext db, ITenantProvider tenant,
        ICurrentUser user, ICashierShiftService shiftSvc,
        IBranchProvider branchProvider, IDapperConnectionFactory dapper)
    {
        _db = db; _tenant = tenant; _user = user; _shiftSvc = shiftSvc;
        _branchProvider = branchProvider; _dapper = dapper;
    }

    public async Task<Result<PaymentResponse>> Handle(CreatePaymentCommand cmd, CancellationToken ct)
    {
        var req = cmd.Request;
        // BR-85: cho phep tra no HOA DON CUA CHI NHANH KHAC (benh nhan xuat trinh dung ma hoa don).
        // Billing co global query filter theo chi nhanh hien tai -> phai IgnoreQueryFilters de tra ho
        // hoa don CN khac, van dam bao cach ly tenant (tra theo id chinh xac, tuong tu BR-22/BR-25).
        var billing = await _db.Billings.IgnoreQueryFilters()
            .FirstOrDefaultAsync(b => b.Id == req.BillingId && b.TenantId == _tenant.TenantId && b.DeletedAt == null, ct);
        if (billing == null)
            return Result<PaymentResponse>.Failure("BILLING_NOT_FOUND", "Không tìm thấy hoá đơn");
        if (billing.Status == BillingStatus.Void)
            return Result<PaymentResponse>.Failure("PAYMENT_AMOUNT_INVALID", "Hoá đơn đã huỷ");

        // BUG-04: chan so tien VUOT so con phai thu (vd 999.999.999d) -> tranh hoa don PaidAmount
        // vuot xa, balance am. Hoan tien di theo duong RefundPayment (co quyen payment.refund rieng),
        // KHONG cho amount am/0 lot qua o day (validator cap Command da chan >0; day chan tran vuot).
        var remainingDue = billing.PatientPayable - billing.PaidAmount;
        if (req.Amount > remainingDue)
            return Result<PaymentResponse>.Failure("PAYMENT_AMOUNT_EXCEEDS_BALANCE",
                $"Số tiền thanh toán ({req.Amount:N0}đ) vượt quá số còn phải thu ({remainingDue:N0}đ)");

        // Auto-attach cashier shift
        Guid? shiftId = null;
        if (_user.UserId.HasValue)
        {
            var shift = await _shiftSvc.GetOpenShiftAsync(_user.UserId.Value, _tenant.TenantId, ct);
            shiftId = shift?.Id;
        }

        // BR-32/BR-85: moi khoan thu tien PHAI gan dung 1 chi nhanh dang hoat dong (noi thu tien,
        // dong tien) - lay tu IBranchProvider (server-side), KHONG trust input client.
        var currentBranchId = _branchProvider.BranchId;

        var payment = new Payment
        {
            TenantId = _tenant.TenantId,
            BranchId = currentBranchId > 0 ? currentBranchId : null,
            BillingId = req.BillingId,
            CashierShiftId = shiftId,
            Amount = req.Amount,
            Method = req.Method,
            Reference = req.Reference,
            Provider = req.Provider,
            ProviderTxnId = req.ProviderTxnId,
            Note = req.Note,
            Status = PaymentStatus.Completed,
            PaidAt = DateTime.UtcNow,
            PaidBy = _user.UserId,
            CreatedBy = _user.UserId
        };

        _db.Payments.Add(payment);

        // Update billing (BR-86: doanh thu ghi nhan o billing.BranchId - KHONG dung o day, chi cap nhat cong no)
        billing.PaidAmount += req.Amount;
        billing.Balance = billing.PatientPayable - billing.PaidAmount;
        billing.Status = billing.Balance <= 0 ? BillingStatus.Paid : BillingStatus.PartialPaid;

        // K-407: hoa don ban le thu du -> tru ton kho chi nhanh theo lo FEFO TRUOC khi ghi nhan thanh toan;
        // khong du ton -> bao loi, khong ghi thanh toan, khong tru am. Luu that bai -> cong lai.
        var retailDeducted = false;
        if (RetailStockRules.IsRetail(billing.EncounterId, billing.BillNo))
        {
            using var rc = (IDbConnection)_dapper.CreateConnection();
            var active = await RetailStockService.HasActiveDeductionAsync(rc, _tenant.TenantId, billing.Id);
            if (RetailStockRules.Decide(billing.Status, billing.PaidAmount, active) == RetailStockAction.Deduct)
            {
                try
                {
                    await RetailStockService.DeductAsync(_dapper, _tenant.TenantId, billing.Id,
                        billing.BranchId ?? (currentBranchId > 0 ? currentBranchId : null), _user.UserId?.ToString());
                    retailDeducted = true;
                }
                catch (RetailStockError ex)
                {
                    return Result<PaymentResponse>.Failure(ex.Code, ex.Message);
                }
            }
        }

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch
        {
            if (retailDeducted) await RetailStockService.RestoreAsync(_dapper, _tenant.TenantId, billing.Id);
            throw;
        }

        // BUG-F10: khi hoa don chuyen PAID, cap nhat NGUOC moi cls_round cung tenant + cung
        // encounter sang PAID va gan billing_id, tranh 2 co che (thanh toan hoa don vs
        // POST /cls-rounds/{id}/pay) chay song song khong noi chuyen nhau (KTV bi chan
        // CLS_ORDER_UNPAID du hoa don da thu du). Dung Dapper (IDapperConnectionFactory da
        // co san trong handler nay) vi ClsOrderRound chua duoc khai bao DbSet trong
        // IApplicationDbContext (file dung chung, ngoai pham vi duoc sua cua domain Billing/CLS).
        if (billing.Status == BillingStatus.Paid && billing.EncounterId.HasValue)
        {
            using var conn2 = (IDbConnection)_dapper.CreateConnection();
            conn2.Open();
            await conn2.ExecuteAsync(@"
                UPDATE diab_his_cls_order_rounds
                   SET payment_status = 'PAID',
                       billing_id = @BillingId,
                       paid_at = COALESCE(paid_at, @Now),
                       paid_by = COALESCE(paid_by, @Uid),
                       updated_at = @Now,
                       updated_by = @Uid
                 WHERE tenant_id = @TenantId
                   AND encounter_id = @EncounterId
                   AND payment_status <> 'PAID'
                   AND deleted_at IS NULL",
                new
                {
                    BillingId = billing.Id.ToString(),
                    Now = DateTime.UtcNow,
                    Uid = _user.UserId?.ToString(),
                    TenantId = _tenant.TenantId,
                    EncounterId = billing.EncounterId.Value.ToString()
                });
        }

        // BR-85: thu ho hoa don chi nhanh khac -> sinh but toan cong no noi bo (debtor=chi nhanh dang
        // thu tien, creditor=chi nhanh phat sinh hoa don). Cung chi nhanh hoac billing chua gan chi
        // nhanh -> khong sinh (xem InterBranchDebtCalculator - pure logic, co unit test rieng).
        if (currentBranchId > 0)
        {
            var pair = InterBranchDebtCalculator.ComputeForCrossBranchPayment(billing.BranchId, currentBranchId);
            if (pair.HasValue)
            {
                using var conn = (IDbConnection)_dapper.CreateConnection();
                conn.Open();
                await conn.ExecuteAsync(@"
                    INSERT INTO diab_his_bil_inter_branch_debts
                        (id, tenant_id, debtor_branch_id, creditor_branch_id, amount, source_type,
                         source_ref_id, source_ref_code, status, note, created_by, created_at)
                    VALUES
                        (UUID(), @tenantId, @debtorId, @creditorId, @amount, @sourceType,
                         @sourceRefId, @sourceRefCode, 'OPEN', @note, @userId, UTC_TIMESTAMP())",
                    new
                    {
                        tenantId = _tenant.TenantId,
                        debtorId = pair.Value.DebtorBranchId,
                        creditorId = pair.Value.CreditorBranchId,
                        amount = req.Amount,
                        sourceType = InterBranchDebtSourceType.CrossBranchPayment,
                        sourceRefId = payment.Id.ToString(),
                        sourceRefCode = billing.BillNo,
                        note = $"Thu no cheo hoa don {billing.BillNo ?? billing.Id.ToString()} tai chi nhanh khac",
                        userId = _user.UserId?.ToString()
                    });
            }
        }

        return Result<PaymentResponse>.Success(PaymentMapper.ToDto(payment));
    }
}

public class GetPaymentHandler : IRequestHandler<GetPaymentQuery, Result<PaymentResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;

    public GetPaymentHandler(IApplicationDbContext db, ITenantProvider tenant)
    {
        _db = db; _tenant = tenant;
    }

    public async Task<Result<PaymentResponse>> Handle(GetPaymentQuery query, CancellationToken ct)
    {
        var p = await _db.Payments
            .FirstOrDefaultAsync(x => x.Id == query.Id && x.TenantId == _tenant.TenantId, ct);
        if (p == null) return Result<PaymentResponse>.Failure("PAYMENT_NOT_FOUND", "Không tìm thấy thanh toán");
        return Result<PaymentResponse>.Success(PaymentMapper.ToDto(p));
    }
}

public class ListPaymentsHandler : IRequestHandler<ListPaymentsQuery, Result<PagedResult<PaymentResponse>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ITenantProvider _tenant;

    public ListPaymentsHandler(IDapperConnectionFactory db, ITenantProvider tenant)
    {
        _db = db; _tenant = tenant;
    }

    public async Task<Result<PagedResult<PaymentResponse>>> Handle(ListPaymentsQuery query, CancellationToken ct)
    {
        using var conn = _db.CreateConnection();
        var where = "WHERE tenant_id = @tenantId";
        var p = new DynamicParameters();
        p.Add("tenantId", _tenant.TenantId);

        if (query.BillingId.HasValue) { where += " AND billing_id = @bid"; p.Add("bid", query.BillingId.ToString()); }
        if (!string.IsNullOrEmpty(query.Method)) { where += " AND method = @method"; p.Add("method", query.Method); }
        if (!string.IsNullOrEmpty(query.Status)) { where += " AND status = @status"; p.Add("status", query.Status); }
        if (query.FromDate.HasValue) { where += " AND DATE(created_at) >= @from"; p.Add("from", query.FromDate.Value.ToString("yyyy-MM-dd")); }
        if (query.ToDate.HasValue) { where += " AND DATE(created_at) <= @to"; p.Add("to", query.ToDate.Value.ToString("yyyy-MM-dd")); }

        var total = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM diab_his_bil_payments {where}", p);
        var offset = (query.Page - 1) * query.PageSize;
        p.Add("limit", query.PageSize); p.Add("offset", offset);

        var rows = await conn.QueryAsync<dynamic>(
            $"SELECT * FROM diab_his_bil_payments {where} ORDER BY created_at DESC LIMIT @limit OFFSET @offset", p);

        var items = rows.Select(r => new PaymentResponse(
            Guid.Parse((string)r.id), (int)r.tenant_id,
            Guid.Parse((string)r.billing_id), (decimal)r.amount,
            (string)r.method, (string?)r.reference, (string)r.status,
            (string?)r.provider, (string?)r.provider_txn_id,
            r.paid_at == null ? null : (DateTime?)r.paid_at,
            r.paid_by == null ? null : Guid.Parse((string)r.paid_by),
            r.cashier_shift_id == null ? null : Guid.Parse((string)r.cashier_shift_id),
            (string?)r.note, (decimal)r.refunded_amount, (DateTime)r.created_at)).ToList();

        return Result<PagedResult<PaymentResponse>>.Success(
            new PagedResult<PaymentResponse>(items, query.Page, query.PageSize, total));
    }
}

public class RefundPaymentHandler : IRequestHandler<RefundPaymentCommand, Result<PaymentResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;

    private readonly IDapperConnectionFactory _dapper;

    public RefundPaymentHandler(IApplicationDbContext db, ITenantProvider tenant, ICurrentUser user, IDapperConnectionFactory dapper)
    {
        _db = db; _tenant = tenant; _user = user; _dapper = dapper;
    }

    public async Task<Result<PaymentResponse>> Handle(RefundPaymentCommand cmd, CancellationToken ct)
    {
        var original = await _db.Payments
            .FirstOrDefaultAsync(p => p.Id == cmd.PaymentId && p.TenantId == _tenant.TenantId, ct);
        if (original == null) return Result<PaymentResponse>.Failure("PAYMENT_NOT_FOUND", "Không tìm thấy thanh toán");

        var refund = new Payment
        {
            TenantId = _tenant.TenantId,
            BillingId = original.BillingId,
            Amount = -cmd.Request.Amount,
            Method = original.Method,
            Status = PaymentStatus.Refunded,
            Note = cmd.Request.Reason,
            PaidAt = DateTime.UtcNow,
            PaidBy = _user.UserId,
            CreatedBy = _user.UserId
        };
        original.RefundedAmount += cmd.Request.Amount;
        original.Status = PaymentStatus.Refunded;

        _db.Payments.Add(refund);

        // Revert billing
        var billing = await _db.Billings.FirstOrDefaultAsync(b => b.Id == original.BillingId, ct);
        if (billing != null)
        {
            billing.PaidAmount -= cmd.Request.Amount;
            billing.Balance = billing.PatientPayable - billing.PaidAmount;
            billing.Status = billing.Balance <= 0 ? BillingStatus.Paid : BillingStatus.PartialPaid;
        }

        await _db.SaveChangesAsync(ct);
        // K-407: hoan het tien hoa don ban le -> cong lai dung lo da tru.
        if (billing != null)
            await RetailStockService.SyncAsync(_dapper, billing, null, _user.UserId?.ToString());
        return Result<PaymentResponse>.Success(PaymentMapper.ToDto(refund));
    }
}

public class VoidPaymentHandler : IRequestHandler<VoidPaymentCommand, Result<PaymentResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;

    public VoidPaymentHandler(IApplicationDbContext db, ITenantProvider tenant)
    {
        _db = db; _tenant = tenant;
    }

    public async Task<Result<PaymentResponse>> Handle(VoidPaymentCommand cmd, CancellationToken ct)
    {
        var p = await _db.Payments
            .FirstOrDefaultAsync(x => x.Id == cmd.PaymentId && x.TenantId == _tenant.TenantId, ct);
        if (p == null) return Result<PaymentResponse>.Failure("PAYMENT_NOT_FOUND", "Không tìm thấy thanh toán");

        p.Status = PaymentStatus.Void;
        p.Note = cmd.Request.Reason ?? p.Note;
        await _db.SaveChangesAsync(ct);
        return Result<PaymentResponse>.Success(PaymentMapper.ToDto(p));
    }
}

public class ListPaymentMethodsHandler : IRequestHandler<ListPaymentMethodsQuery, Result<List<PaymentMethodDto>>>
{
    public Task<Result<List<PaymentMethodDto>>> Handle(ListPaymentMethodsQuery query, CancellationToken ct)
    {
        var methods = new List<PaymentMethodDto>
        {
            new("CASH", true, null),
            new("BANK_TRANSFER", true, null),
            new("VISA", true, "VISA"),
            new("MASTER", true, "MASTER"),
            new("QR_VIETQR", true, "VIETQR"),
            new("QR_MOMO", true, "MOMO"),
            new("QR_VNPAY", true, "VNPAY"),
            new("OTHER", true, null)
        };
        return Task.FromResult(Result<List<PaymentMethodDto>>.Success(methods));
    }
}

public class GenerateQrHandler : IRequestHandler<GenerateQrCommand, Result<QrCodeResponseDto>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly IEnumerable<IPaymentGateway> _gateways;

    public GenerateQrHandler(IApplicationDbContext db, ITenantProvider tenant, IEnumerable<IPaymentGateway> gateways)
    {
        _db = db; _tenant = tenant; _gateways = gateways;
    }

    public async Task<Result<QrCodeResponseDto>> Handle(GenerateQrCommand cmd, CancellationToken ct)
    {
        var req = cmd.Request;
        var gateway = _gateways.FirstOrDefault(g => g.Provider.Equals(req.Provider, StringComparison.OrdinalIgnoreCase));
        if (gateway == null)
            return Result<QrCodeResponseDto>.Failure("QR_PROVIDER_NOT_SUPPORTED", "Provider không được hỗ trợ");

        var txnRef = $"PD{DateTime.Now:yyyyMMddHHmmss}{Guid.NewGuid().ToString("N")[..6].ToUpper()}";
        var qrResult = await gateway.GenerateQrAsync(new QrGenerateRequest(
            req.BillingId, req.Provider, req.Amount, txnRef, req.ExpiresInSeconds), ct);

        var qr = new QrCode
        {
            TenantId = _tenant.TenantId,
            BillingId = req.BillingId,
            Provider = req.Provider,
            QrPayload = qrResult.QrPayloadBase64,
            QrUrl = qrResult.QrUrl,
            Amount = req.Amount,
            TransactionRef = txnRef,
            ExpiresAt = DateTime.UtcNow.AddSeconds(req.ExpiresInSeconds),
            Status = "PENDING"
        };
        _db.QrCodes.Add(qr);
        await _db.SaveChangesAsync(ct);
        return Result<QrCodeResponseDto>.Success(PaymentMapper.ToQrDto(qr));
    }
}

public class GetQrStatusHandler : IRequestHandler<GetQrStatusQuery, Result<QrCodeResponseDto>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;

    public GetQrStatusHandler(IApplicationDbContext db, ITenantProvider tenant)
    {
        _db = db; _tenant = tenant;
    }

    public async Task<Result<QrCodeResponseDto>> Handle(GetQrStatusQuery query, CancellationToken ct)
    {
        var qr = await _db.QrCodes.FirstOrDefaultAsync(q => q.Id == query.QrId && q.TenantId == _tenant.TenantId, ct);
        if (qr == null) return Result<QrCodeResponseDto>.Failure("QR_NOT_FOUND", "Không tìm thấy QR");
        if (qr.Status == "PENDING" && qr.ExpiresAt < DateTime.UtcNow)
        {
            qr.Status = "EXPIRED";
            await _db.SaveChangesAsync(ct);
        }
        return Result<QrCodeResponseDto>.Success(PaymentMapper.ToQrDto(qr));
    }
}

public class ProcessQrWebhookHandler : IRequestHandler<ProcessQrWebhookCommand, Result>
{
    private readonly IApplicationDbContext _db;
    private readonly IEnumerable<IPaymentGateway> _gateways;

    private readonly IDapperConnectionFactory _dapper;

    public ProcessQrWebhookHandler(IApplicationDbContext db, IEnumerable<IPaymentGateway> gateways, IDapperConnectionFactory dapper)
    {
        _db = db; _gateways = gateways; _dapper = dapper;
    }

    public async Task<Result> Handle(ProcessQrWebhookCommand cmd, CancellationToken ct)
    {
        var gateway = _gateways.FirstOrDefault(g =>
            g.Provider.Equals(cmd.Provider, StringComparison.OrdinalIgnoreCase));
        if (gateway == null) return Result.Failure("PROVIDER_NOT_FOUND", "Không tìm thấy provider");

        // Parse provider_txn_id from payload (simplified)
        string? providerTxnId = null;
        string? txnRef = null;
        try
        {
            var doc = System.Text.Json.JsonDocument.Parse(cmd.Payload);
            providerTxnId = doc.RootElement.TryGetProperty("transId", out var tid) ? tid.GetString() :
                doc.RootElement.TryGetProperty("vnp_TransactionNo", out var vid) ? vid.GetString() : null;
            txnRef = doc.RootElement.TryGetProperty("orderInfo", out var oi) ? oi.GetString() :
                doc.RootElement.TryGetProperty("vnp_TxnRef", out var vr) ? vr.GetString() : null;
        }
        catch { return Result.Failure("WEBHOOK_PARSE_ERROR", "Không phân tích được payload"); }

        // Idempotency check
        var existing = await _db.Payments
            .AnyAsync(p => p.Provider == cmd.Provider && p.ProviderTxnId == providerTxnId, ct);
        if (existing) return Result.Success(); // Already processed

        // Find QR by txnRef
        if (txnRef != null)
        {
            var qr = await _db.QrCodes
                .FirstOrDefaultAsync(q => q.TransactionRef == txnRef && q.Status == "PENDING", ct);
            if (qr != null)
            {
                qr.Status = "PAID";
                qr.PaidAt = DateTime.UtcNow;

                // Create payment record
                var payment = new Payment
                {
                    TenantId = qr.TenantId,
                    BillingId = qr.BillingId,
                    Amount = qr.Amount,
                    Method = $"QR_{cmd.Provider.ToUpper()}",
                    Provider = cmd.Provider,
                    ProviderTxnId = providerTxnId,
                    Status = PaymentStatus.Completed,
                    PaidAt = DateTime.UtcNow
                };
                _db.Payments.Add(payment);

                var billing = await _db.Billings.FirstOrDefaultAsync(b => b.Id == qr.BillingId, ct);
                if (billing != null)
                {
                    billing.PaidAmount += qr.Amount;
                    billing.Balance = billing.PatientPayable - billing.PaidAmount;
                    billing.Status = billing.Balance <= 0 ? BillingStatus.Paid : BillingStatus.PartialPaid;
                }

                await _db.SaveChangesAsync(ct);
                // K-407: tien da ve qua QR (khong tu choi duoc) -> tru kho sau khi luu; thieu ton thi de
                // hoa don o trang thai da thu nhung chua tru kho (duoc si xu ly tay), khong lam hong webhook.
                if (billing != null)
                {
                    try { await RetailStockService.SyncAsync(_dapper, billing, null, null); }
                    catch (RetailStockError) { /* thieu ton: khong tru am */ }
                }
            }
        }
        return Result.Success();
    }
}

/// <summary>
/// FR-911 H-9: sinh QR VietQR DONG theo tong phai thu THAT SU cua hoa don (khong tin so tien tu
/// client). Tai khoan nhan tien doc tu cau hinh tenant (ISettingsProvider, key bil.qr_bank_bin /
/// bil.qr_bank_account_no / bil.qr_bank_account_name) - neu chua cau hinh, tra loi ro rang thay vi
/// dung tai khoan demo cung.
/// </summary>
public class GenerateDynamicBillingQrHandler : IRequestHandler<GenerateDynamicBillingQrCommand, Result<DynamicBillingQrResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ISettingsProvider _settings;
    private readonly IVietQrBuilder _qrBuilder;

    public GenerateDynamicBillingQrHandler(
        IApplicationDbContext db, ITenantProvider tenant, ISettingsProvider settings, IVietQrBuilder qrBuilder)
    {
        _db = db; _tenant = tenant; _settings = settings; _qrBuilder = qrBuilder;
    }

    public async Task<Result<DynamicBillingQrResponse>> Handle(GenerateDynamicBillingQrCommand cmd, CancellationToken ct)
    {
        var billing = await _db.Billings
            .FirstOrDefaultAsync(b => b.Id == cmd.BillingId && b.TenantId == _tenant.TenantId, ct);
        if (billing == null)
            return Result<DynamicBillingQrResponse>.Failure("BILLING_NOT_FOUND", "Không tìm thấy hoá đơn");
        if (billing.Status == BillingStatus.Void)
            return Result<DynamicBillingQrResponse>.Failure("BILLING_VOID", "Hoá đơn đã huỷ");

        var amount = billing.Balance > 0 ? billing.Balance : billing.PatientPayable - billing.PaidAmount;
        if (amount <= 0)
            return Result<DynamicBillingQrResponse>.Failure("BILLING_NO_AMOUNT_DUE", "Hoá đơn không còn số tiền phải thu");

        var bankBin = await _settings.GetRawAsync("bil.qr_bank_bin", ct);
        var accountNo = await _settings.GetRawAsync("bil.qr_bank_account_no", ct);
        var accountName = await _settings.GetRawAsync("bil.qr_bank_account_name", ct);
        if (string.IsNullOrWhiteSpace(bankBin) || string.IsNullOrWhiteSpace(accountNo))
            return Result<DynamicBillingQrResponse>.Failure(
                "BANK_ACCOUNT_NOT_CONFIGURED", "Chưa cấu hình tài khoản nhận thanh toán");

        var txnRef = $"PD{DateTime.Now:yyyyMMddHHmmss}{Guid.NewGuid().ToString("N")[..6].ToUpper()}";
        var addInfo = $"TT HOA DON {billing.BillNo ?? txnRef}";
        var qr = _qrBuilder.Build(amount, addInfo, bankBin, accountNo,
            string.IsNullOrWhiteSpace(accountName) ? "PHONG KHAM" : accountName);

        return Result<DynamicBillingQrResponse>.Success(new DynamicBillingQrResponse(
            billing.Id, amount, qr.QrPayloadString, qr.QrPayloadBase64, qr.QrUrl, txnRef));
    }
}

public class CardChargeHandler : IRequestHandler<CardChargeCommand, Result<PaymentResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly ICurrentUser _user;
    private readonly IEnumerable<IPaymentGateway> _gateways;
    private readonly ICashierShiftService _shiftSvc;
    private readonly IDapperConnectionFactory _dapper;
    private readonly IBranchProvider _branch;

    public CardChargeHandler(
        IApplicationDbContext db, ITenantProvider tenant, ICurrentUser user,
        IEnumerable<IPaymentGateway> gateways, ICashierShiftService shiftSvc,
        IDapperConnectionFactory dapper, IBranchProvider branch)
    {
        _db = db; _tenant = tenant; _user = user;
        _gateways = gateways; _shiftSvc = shiftSvc; _dapper = dapper; _branch = branch;
    }

    public async Task<Result<PaymentResponse>> Handle(CardChargeCommand cmd, CancellationToken ct)
    {
        var req = cmd.Request;
        var gateway = _gateways.FirstOrDefault(g =>
            g.Provider.Equals(req.Provider, StringComparison.OrdinalIgnoreCase));
        if (gateway == null)
            return Result<PaymentResponse>.Failure("GATEWAY_NOT_FOUND", "Không tìm thấy gateway");

        var billing = await _db.Billings
            .FirstOrDefaultAsync(b => b.Id == req.BillingId && b.TenantId == _tenant.TenantId, ct);
        if (billing == null)
            return Result<PaymentResponse>.Failure("BILLING_NOT_FOUND", "Không tìm thấy hoá đơn");

        // K-407: hoa don ban le se thu du -> tru kho TRUOC khi quet the (khong du ton thi khong quet the).
        var retailDeducted = false;
        if (RetailStockRules.IsRetail(billing.EncounterId, billing.BillNo)
            && billing.PatientPayable - (billing.PaidAmount + req.Amount) <= 0)
        {
            using var rc = (IDbConnection)_dapper.CreateConnection();
            var active = await RetailStockService.HasActiveDeductionAsync(rc, _tenant.TenantId, billing.Id);
            if (!active)
            {
                try
                {
                    await RetailStockService.DeductAsync(_dapper, _tenant.TenantId, billing.Id,
                        billing.BranchId ?? BranchSql.WriteBranch(_branch), _user.UserId?.ToString());
                    retailDeducted = true;
                }
                catch (RetailStockError ex)
                {
                    return Result<PaymentResponse>.Failure(ex.Code, ex.Message);
                }
            }
        }

        var chargeResult = await gateway.ChargeCardAsync(
            new CardChargeRequest(req.BillingId, req.Amount, req.CardToken, req.Provider, req.ThreeDsNonce), ct);
        if (!chargeResult.Success)
        {
            if (retailDeducted) await RetailStockService.RestoreAsync(_dapper, _tenant.TenantId, billing.Id);
            return Result<PaymentResponse>.Failure("PAYMENT_GATEWAY_ERROR",
                chargeResult.ErrorMessage ?? "Loi gateway");
        }

        Guid? shiftId = null;
        if (_user.UserId.HasValue)
        {
            var shift = await _shiftSvc.GetOpenShiftAsync(_user.UserId.Value, _tenant.TenantId, ct);
            shiftId = shift?.Id;
        }

        var payment = new Payment
        {
            TenantId = _tenant.TenantId,
            BillingId = req.BillingId,
            CashierShiftId = shiftId,
            Amount = req.Amount,
            Method = req.Provider == "MASTER" ? "MASTER" : "VISA",
            Provider = req.Provider,
            ProviderTxnId = chargeResult.ProviderTxnId,
            Status = PaymentStatus.Completed,
            PaidAt = DateTime.UtcNow,
            PaidBy = _user.UserId,
            CreatedBy = _user.UserId
        };
        _db.Payments.Add(payment);

        billing.PaidAmount += req.Amount;
        billing.Balance = billing.PatientPayable - billing.PaidAmount;
        billing.Status = billing.Balance <= 0 ? BillingStatus.Paid : BillingStatus.PartialPaid;
        await _db.SaveChangesAsync(ct);

        return Result<PaymentResponse>.Success(PaymentMapper.ToDto(payment));
    }
}
