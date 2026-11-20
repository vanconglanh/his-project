using System.Text.Json.Serialization;
using Dapper;
using MediatR;
using Microsoft.Extensions.Caching.Memory;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.Catalog;

// Danh muc don vi hanh chinh (tinh/thanh, quan/huyen, phuong/xa) theo ma GSO.
// Day la REFERENCE DATA dung chung toan he thong: KHONG co tenant_id, KHONG loc tenant.

/// <summary>1 don vi hanh chinh tra ve cho frontend (JSON: code, name, name_with_type).</summary>
public record AdministrativeUnitDto(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("name_with_type")] string NameWithType);

/// <summary>Phuong/xa loc theo tinh (bo qua cap huyen): kem ma + ten quan/huyen de phan biet ten trung.</summary>
public record WardInProvinceDto(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("name_with_type")] string NameWithType,
    [property: JsonPropertyName("district_code")] string DistrictCode,
    [property: JsonPropertyName("district_name")] string? DistrictName);

/// <summary>Doc danh muc hanh chinh qua Dapper, co cache (data tinh).</summary>
public interface IAdministrativeCatalog
{
    Task<IReadOnlyList<AdministrativeUnitDto>> GetProvincesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<AdministrativeUnitDto>> GetDistrictsAsync(string provinceCode, CancellationToken ct = default);
    Task<IReadOnlyList<AdministrativeUnitDto>> GetWardsAsync(string districtCode, CancellationToken ct = default);
    Task<IReadOnlyList<WardInProvinceDto>> GetWardsByProvinceAsync(string provinceCode, CancellationToken ct = default);

    Task<bool> ProvinceExistsAsync(string code, CancellationToken ct = default);
    Task<bool> DistrictExistsAsync(string code, CancellationToken ct = default);
    Task<bool> WardExistsAsync(string code, CancellationToken ct = default);
}

public class AdministrativeCatalog : IAdministrativeCatalog
{
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

    private readonly IDapperConnectionFactory _db;
    private readonly IMemoryCache _cache;

    public AdministrativeCatalog(IDapperConnectionFactory db, IMemoryCache cache)
    {
        _db = db;
        _cache = cache;
    }

    public Task<IReadOnlyList<AdministrativeUnitDto>> GetProvincesAsync(CancellationToken ct = default) =>
        ListAsync("catalog:provinces",
            "SELECT code AS Code, name AS Name, name_with_type AS NameWithType " +
            "FROM diab_his_cat_provinces ORDER BY name",
            null);

    public Task<IReadOnlyList<AdministrativeUnitDto>> GetDistrictsAsync(string provinceCode, CancellationToken ct = default) =>
        ListAsync($"catalog:districts:{provinceCode}",
            "SELECT code AS Code, name AS Name, name_with_type AS NameWithType " +
            "FROM diab_his_cat_districts WHERE province_code = @p ORDER BY name",
            provinceCode);

    public Task<IReadOnlyList<AdministrativeUnitDto>> GetWardsAsync(string districtCode, CancellationToken ct = default) =>
        ListAsync($"catalog:wards:{districtCode}",
            "SELECT code AS Code, name AS Name, name_with_type AS NameWithType " +
            "FROM diab_his_cat_wards WHERE district_code = @p ORDER BY name",
            districtCode);

    // HIS-018: loc phuong/xa truc tiep theo tinh (cot province_code da co san trong diab_his_cat_wards).
    public Task<IReadOnlyList<WardInProvinceDto>> GetWardsByProvinceAsync(string provinceCode, CancellationToken ct = default) =>
        ListAsync<WardInProvinceDto>($"catalog:wards-by-province:{provinceCode}",
            "SELECT w.code AS Code, w.name AS Name, w.name_with_type AS NameWithType, " +
            "w.district_code AS DistrictCode, d.name_with_type AS DistrictName " +
            "FROM diab_his_cat_wards w LEFT JOIN diab_his_cat_districts d ON d.code = w.district_code " +
            "WHERE w.province_code = @p ORDER BY w.name, d.name",
            provinceCode);

    public Task<bool> ProvinceExistsAsync(string code, CancellationToken ct = default) =>
        ExistsAsync("province", "diab_his_cat_provinces", code);

    public Task<bool> DistrictExistsAsync(string code, CancellationToken ct = default) =>
        ExistsAsync("district", "diab_his_cat_districts", code);

    public Task<bool> WardExistsAsync(string code, CancellationToken ct = default) =>
        ExistsAsync("ward", "diab_his_cat_wards", code);

