namespace ProDiabHis.Application.Pharmacy.Kho;

/// <summary>Cot bang bao cao (key snake_case trung key trong Rows).</summary>
public record KhoColumn(string Key, string Label, bool Numeric = false);

/// <summary>Bang du lieu dung chung cho Bao cao kho, the Tong quan va file Excel/PDF.</summary>
public record KhoTable(
    string Title,
    string Subtitle,
    IReadOnlyList<KhoColumn> Columns,
    IReadOnlyList<Dictionary<string, object?>> Rows,
    Dictionary<string, object?>? Totals = null);

public record KhoStockRow(
    string StockId, string DrugId, string? DrugCode, string DrugName, string? GenericName, string? Strength,
    string ItemType, string? Unit, string? PackUnit, int PackFactor, string QtyPackText,
    decimal Quantity, decimal Reserved, int? WarehouseId, string? WarehouseCode, string? WarehouseName,
    string Lot, DateOnly? ExpiryDate, int DaysToExpiry, decimal MinStock, decimal DrugTotal,
    bool IsLow, bool IsNearExpiry, bool IsExpired, string Status, decimal UnitCost,
    decimal? InQty, decimal? OutQty);

public record KhoStockSummary(int LowStock, int NearExpiry, int Expired);

public record KhoStockPage(
    string WarehouseLabel, IReadOnlyList<KhoWarehouseDto> Warehouses, KhoStockSummary Summary,
    IReadOnlyList<string> Lots, IReadOnlyList<KhoStockRow> Items, int Total);

public record KhoDashboardCard(string Key, string Title, int? Count, string? Error, string Href, KhoTable? Table);

public record KhoDashboard(string WarehouseLabel, IReadOnlyList<KhoDashboardCard> Cards);

public record KhoExportFile(byte[] Content, string ContentType, string FileName);

/// <summary>Xuat bang bao cao kho ra Excel (ClosedXML) / PDF (QuestPDF) — implement o Infrastructure.</summary>
public interface IKhoReportExporter
{
    byte[] ToExcel(KhoTable table);
    byte[] ToPdf(KhoTable table, ProDiabHis.Application.Reports.LetterheadDto? letterhead = null);
}
