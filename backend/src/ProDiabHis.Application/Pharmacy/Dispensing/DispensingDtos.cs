namespace ProDiabHis.Application.Pharmacy.Dispensing;

public record DispenseQueueItem(
    string PrescriptionId,
    string? PrescriptionCode,
    string? PatientId,
    string? PatientName,
    string? DoctorName,
    DateTime? SignedAt,
    int ItemsCount,
    decimal TotalAmount,
    bool IsBhyt,
    /// <summary>BM-82: Mã bệnh nhân (BN00001) — hiển thị trên thẻ hàng chờ phát thuốc.</summary>
    string? PatientCode = null,
    /// <summary>Trang thai don (DRAFT/SIGNED/SUBMITTED_DTQG).</summary>
    string? Status = null,
    /// <summary>HIS-049: SAN_SANG (phat duoc) | CHO_KY (bac si chua ky so, hien de duoc si biet ly do).</summary>
    string QueueState = DispenseQueueStates.Ready,
    DateTime? CreatedAt = null,
    /// <summary>K-403: THUOC | TPCN — toa TPCN dung chung hang cho phat.</summary>
    string RxKind = "THUOC",
    /// <summary>So dong Khong thu (khong phat).</summary>
    int NoChargeCount = 0);

public static class DispenseQueueStates
{
    public const string Ready = "SAN_SANG";
    public const string WaitingSign = "CHO_KY";
    /// <summary>Tat ca dong deu Khong thu (Het hang/Ngoai kho/thu ngan bo) -> van hien, khong co gi de phat.</summary>
    public const string NothingToDispense = "KHONG_CAN_PHAT";
    public static string From(string? status, int chargedItems) =>
        status == "DRAFT" ? WaitingSign : chargedItems <= 0 ? NothingToDispense : Ready;
}

// K-406: lua chon lo theo tung dong don
public record DispenseBatchOptionsResponse(string PrescriptionId, string Status, IReadOnlyList<DispenseLineOptions> Lines);

public record DispenseLineOptions(
    string PrescriptionItemId,
    string? DrugId,
    string DrugName,
    string? Unit,
    decimal Quantity,
    /// <summary>CHARGE | NO_CHARGE (dong Khong thu: khong phat).</summary>
    string ChargeStatus,
    /// <summary>Thuoc go tay ngoai danh muc: khong co kho.</summary>
    bool OffCatalog,
    IReadOnlyList<LotView> Lots,
    IReadOnlyList<LotPick> SuggestedPicks,
    decimal Shortage);

public record DispenseRequest(
    string WarehouseId,
    string? Note,
    IReadOnlyList<DispenseItemRequest> Items);

public record DispenseItemRequest(
    string PrescriptionItemId,
    IReadOnlyList<BatchPickRequest> BatchPicks);

public record BatchPickRequest(string BatchNo, decimal Quantity);

public record DispenseRecordResponse(
    string Id,
    int TenantId,
    string PrescriptionId,
    string WarehouseId,
    DateTime DispensedAt,
    string? DispensedBy,
    string? DispensedByName,
    string Status,
    string? Note,
    IReadOnlyList<DispenseItemResponse> Items,
    decimal TotalAmount);

public record DispenseItemResponse(
    string Id,
    string PrescriptionItemId,
    string DrugId,
    string? DrugName,
    string BatchNo,
    DateOnly ExpiryDate,
    decimal Quantity,
    decimal UnitCost,
    decimal LineAmount);

public record RejectDispenseRequest(string Reason);
public record ReturnDispenseRequest(string Reason, IReadOnlyList<ReturnItemRequest> Items);
public record ReturnItemRequest(string DispenseItemId, decimal Quantity);
