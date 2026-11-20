using ProDiabHis.Domain.Common;

namespace ProDiabHis.Domain.Entities;

/// <summary>Hoa don. Map bang diab_his_bil_billing</summary>
public class Billing : BaseEntity, IBranchScoped
{
    public int TenantId { get; set; }
    public int? BranchId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? EncounterId { get; set; }
    public string? BillNo { get; set; }
    public string Payer { get; set; } = "SELF";
    public decimal Subtotal { get; set; }
    public decimal VatTotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal BhytAmount { get; set; }
    public decimal PatientPayable { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal Balance { get; set; }
    public string Status { get; set; } = BillingStatus.Draft;
    public string? RightRoute { get; set; }
    public DateOnly? PaymentDueDate { get; set; }
    public string? Note { get; set; }
    public string? VoidReason { get; set; }
    public DateTime? FinalizedAt { get; set; }
    public ICollection<BillingItem> Items { get; set; } = new List<BillingItem>();
}

public static class BillingStatus
{
    public const string Draft = "DRAFT";
    public const string Finalized = "FINALIZED";
    public const string PartialPaid = "PARTIAL_PAID";
    public const string Paid = "PAID";
    public const string Void = "VOID";
}

/// <summary>Dong trong hoa don. Map bang diab_his_bil_billing_items</summary>
public class BillingItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BillingId { get; set; }
    public int TenantId { get; set; }
    public string ItemType { get; set; } = string.Empty;
    public Guid? RefId { get; set; }
    public string? Code { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public int VatRate { get; set; }
    public decimal DiscountPercent { get; set; }

    /// <summary>Giam gia theo SO TIEN tren dong (thu ngan, migration 9254). line_total da tru khoan nay.</summary>
    public decimal DiscountAmount { get; set; }
    public decimal LineTotal { get; set; }
    public bool BhytApplicable { get; set; }
    public decimal BhytAmount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>D11 (docs/erd/goi-dich-vu-dinh-muc.md) - dong nay duoc goi dinh muc tra truoc chi tra.
    /// Map cot covered_by_subscription_id (migration 9093).</summary>
    public Guid? CoveredBySubscriptionId { get; set; }

    /// <summary>Truy vet ve dong pkg_usage_logs da tru dinh muc tuong ung. Map cot covered_by_usage_log_id.</summary>
    public Guid? CoveredByUsageLogId { get; set; }

    /// <summary>Snapshot BR-73: gia goc dich vu (TRUOC khi ap override) tai thoi diem lap hoa don.
    /// Map cot base_unit_price (migration 9152). Null neu dong khong qua resolver gia (vd LAB/RAD/DRUG cu).</summary>
    public decimal? BaseUnitPrice { get; set; }

    /// <summary>Nguon gia da ap: TENANT|GROUP|BRANCH - xem <see cref="PriceSource"/>. Map cot price_source.</summary>
    public string? PriceSource { get; set; }

    /// <summary>FK diab_his_bil_service_branch_prices.id neu unit_price lay tu override. Map cot price_override_id.</summary>
    public Guid? PriceOverrideId { get; set; }

    /// <summary>Dong phi kham (migration 9246) — luon hien thi, cam xoa; thu ngan chi dieu chinh tien.</summary>
    public bool IsExamFee { get; set; }

    /// <summary>Ly do thu ngan dieu chinh dong phi kham (map cot adjust_reason, migration 9246).</summary>
    public string? AdjustReason { get; set; }

    public Billing? Billing { get; set; }
}
