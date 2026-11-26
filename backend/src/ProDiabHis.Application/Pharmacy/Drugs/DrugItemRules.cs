using System.Data;
using Dapper;

namespace ProDiabHis.Application.Pharmacy.Drugs;

/// <summary>
/// Quy tac Danh muc hang hoa (module Kho theo Figma, K-102..K-105):
/// loai hang THUOC/TPCN/VATTU, ma tu sinh TH/TP/VT + so thu tu, quy cach dong goi va hai gia ban.
/// </summary>
public static class DrugItemRules
{
    public static readonly IReadOnlyDictionary<string, string> Prefixes = new Dictionary<string, string>
    {
        ["THUOC"] = "TH",
        ["TPCN"] = "TP",
        ["VATTU"] = "VT",
    };

    public static string NormalizeType(string? itemType)
    {
        var t = (itemType ?? "THUOC").Trim().ToUpperInvariant();
        return Prefixes.ContainsKey(t) ? t : "THUOC";
    }

    public static string FormatCode(string prefix, long no) => prefix + no.ToString(no < 1000 ? "D3" : "D");

    /// <summary>
    /// Cap ma ke tiep trong giao dich. Bo dem khoi tao tu so lon nhat cua ma dang co cung tien to,
    /// UPDATE khoa dong bo dem nen hai nguoi luu cung luc khong trung ma.
    /// </summary>
    public static async Task<string> NextCodeAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string itemType)
    {
        var prefix = Prefixes[NormalizeType(itemType)];
        var pattern = "^" + prefix + "[0-9]+$";
        await conn.ExecuteAsync(
            @"INSERT INTO diab_his_pha_item_code_counters (tenant_id, prefix, last_no)
              SELECT @tenantId, @prefix, COALESCE(MAX(CAST(SUBSTRING(code, 3) AS UNSIGNED)), 0)
              FROM diab_his_pha_drugs WHERE tenant_id = @tenantId AND code REGEXP @pattern
              ON DUPLICATE KEY UPDATE last_no = last_no",
            new { tenantId, prefix, pattern }, tx);

        long no;
        while (true)
        {
            await conn.ExecuteAsync(
                "UPDATE diab_his_pha_item_code_counters SET last_no = last_no + 1 WHERE tenant_id = @tenantId AND prefix = @prefix",
                new { tenantId, prefix }, tx);
            no = await conn.ExecuteScalarAsync<long>(
                "SELECT last_no FROM diab_his_pha_item_code_counters WHERE tenant_id = @tenantId AND prefix = @prefix",
                new { tenantId, prefix }, tx);
            var code = FormatCode(prefix, no);
            // Phong khi co ma cu nhap tay trung dinh dang (vd TH0016 vs TH016): bo qua so da dung.
            var used = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM diab_his_pha_drugs WHERE tenant_id = @tenantId AND code = @code",
                new { tenantId, code }, tx);
            if (used == 0) return code;
        }
    }

    public record PackResult(int Factor, decimal? UnitPrice, decimal? PackPrice, bool Overridden);

    /// <summary>
    /// K-105: nhap mot gia thi gia con lai tu tinh theo he so; gia quy cach gui len khac gia tinh
    /// (va co PackPriceOverridden) thi giu gia ghi de.
    /// </summary>
    public static PackResult ResolvePack(DrugMasterRequest r)
    {
        var factor = r.PackFactor is > 0 ? r.PackFactor.Value : 1;
        var unit = r.Price;
        var pack = r.PackPrice;
        var overridden = r.PackPriceOverridden == true;

        if (unit is null && pack is not null)
            unit = Math.Round(pack.Value / factor, 2);
        if (pack is null || !overridden)
            pack = unit is null ? pack : unit.Value * factor;
        return new PackResult(factor, unit, pack, overridden);
    }
}
