using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using ProDiabHis.Application.Common;
using ProDiabHis.Domain.Common;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Infrastructure.Persistence;

/// <summary>
/// Chan ghi du lieu co chi nhanh khi dang o che do "Tat ca chi nhanh" + tu gan branch hien tai
/// cho entity moi con thieu BranchId. Goi truoc moi SaveChanges.
/// Che do "Tat ca" = IgnoreBranchFilter=true VA BranchId &lt;= 0 (middleware set khi X-Branch-Id: all).
/// Request khong co branch (job nen, login) co IgnoreBranchFilter=false nen khong bi chan.
/// Admin/cross_view khong gui header van co BranchId=chi nhanh mac dinh (&gt;0) nen van ghi binh thuong.
/// </summary>
public static class BranchWriteGuard
{
    // Entity co BranchId nhung la du lieu quan tri/nhat ky, khong phai nghiep vu theo chi nhanh:
    // AuditLog (ghi vet moi thao tac, ke ca cross-view), User (BranchId = chi nhanh mac dinh cua nguoi dung,
    // quan tri nguoi dung duoc phep o che do Tat ca).
    private static readonly HashSet<Type> Exempt = new() { typeof(AuditLog), typeof(User) };

    public static void Apply(IEnumerable<EntityEntry> entries, IBranchProvider branch)
    {
        var allMode = branch.IgnoreBranchFilter && branch.BranchId <= 0;

        foreach (var entry in entries)
        {
            if (entry.Entity is not IBranchScoped scoped) continue;
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (Exempt.Contains(entry.Entity.GetType())) continue;

            if (allMode)
                throw new BranchRequiredException();

            if (entry.State == EntityState.Added && scoped.BranchId is null && branch.BranchId > 0)
                scoped.BranchId = branch.BranchId;
        }
    }
}
