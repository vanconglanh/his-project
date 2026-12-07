namespace ProDiabHis.Application.BranchAdmin;

// DTO cho cac man quan tri phan cap phap nhan / chi nhanh (Figma 657-2: 01.1 -> 01.10).
// JSON ra ngoai la snake_case (JsonNamingPolicy.SnakeCaseLower) — FE doc theo ten snake_case.
// Dung class + setter (khong dung positional record) de Dapper map duoc.

// ─── 01.1 Tong quan phap nhan ─────────────────────────────────────────────────

public class OverviewBranchCardDto
{
    public int BranchId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? WarehouseCode { get; set; }
    public string Status { get; set; } = "";
    public int OpenShifts { get; set; }
    public int EncountersToday { get; set; }
    /// <summary>null khi nguoi xem khong co quyen dashboard.finance (review r1 M3).</summary>
    public decimal? RevenueToday { get; set; }
    public int LowStock { get; set; }
    public int ExpiringSoon { get; set; }
    /// <summary>null khi nguoi xem khong co quyen dashboard.finance (review r1 M3).</summary>
    public decimal? OverdueDebt { get; set; }
    /// <summary>So phieu chuyen kho cho duyet lien quan chi nhanh (Figma 657-4: dong "Phieu cho duyet" trong the).</summary>
    public int PendingCount { get; set; }
}

public class OverviewPendingDto
{
    /// <summary>Loai chung tu (TRANSFER/PO/GRN/ADJUSTMENT/...) — FE dung dung link "Mo phieu".</summary>
    public string DocType { get; set; } = "";
    public string? DocId { get; set; }
    public string Kind { get; set; } = "";
    public string DocNo { get; set; } = "";
    public string BranchLabel { get; set; } = "";
    public string? MakerName { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public double WaitingHours { get; set; }
    public bool OverOneDay { get; set; }
}

public class LegalEntityOverviewDto
{
    public string LegalEntityName { get; set; } = "";
    public int BranchCount { get; set; }
    public int EncountersToday { get; set; }
    /// <summary>null khi nguoi xem khong co quyen dashboard.finance (review r1 M3).</summary>
    public decimal? RevenueToday { get; set; }
    public int PendingCount { get; set; }
    public int PendingOverOneDay { get; set; }
    /// <summary>null khi nguoi xem khong co quyen dashboard.finance (review r1 M3).</summary>
    public decimal? OverdueDebt { get; set; }
    public List<OverviewBranchCardDto> Branches { get; set; } = new();
    /// <summary>Toi da 4 phieu cho duyet moi nhat/lau nhat; PendingCount la tong so.</summary>
    public List<OverviewPendingDto> Pending { get; set; } = new();
}

// ─── 01.2 Vong doi chi nhanh ──────────────────────────────────────────────────

public class LifecycleItemDto
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public bool Passed { get; set; }
    public int Count { get; set; }
    public string Detail { get; set; } = "";
}

public class BranchLifecycleCheckDto
{
    public int BranchId { get; set; }
    public string BranchCode { get; set; } = "";
    /// <summary>close | suspend | reopen</summary>
    public string Action { get; set; } = "";
    public string CurrentStatus { get; set; } = "";
    public bool CanProceed { get; set; }
    public string Title { get; set; } = "";
    public List<LifecycleItemDto> Items { get; set; } = new();
}

/// <summary>So lieu dem san de danh gia dieu kien dong / tam ngung / mo lai (logic thuan, de UT).</summary>
public class BranchLifecycleCounts
{
    public int OpenShifts { get; set; }
    public int StockLines { get; set; }
    public int TransfersInTransit { get; set; }
    public int DraftInvoices { get; set; }
    public int UnsettledDebts { get; set; }
    public int FutureAppointments { get; set; }
    public bool WarehouseActive { get; set; }
    public string? WarehouseCode { get; set; }
    public int StaffCount { get; set; }
}

// ─── 01.7 Dieu kien chuyen sang Dang hoat dong ────────────────────────────────

public class ActivationConditionsDto
{
    public int BranchId { get; set; }
    public bool AllPassed { get; set; }
    public List<LifecycleItemDto> Items { get; set; } = new();
}

public class ActivationCounts
{
    public bool HasWarehouse { get; set; }
    public string? WarehouseCode { get; set; }
    public bool HasCatalogConfig { get; set; }
    public string? CatalogSource { get; set; }
    public int StaffCount { get; set; }
}

// ─── 01.3 Nhan su va phan quyen ───────────────────────────────────────────────

public class StaffMatrixBranchDto
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

