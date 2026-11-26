using ProDiabHis.Domain.Common;

namespace ProDiabHis.Domain.Entities.Pharmacy;

/// <summary>Chi tiet tung thuoc trong don thuoc. Map bang diab_his_pha_prescription_items</summary>
public class PrescriptionItem : BaseEntity, ITenantScoped
{
    public int TenantId { get; set; }
    public Guid PrescriptionId { get; set; }
    /// <summary>NULL = thuoc ngoai danh muc.</summary>
    public Guid? DrugId { get; set; }
    public string DrugName { get; set; } = string.Empty;
    public string? DrugStrength { get; set; }
    public int Quantity { get; set; }
    public string Unit { get; set; } = string.Empty;
    public string Dosage { get; set; } = string.Empty;
    public string? Frequency { get; set; }
    public int? DurationDays { get; set; }
    public string? Route { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
    public bool BhytApplicable { get; set; }
    public string? Note { get; set; }

    // BM-32: lieu dung theo tung buoi trong ngay (migration 9212)
    public decimal? MorningDose { get; set; }
    public decimal? NoonDose { get; set; }
    public decimal? AfternoonDose { get; set; }
    public decimal? EveningDose { get; set; }
    public string? CachDung { get; set; }

    public Prescription? Prescription { get; set; }
}
