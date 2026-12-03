namespace ProDiabHis.Application.Pharmacy.Drugs;

public record DrugMasterRequest(
    string Code,
    string NameVi,
    string? NameEn,
    string? GenericName,
    string? AtcCode,
    string? Strength,
    string Unit,
    string? Form,
    string? Manufacturer,
    string? Country,
    decimal? Price,
    int? CategoryId,
    bool RequiresPrescription,
    bool IsPsychotropic,
    bool IsNarcotic,
    string? DtqgDrugCode,
    string Status,
    // Module Kho (migration 9267). Tham so tuy chon o cuoi; ma hang luon tu sinh TH/TP/VT khi tao.
    string? ItemType = null,
    string? PackUnit = null,
    int? PackFactor = null,
    string? PackDesc = null,
    decimal? PackPrice = null,
    bool? PackPriceOverridden = null,
    int? MinStock = null,
    bool? TrackLot = null,
    string? UsageKind = null,
    string? TpcnIngredients = null,
    string? TpcnAnnounceNo = null,
    string? StorageCondition = null,
    string? MandatoryWarning = null,
    bool? AllowRetail = null);

public record DrugMasterResponse(
    string Id,
    int TenantId,
    string Code,
    string NameVi,
    string? NameEn,
    string? GenericName,
    string? AtcCode,
    string? Strength,
    string Unit,
    string? Form,
    string? Manufacturer,
    string? Country,
    decimal? Price,
    int? CategoryId,
    bool RequiresPrescription,
    bool IsPsychotropic,
    bool IsNarcotic,
    string? DtqgDrugCode,
    string Status,
    int InteractionsCount,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    // Migration 9180 (tham so tuy chon o cuoi de khong pha cac call site positional hien co)
    string? Route = null,
    string? BhytCode = null,
    string? DrugCategory = null,
    // Migration 9267 (module Kho)
    string ItemType = "THUOC",
    string? PackUnit = null,
    int PackFactor = 1,
    string? PackDesc = null,
    decimal? PackPrice = null,
    bool PackPriceOverridden = false,
    int? MinStock = null,
    bool TrackLot = true,
    string UsageKind = "SALE",
    string? TpcnIngredients = null,
    string? TpcnAnnounceNo = null,
    string? StorageCondition = null,
    string? MandatoryWarning = null,
    bool AllowRetail = false,
    // K-401/K-402 (dot 6): ton con han cua kho chi nhanh dang kham + nhan (CO_TRONG_KHO/SAP_HET/HET_HANG/CHUA_RO)
    decimal? StockOnHand = null,
    string? StockLabel = null);

public record DrugCategory(string Id, string Code, string Name, string? ParentId);

public record DrugCategoryCreateRequest(string Code, string Name, string? ParentId);

public record DdiRule(
    string Id,
    string Drug1Id,
    string Drug1Name,
    string Drug2Id,
    string Drug2Name,
    string Severity,
    string Description,
    string EvidenceLevel);

public record DrugImportSummary(int TotalRows, int Inserted, int Updated, int Failed, IReadOnlyList<DrugImportRowError> Errors);
public record DrugImportRowError(int Row, string Message);

public record SyncCucQldRequest(string Mode, DateTime? Since);
public record SyncJobResponse(Guid JobId);