    private Task<IReadOnlyList<AdministrativeUnitDto>> ListAsync(string key, string sql, string? param) =>
        ListAsync<AdministrativeUnitDto>(key, sql, param);

    private async Task<IReadOnlyList<T>> ListAsync<T>(string key, string sql, string? param)
    {
        if (_cache.TryGetValue(key, out IReadOnlyList<T>? cached) && cached != null)
            return cached;

        using var conn = _db.CreateConnection();
        var rows = await conn.QueryAsync<T>(sql, new { p = param });
        IReadOnlyList<T> list = rows.ToList().AsReadOnly();

        // Chi cache khi co du lieu, tranh "dong bang" ket qua rong (vd migration chua chay xong).
        if (list.Count > 0)
            _cache.Set(key, list, Ttl);
        return list;
    }

    // Ten bang lay tu hang so noi bo (khong phai input nguoi dung) nen noi chuoi an toan.
    private async Task<bool> ExistsAsync(string kind, string table, string code)
    {
        var key = $"catalog:exists:{kind}:{code}";
        if (_cache.TryGetValue(key, out bool cached))
            return cached;

        using var conn = _db.CreateConnection();
        var n = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM {table} WHERE code = @code", new { code });
        var exists = n > 0;

        // Chi cache ket qua DUONG; ket qua am khong cache de khong chan oan khi data bo sung sau.
        if (exists)
            _cache.Set(key, true, Ttl);
        return exists;
    }
}

// ── Queries ──
public record GetProvincesQuery() : IRequest<Result<IReadOnlyList<AdministrativeUnitDto>>>;
public record GetDistrictsQuery(string ProvinceCode) : IRequest<Result<IReadOnlyList<AdministrativeUnitDto>>>;
public record GetWardsQuery(string DistrictCode) : IRequest<Result<IReadOnlyList<AdministrativeUnitDto>>>;
public record GetWardsByProvinceQuery(string ProvinceCode) : IRequest<Result<IReadOnlyList<WardInProvinceDto>>>;

public class GetWardsByProvinceQueryHandler : IRequestHandler<GetWardsByProvinceQuery, Result<IReadOnlyList<WardInProvinceDto>>>
{
    private readonly IAdministrativeCatalog _catalog;
    public GetWardsByProvinceQueryHandler(IAdministrativeCatalog catalog) => _catalog = catalog;

    public async Task<Result<IReadOnlyList<WardInProvinceDto>>> Handle(GetWardsByProvinceQuery q, CancellationToken ct) =>
        Result<IReadOnlyList<WardInProvinceDto>>.Success(await _catalog.GetWardsByProvinceAsync(q.ProvinceCode, ct));
}

public class GetProvincesQueryHandler : IRequestHandler<GetProvincesQuery, Result<IReadOnlyList<AdministrativeUnitDto>>>
{
    private readonly IAdministrativeCatalog _catalog;
    public GetProvincesQueryHandler(IAdministrativeCatalog catalog) => _catalog = catalog;

    public async Task<Result<IReadOnlyList<AdministrativeUnitDto>>> Handle(GetProvincesQuery q, CancellationToken ct) =>
        Result<IReadOnlyList<AdministrativeUnitDto>>.Success(await _catalog.GetProvincesAsync(ct));
}

public class GetDistrictsQueryHandler : IRequestHandler<GetDistrictsQuery, Result<IReadOnlyList<AdministrativeUnitDto>>>
{
    private readonly IAdministrativeCatalog _catalog;
    public GetDistrictsQueryHandler(IAdministrativeCatalog catalog) => _catalog = catalog;

    public async Task<Result<IReadOnlyList<AdministrativeUnitDto>>> Handle(GetDistrictsQuery q, CancellationToken ct) =>
        Result<IReadOnlyList<AdministrativeUnitDto>>.Success(await _catalog.GetDistrictsAsync(q.ProvinceCode, ct));
}

public class GetWardsQueryHandler : IRequestHandler<GetWardsQuery, Result<IReadOnlyList<AdministrativeUnitDto>>>
{
    private readonly IAdministrativeCatalog _catalog;
    public GetWardsQueryHandler(IAdministrativeCatalog catalog) => _catalog = catalog;

    public async Task<Result<IReadOnlyList<AdministrativeUnitDto>>> Handle(GetWardsQuery q, CancellationToken ct) =>
        Result<IReadOnlyList<AdministrativeUnitDto>>.Success(await _catalog.GetWardsAsync(q.DistrictCode, ct));
}