public class StaffMatrixUserDto
{
    public string UserId { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
}

public class StaffAssignmentDto
{
    public string Id { get; set; } = "";
    public string UserId { get; set; } = "";
    /// <summary>null = vai tro cap toan phap nhan</summary>
    public int? BranchId { get; set; }
    public string RoleId { get; set; } = "";
    public string RoleCode { get; set; } = "";
    public string RoleName { get; set; } = "";
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public bool IsActive { get; set; }
}

public class AssignableRoleDto
{
    public string Id { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>true = chi gan duoc o cot "Toan phap nhan"</summary>
    public bool LegalEntityLevel { get; set; }
}

public class AdminChangeLogDto
{
    public string Id { get; set; } = "";
    public DateTime ChangedAt { get; set; }
    public string? ActorName { get; set; }
    public string ChangeType { get; set; } = "";
    public string? ObjectLabel { get; set; }
    public int? BranchId { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
}

public class StaffMatrixDto
{
    public List<StaffMatrixBranchDto> Branches { get; set; } = new();
    public List<StaffMatrixUserDto> Users { get; set; } = new();
    public List<StaffAssignmentDto> Assignments { get; set; } = new();
    public List<AssignableRoleDto> Roles { get; set; } = new();
    public List<AdminChangeLogDto> RecentChanges { get; set; } = new();
}

public record CreateStaffAssignmentRequest(string UserId, int? BranchId, string RoleId, DateTime? StartDate, DateTime? EndDate);

/// <summary>Gan 1 nguoi dung + 1 vai tro vao nhieu chi nhanh cung luc (chi vai tro cap chi nhanh).</summary>
public record CreateStaffAssignmentsBulkRequest(string UserId, List<int>? BranchIds, string RoleId, DateTime? StartDate, DateTime? EndDate);

/// <summary>Man "Nhan su chi nhanh" (chi xem): moi nguoi 1 dong kem cac vai tro tai chi nhanh.</summary>
public class BranchStaffRowDto
{
    public string UserId { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Email { get; set; }
    public string Roles { get; set; } = "";
    public string Status { get; set; } = "";
}

// ─── 01.4 Cau hinh phap nhan ──────────────────────────────────────────────────

public class LegalEntityConfigDto
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? PrintName { get; set; }
    public string? TaxCode { get; set; }
    public string? LicenseNo { get; set; }
    public string? DtqgLinkCode { get; set; }
    public string? CentralWarehouseCode { get; set; }
    public int DefaultDebtDays { get; set; }
    public decimal DefaultPettyCash { get; set; }
    public List<BranchOverrideDto> Branches { get; set; } = new();
}

public class BranchOverrideDto
{
    public int BranchId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int? DebtDays { get; set; }
    public decimal? PettyCashLimit { get; set; }
    public string? InvoicePrefix { get; set; }
}

public record SaveLegalEntityConfigRequest(
    string? PrintName, string? TaxCode, string? LicenseNo, string? DtqgLinkCode,
    int? DefaultDebtDays, decimal? DefaultPettyCash)
{
    /// <summary>Truong la (sai ten, vd camelCase) — co thi tu choi 422 thay vi bo qua va xoa trang cau hinh.</summary>
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? UnknownFields { get; init; }
}

public record SaveBranchOverrideRequest(int? DebtDays, decimal? PettyCashLimit, string? InvoicePrefix)
{
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? UnknownFields { get; init; }
}

// ─── 01.5 Danh muc va gia chi nhanh ───────────────────────────────────────────

public class BranchCatalogRowDto
{
    public string DrugId { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Strength { get; set; }
    public string? Unit { get; set; }
    public string? PackUnit { get; set; }
    public string? PackDesc { get; set; }
    public decimal StandardPrice { get; set; }
    public decimal? BranchPrice { get; set; }
    public decimal? StandardPackPrice { get; set; }
    public decimal? BranchPackPrice { get; set; }
    public bool SoldAtBranch { get; set; }
    /// <summary>STANDARD (gia chuan) | OVERRIDE (gia rieng) | HIDDEN (khong ban)</summary>
    public string Status { get; set; } = "STANDARD";
}

public class BranchCatalogDto
{
    public int BranchId { get; set; }
    public string? CatalogSource { get; set; }
    public List<BranchCatalogRowDto> Rows { get; set; } = new();
}

public record CopyCatalogRequest(int TargetBranchId, int? SourceBranchId, bool IncludeOverrides);

/// <summary>Mot dong sua trong bang danh muc chi nhanh (Figma 660-216). BranchPrice null + Sold = true => ve gia chuan.</summary>
public record SaveCatalogItem(string DrugId, decimal? BranchPrice, bool Sold);

/// <summary>Luu cac dong da sua trong bang "Danh muc va gia chi nhanh" (nut Luu).</summary>
public record SaveBranchCatalogRequest(int BranchId, List<SaveCatalogItem> Items);

// ─── 01.9 Nhat ky ─────────────────────────────────────────────────────────────

public class PatientAccessLogDto
{
    public string Id { get; set; } = "";
    public DateTime AccessedAt { get; set; }
    public string? ViewerName { get; set; }
    public int? ViewerBranchId { get; set; }
    public string Action { get; set; } = "";
    public string? PatientLabel { get; set; }
    public int? TargetBranchId { get; set; }
    public string? ScopeNote { get; set; }
}
