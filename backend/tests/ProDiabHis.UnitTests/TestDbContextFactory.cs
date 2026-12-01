using Microsoft.EntityFrameworkCore;
using ProDiabHis.Application.Common;
using ProDiabHis.Infrastructure.Persistence;

namespace ProDiabHis.UnitTests;

/// <summary>Factory tao AppDbContext InMemory cho unit test</summary>
public static class TestDbContextFactory
{
    public static AppDbContext Create(string? dbName = null, int tenantId = 1, int branchId = 0)
    {
        var tenantProvider = new FakeTenantProvider(tenantId);
        var branchProvider = new FakeBranchProvider();
        if (branchId > 0) branchProvider.SetContext(branchId, false, new[] { branchId });
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(dbName ?? Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options, tenantProvider, branchProvider);
    }
}

/// <summary>ITenantProvider gia lap cho unit test — tra ve TenantId = 0 (khong filter)</summary>
public class FakeTenantProvider : ITenantProvider
{
    public FakeTenantProvider(int tenantId) => TenantId = tenantId;
    public int TenantId { get; private set; }
    public void SetTenantId(int tenantId) => TenantId = tenantId;
}

/// <summary>IBranchProvider gia lap cho unit test — mac dinh KHONG o che do Tat ca chi nhanh (BranchId=0, ignore=false) de ghi khong bi BranchWriteGuard chan</summary>
public class FakeBranchProvider : IBranchProvider
{
    public int BranchId { get; private set; }
    public bool IgnoreBranchFilter { get; private set; } = false;
    public IReadOnlyList<int> AllowedBranchIds { get; private set; } = Array.Empty<int>();

    public void SetContext(int branchId, bool ignoreFilter, IReadOnlyList<int> allowedBranchIds)
    {
        BranchId = branchId;
        IgnoreBranchFilter = ignoreFilter;
        AllowedBranchIds = allowedBranchIds;
    }
}
