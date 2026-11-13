using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.Billing;

/// <summary>
/// Quy tac nghiep vu PHI KHAM (dong thuan, de unit test).
/// Moi luot kham luon co 1 dong phi kham tren hoa don:
///   - item_type = "SERVICE", is_exam_fee = true, ref_id = dich vu kham (KBTH/KBCG...)
///   - LUON hien thi ke ca gia 0 (vd khach co goi dich vu).
///   - Neu luot kham thuoc goi dinh muc (covered_by_subscription_id) -> gia tri phai tra = 0,
///     danh dau "Trong goi" (discount_percent=100, covered_by_subscription_id set).
///   - Voucher pham vi EXAM ap duoc vi la dong SERVICE co category dich vu = EXAM.
/// </summary>
public static class ExamFeeLogic
{
    /// <summary>Thong tin dau vao de dung dong phi kham (da resolve dich vu + gia o tang DB).</summary>
    public record ExamFeeInput(
        int TenantId,
        Guid ServiceId,
        string Code,
        string Name,
        int VatRate,
        decimal UnitPrice,
        string? PriceSource,
        Guid? PriceOverrideId,
        Guid? CoveredBySubscriptionId);

    /// <summary>Dung 1 dong phi kham moi tu input. Neu luot thuoc goi (covered) -> line_total=0, "Trong goi".</summary>
    public static BillingItem BuildItem(ExamFeeInput input)
    {
        var covered = input.CoveredBySubscriptionId.HasValue;
        return new BillingItem
        {
            TenantId = input.TenantId,
            ItemType = "SERVICE",
            IsExamFee = true,
            RefId = input.ServiceId,
            Code = input.Code,
            Name = input.Name,
            Quantity = 1,
            UnitPrice = input.UnitPrice,
            VatRate = input.VatRate,
            DiscountPercent = covered ? 100m : 0m,
            LineTotal = covered ? 0m : LineTotal(input.UnitPrice, covered ? 100m : 0m),
            BhytApplicable = false,
            BaseUnitPrice = input.UnitPrice,
            PriceSource = input.PriceSource,
            PriceOverrideId = input.PriceOverrideId,
            CoveredBySubscriptionId = input.CoveredBySubscriptionId
        };
    }

    /// <summary>Thanh tien 1 dong phi kham sau khi thu ngan dieu chinh (don gia + giam gia %).
    /// Cho phep don gia 0 (khach co goi / mien phi). Lam tron 2 chu so.</summary>
    public static decimal LineTotal(decimal unitPrice, decimal discountPercent)
    {
        if (unitPrice < 0) unitPrice = 0;
        if (discountPercent < 0) discountPercent = 0;
        if (discountPercent > 100) discountPercent = 100;
        return Math.Round(unitPrice * (1 - discountPercent / 100m), 2, MidpointRounding.AwayFromZero);
    }
}
