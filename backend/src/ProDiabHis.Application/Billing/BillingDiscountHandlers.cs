using MediatR;
using Microsoft.EntityFrameworkCore;
using ProDiabHis.Application.Auth;
using ProDiabHis.Application.Common;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.Billing;

// HIS-014 (bo sung, Cam chot 21/11): thu ngan giam gia / mien phi theo TUNG DONG va theo NHOM danh
// muc (Kham, Dich vu, XN, CDHA, Thuoc) tren hoa don nhap. Moi dieu chinh nam o cap DONG (discount_percent
// / discount_amount -> line_total) nen tong hoa don, phieu in va bao cao doanh thu (SUM line_total) deu
// phan anh dung. Bat buoc ly do + ghi audit log.

public record AdjustBillingItemCommand(Guid BillingId, Guid ItemId, AdjustBillingItemRequest Request)
    : IRequest<Result<BillingResponse>>;

public record DiscountBillingGroupCommand(Guid BillingId, DiscountBillingGroupRequest Request)
    : IRequest<Result<BillingResponse>>;

public static class BillingDiscountLogic
{
    public static readonly string[] Groups = { "EXAM", "SERVICE", "LAB", "RAD", "DRUG" };

    /// <summary>Nhom danh muc cua dong: dong phi kham la EXAM, con lai theo item_type.</summary>
    public static string GroupOf(BillingItem i) => i.IsExamFee ? "EXAM" : (i.ItemType ?? "").ToUpperInvariant();

    public static decimal Gross(BillingItem i) => Math.Round(i.Quantity * i.UnitPrice, 2);

    public static decimal LineTotal(decimal quantity, decimal unitPrice, decimal discountPercent, decimal discountAmount)
    {
        var pct = Math.Clamp(discountPercent, 0, 100);
        var afterPct = quantity * unitPrice * (1 - pct / 100);
        return Math.Max(0, Math.Round(afterPct - Math.Max(0, discountAmount), 2));
    }

    public static void Recompute(BillingItem i) =>
        i.LineTotal = LineTotal(i.Quantity, i.UnitPrice, i.DiscountPercent, i.DiscountAmount);

    /// <summary>Chia so tien giam cua nhom cho tung dong theo ty le gia goc; dong cuoi nhan phan du.
    /// Khong dong nao bi giam qua gia goc cua no.</summary>
    public static decimal[] Distribute(IReadOnlyList<decimal> grosses, decimal amount)
    {
        var result = new decimal[grosses.Count];
        var total = grosses.Sum();
        if (total <= 0 || amount <= 0) return result;
        amount = Math.Min(amount, total);
        decimal used = 0;
        for (var k = 0; k < grosses.Count; k++)
        {
            var share = k == grosses.Count - 1
                ? amount - used
                : Math.Round(amount * grosses[k] / total, 0, MidpointRounding.AwayFromZero);
            share = Math.Clamp(share, 0, grosses[k]);
            result[k] = share;
            used += share;
        }
        return result;
    }
}

public class AdjustBillingItemHandler : IRequestHandler<AdjustBillingItemCommand, Result<BillingResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly IAuditService _audit;

    public AdjustBillingItemHandler(IApplicationDbContext db, ITenantProvider tenant, IAuditService audit)
    { _db = db; _tenant = tenant; _audit = audit; }

    public async Task<Result<BillingResponse>> Handle(AdjustBillingItemCommand cmd, CancellationToken ct)
    {
        var req = cmd.Request;
        if (string.IsNullOrWhiteSpace(req.Reason))
            return Result<BillingResponse>.Failure("DISCOUNT_REASON_REQUIRED", "Vui lòng nhập lý do giảm giá / miễn phí");

        var b = await _db.Billings.Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == cmd.BillingId && x.TenantId == _tenant.TenantId, ct);
        if (b == null) return Result<BillingResponse>.Failure("BILLING_NOT_FOUND", "Không tìm thấy hoá đơn");
        if (b.Status != BillingStatus.Draft)
            return Result<BillingResponse>.Failure("BILLING_ALREADY_FINALIZED", "Chỉ giảm giá / miễn phí khi hoá đơn còn nháp");

        var item = b.Items.FirstOrDefault(i => i.Id == cmd.ItemId);
        if (item == null) return Result<BillingResponse>.Failure("ITEM_NOT_FOUND", "Không tìm thấy dòng hoá đơn");

        var before = new { item.DiscountPercent, item.DiscountAmount, item.LineTotal, item.AdjustReason };
        var value = req.Value ?? 0;
        switch ((req.Mode ?? "").ToUpperInvariant())
        {
            case "PERCENT":
                if (value < 0 || value > 100)
                    return Result<BillingResponse>.Failure("DISCOUNT_INVALID", "Phần trăm giảm phải từ 0 đến 100");
                item.DiscountPercent = value;
                item.DiscountAmount = 0;
                break;
            case "AMOUNT":
                if (value < 0)
                    return Result<BillingResponse>.Failure("DISCOUNT_INVALID", "Số tiền giảm không hợp lệ");
                item.DiscountPercent = 0;
                item.DiscountAmount = Math.Min(value, BillingDiscountLogic.Gross(item));
                break;
            case "FREE":
                item.DiscountPercent = 100;
                item.DiscountAmount = 0;
                break;
            case "RESET":
                item.DiscountPercent = 0;
                item.DiscountAmount = 0;
                break;
            default:
                return Result<BillingResponse>.Failure("DISCOUNT_INVALID", "Kiểu giảm giá không hợp lệ (PERCENT/AMOUNT/FREE/RESET)");
        }

        BillingDiscountLogic.Recompute(item);
        item.AdjustReason = req.Reason.Trim();
        BillingMapper.Recalculate(b);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync("ADJUST_BILLING_ITEM", "Billing", b.Id.ToString(),
            new
            {
                billingId = b.Id, itemId = item.Id, item.Name, mode = req.Mode, value, reason = item.AdjustReason, before,
                after = new { item.DiscountPercent, item.DiscountAmount, item.LineTotal },
            }, ct);

        return Result<BillingResponse>.Success(BillingMapper.ToDto(b));
    }
}

