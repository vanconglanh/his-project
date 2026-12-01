namespace ProDiabHis.Application.Common;

/// <summary>
/// Helper sinh dieu kien SQL loc branch cho Dapper (read path) theo dung cong thuc
/// dung o EF Core Global Query Filter (xem docs/erd/branch-multi-chi-nhanh.md muc 5.3/5.4).
/// Quy uoc: neu IgnoreBranchFilter=true (super admin / branch.cross_view khong truyen branchId)
///   thi bo qua loc; nguoc lai chi thay du lieu cua branch hien tai HOAC du lieu branch_id IS NULL
///   (du lieu chung / du lieu cu truoc khi tach chi nhanh, giai doan migrate).
/// KHONG duoc lay @branchId/@ignoreBranch tu input client — luon lay tu IBranchProvider.
/// </summary>
public static class BranchSql
{
    /// <summary>
    /// Tra ve mau dieu kien SQL, vd BranchSql.Condition("a") =>
    /// "(@ignoreBranch = 1 OR a.branch_id IS NULL OR a.branch_id = @branchId)"
    /// Ghep vao WHERE bang " AND " thu cong.
    /// </summary>
    public static string Condition(string alias, string column = "branch_id")
    {
        var prefix = string.IsNullOrEmpty(alias) ? "" : $"{alias}.";
        return $"(@ignoreBranch = 1 OR {prefix}{column} IS NULL OR {prefix}{column} = @branchId)";
    }

    /// <summary>
    /// Dieu kien cho query GHI / tru ton (FEFO, tru kho...): chi cho phep ban ghi cua chi nhanh dang lam viec
    /// hoac ban ghi dung chung (branch_id IS NULL). KHONG co nhanh "@ignoreBranch" — admin cross_view dang o
    /// chi nhanh mac dinh van chi duoc thao tac tren du lieu chi nhanh do. Tham so: @writeBranch (int?, null = khong loc,
    /// dung cho ngu canh khong co chi nhanh nhu job nen).
    /// </summary>
    public static string WriteCondition(string alias, string column = "branch_id")
    {
        var prefix = string.IsNullOrEmpty(alias) ? "" : $"{alias}.";
        return $"(@writeBranch IS NULL OR {prefix}{column} IS NULL OR {prefix}{column} = @writeBranch)";
    }

    /// <summary>Chi nhanh dung cho ghi: BranchId &gt; 0 thi tra ve id, nguoc lai null.</summary>
    public static int? WriteBranch(IBranchProvider branchProvider) =>
        branchProvider.BranchId > 0 ? branchProvider.BranchId : null;

    /// <summary>True khi dang o che do "Tat ca chi nhanh" (cross_view + X-Branch-Id: all): khong duoc phep ghi.</summary>
    public static bool IsAllBranchesMode(IBranchProvider branchProvider) =>
        branchProvider.IgnoreBranchFilter && branchProvider.BranchId <= 0;

    /// <summary>Tra ve object chua @branchId/@ignoreBranch de merge vao Dapper param (anonymous object
    /// khong the merge truc tiep -> dung DynamicParameters o noi goi neu can nhieu tham so).</summary>
    public static (int branchId, bool ignoreBranch) Params(IBranchProvider branchProvider) =>
        (branchProvider.BranchId, branchProvider.IgnoreBranchFilter);
}
