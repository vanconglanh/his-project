using ProDiabHis.Domain.Common;

namespace ProDiabHis.Domain.Entities;

/// <summary>Dich vu CLS chi dinh truoc cho lan sau. Map bang diab_his_enc_planned_services</summary>
public class PlannedService : BaseEntity, ITenantScoped
{
    public int TenantId { get; set; }
    public Guid EncounterId { get; set; }
    public Guid PatientId { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Quantity { get; set; } = 1;
    public string? Note { get; set; }
    public bool IsFree { get; set; }
    public string Mode { get; set; } = PlannedServiceMode.FollowUp;
    public DateOnly? PlannedDate { get; set; }
    public string Status { get; set; } = PlannedServiceStatus.Planned;
    public Guid? ConvertedEncounterId { get; set; }
    public Guid? ConvertedOrderId { get; set; }
    public Guid? ConvertedBillingId { get; set; }
}

public static class PlannedServiceMode
{
    /// <summary>Thuc hien o luot tai kham, ngay theo lich tai kham</summary>
    public const string FollowUp = "FOLLOW_UP";
    /// <summary>Ngay rieng, vao luot khong kham</summary>
    public const string Date = "DATE";
}

public static class PlannedServiceStatus
{
    public const string Planned   = "PLANNED";
    public const string Cancelled = "CANCELLED";
    public const string Converted = "CONVERTED";
}
