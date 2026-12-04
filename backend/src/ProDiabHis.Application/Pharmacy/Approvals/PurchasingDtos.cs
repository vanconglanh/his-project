namespace ProDiabHis.Application.Pharmacy.Approvals;

// ─── PO (K-202) ───────────────────────────────────────────────────────────────
public record PoLineRequest(string DrugId, decimal QuantityOrdered, decimal UnitPrice);

public record PoSaveRequest(
    string SupplierId,
    string? ContractNo,
    DateOnly? ExpectedDelivery,
    string? Note,
    IReadOnlyList<PoLineRequest> Items);

public record PoLineDto(
    string Id, string DrugId, string? DrugCode, string? DrugName, string? Unit,
    string? PackUnit, int PackFactor, decimal QuantityOrdered, decimal QuantityReceived,
    decimal UnitPrice, decimal Amount);

public record LinkedDocDto(string Id, string DocNo, string Status, DateTime? Date, decimal? Quantity);

public record PoDetailDto(
    string Id, string? OrderNo, string SupplierId, string? SupplierName, int WarehouseId, string? WarehouseCode,
    string Status, string? ContractNo, DateOnly? ExpectedDelivery, string? Note, decimal TotalAmount,
    string? MakerId, string? MakerName, DateTime CreatedAt, DateTime? SubmittedAt, string? ApprovedByName, DateTime? ApprovedAt,
    DateTime? SentAt, string? RejectReason, IReadOnlyList<PoLineDto> Items, IReadOnlyList<LinkedDocDto> Grns,
    IReadOnlyList<ApprovalLogDto> History, string? PendingApprovalId);

public record PoListItemDto(
    string Id, string? OrderNo, string? SupplierName, string? WarehouseCode, string Status,
    decimal TotalAmount, DateOnly? ExpectedDelivery, string? MakerName, DateTime CreatedAt);

// ─── GRN (K-203..K-206) ──────────────────────────────────────────────────────
public record GrnLineRequest(
    string DrugId,
    string? PoItemId,
    // PACK = theo quy cach (mac dinh); BASE = theo don vi dung.
    string? UnitKind,
    decimal Quantity,
    string? LotNo,
    DateOnly? ManufactureDate,
    DateOnly? ExpiryDate,
    decimal UnitPrice,
    decimal VatPercent,
    decimal? SalePrice,
    string? DiffReason,
    string? Note);

public record GrnSaveRequest(
    string? PurchaseOrderId,
    string? SupplierId,
    DateOnly? ReceivedDate,
    string? InvoiceNo,
    string? InvoiceSeries,
    DateOnly? InvoiceDate,
    string? ContractNo,
    string? OutsidePoReason,
    string? Note,
    IReadOnlyList<GrnLineRequest> Items);

public record GrnLineDto(
    string Id, int LineNo, string DrugId, string? DrugCode, string? DrugName, string? Unit, string? PackUnit,
    string UnitKind, int PackFactor, string? PoItemId, decimal? PoQuantity, decimal ReceivedBefore,
    decimal Quantity, decimal BaseQuantity, string? LotNo, DateOnly? ManufactureDate, DateOnly? ExpiryDate,
    decimal UnitPrice, decimal VatPercent, decimal Amount, decimal VatAmount, decimal TotalAmount,
    decimal? Difference, string? DiffReason, decimal? SalePrice, string? Note, string? LineError, string? LotWarning);

public record GrnDetailDto(
    string Id, string? GrnNo, string Status, int? WarehouseId, string? WarehouseCode,
    string? PurchaseOrderId, string? PoNo, string? SupplierId, string? SupplierName,
    DateOnly? ReceivedDate, string? InvoiceNo, string? InvoiceSeries, DateOnly? InvoiceDate, string? ContractNo,
    string? OutsidePoReason, string? Note, decimal Amount, decimal VatAmount, decimal TotalAmount,
    string? MakerId, string? MakerName, DateTime CreatedAt, DateTime? SubmittedAt, string? ApprovedByName, DateTime? ApprovedAt,
    DateTime? PrintedAt, string? RejectReason, IReadOnlyList<GrnLineDto> Items, IReadOnlyList<ApprovalLogDto> History,
    string? PendingApprovalId, bool CanSubmit);

public record GrnListItemDto(
    string Id, string? GrnNo, string Status, string? WarehouseCode, string? PoNo, string? SupplierName,
    DateOnly? ReceivedDate, string? InvoiceNo, decimal TotalAmount, int LineCount, string? MakerName, DateTime CreatedAt, bool OutsidePo);

public record LotSuggestionDto(string LotNo, DateOnly? ExpiryDate, decimal Quantity, string? WarehouseCode);

// ─── Engine (K-201, K-207) ───────────────────────────────────────────────────
public record ApprovalLogDto(string Action, string? ActorName, string? Reason, string? BeforeStatus, string? AfterStatus, DateTime CreatedAt);

public record ApprovalListItemDto(
    string Id, string DocType, string DocTypeLabel, string DocId, string? DocNo, string? WarehouseLabel,
    string? MakerName, string Status, DateTime SubmittedAt, string Waiting, bool IsOverdue, bool IsMine,
    bool CanApprove, bool CanOverride, string? DecidedByName, DateTime? DecidedAt, bool IsOverride, string? RejectReason);

public record ApprovalDetailDto(ApprovalListItemDto Request, IReadOnlyList<StockImpactLine> Impact, decimal ImpactTotal,
    IReadOnlyList<ApprovalLogDto> History);

public record ApprovalDecisionRequest(string? Reason, bool Confirmed = false);
