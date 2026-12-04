namespace ProDiabHis.Application.Pharmacy.Warehouse;

/// <summary>Dong kho toi thieu de ap quy tac phap nhan (class co setter cho Dapper).</summary>
public class WarehouseLegalRow
{
    public int Id { get; set; }
    public bool IsCentral { get; set; }
    public int? BranchId { get; set; }
    public int? LegalEntityId { get; set; }
}

/// <summary>
/// Quy tac kho theo phap nhan (9301): moi phap nhan toi da 1 kho tong; kho chi nhanh thuoc phap nhan cua chi nhanh.
/// Kho cu chua gan phap nhan (legal_entity_id NULL) duoc coi thuoc phap nhan chinh.
/// </summary>
public static class WarehouseLegalRules
{
    public static int? Effective(int? legalEntityId, int? primaryId) => legalEntityId ?? primaryId;

    /// <summary>True neu phap nhan da co kho tong khac (bo qua chinh kho dang sua).</summary>
    public static bool CentralExists(IEnumerable<WarehouseLegalRow> existing, int? selfId, int? legalEntityId, int? primaryId)
    {
        var target = Effective(legalEntityId, primaryId);
        return existing.Any(w => w.IsCentral && w.Id != selfId && Effective(w.LegalEntityId, primaryId) == target);
    }

    /// <summary>Kho thay duoc tu chi nhanh: kho cua chi nhanh + kho tong cung phap nhan voi chi nhanh.</summary>
    public static bool VisibleFromBranch(WarehouseLegalRow w, int branchId, int? branchLegalEntityId, int? primaryId)
    {
        if (!w.IsCentral) return w.BranchId == branchId || w.BranchId is null;
        var branchLe = Effective(branchLegalEntityId, primaryId);
        return branchLe is null || Effective(w.LegalEntityId, primaryId) == branchLe;
    }
}