public class DiscountBillingGroupHandler : IRequestHandler<DiscountBillingGroupCommand, Result<BillingResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenant;
    private readonly IAuditService _audit;

    public DiscountBillingGroupHandler(IApplicationDbContext db, ITenantProvider tenant, IAuditService audit)
    { _db = db; _tenant = tenant; _audit = audit; }

    public async Task<Result<BillingResponse>> Handle(DiscountBillingGroupCommand cmd, CancellationToken ct)
    {
        var req = cmd.Request;
        if (string.IsNullOrWhiteSpace(req.Reason))
            return Result<BillingResponse>.Failure("DISCOUNT_REASON_REQUIRED", "Vui lòng nhập lý do giảm giá");
        var group = (req.Group ?? "").ToUpperInvariant();
        if (!BillingDiscountLogic.Groups.Contains(group))
            return Result<BillingResponse>.Failure("DISCOUNT_INVALID", "Nhóm danh mục không hợp lệ");

        var b = await _db.Billings.Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == cmd.BillingId && x.TenantId == _tenant.TenantId, ct);
        if (b == null) return Result<BillingResponse>.Failure("BILLING_NOT_FOUND", "Không tìm thấy hoá đơn");
        if (b.Status != BillingStatus.Draft)
            return Result<BillingResponse>.Failure("BILLING_ALREADY_FINALIZED", "Chỉ giảm giá khi hoá đơn còn nháp");

        var lines = b.Items.Where(i => BillingDiscountLogic.GroupOf(i) == group).OrderBy(i => i.CreatedAt).ToList();
        if (lines.Count == 0)
            return Result<BillingResponse>.Failure("DISCOUNT_GROUP_EMPTY", "Hoá đơn không có dòng nào thuộc nhóm này");

        var before = lines.Select(i => new { i.Id, i.DiscountPercent, i.DiscountAmount, i.LineTotal }).ToList();
        var mode = (req.Mode ?? "").ToUpperInvariant();
        if (mode == "PERCENT")
        {
            if (req.Value < 0 || req.Value > 100)
                return Result<BillingResponse>.Failure("DISCOUNT_INVALID", "Phần trăm giảm phải từ 0 đến 100");
            foreach (var i in lines) { i.DiscountPercent = req.Value; i.DiscountAmount = 0; }
        }
        else if (mode == "AMOUNT")
        {
            if (req.Value < 0)
                return Result<BillingResponse>.Failure("DISCOUNT_INVALID", "Số tiền giảm không hợp lệ");
            var shares = BillingDiscountLogic.Distribute(lines.Select(BillingDiscountLogic.Gross).ToList(), req.Value);
            for (var k = 0; k < lines.Count; k++) { lines[k].DiscountPercent = 0; lines[k].DiscountAmount = shares[k]; }
        }
        else
        {
            return Result<BillingResponse>.Failure("DISCOUNT_INVALID", "Kiểu giảm giá không hợp lệ (PERCENT/AMOUNT)");
        }

        var reason = req.Reason.Trim();
        foreach (var i in lines)
        {
            BillingDiscountLogic.Recompute(i);
            i.AdjustReason = reason;
        }
        BillingMapper.Recalculate(b);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync("DISCOUNT_BILLING_GROUP", "Billing", b.Id.ToString(),
            new
            {
                billingId = b.Id, group, mode, value = req.Value, reason, before,
                after = lines.Select(i => new { i.Id, i.DiscountPercent, i.DiscountAmount, i.LineTotal }).ToList(),
            }, ct);

        return Result<BillingResponse>.Success(BillingMapper.ToDto(b));
    }
}
