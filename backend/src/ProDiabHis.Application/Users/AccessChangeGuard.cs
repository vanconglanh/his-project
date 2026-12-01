using ProDiabHis.Application.Common;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.Users;

/// <summary>
/// Quy tac chong tu cap / tu nang quyen khi gan vai tro va chi nhanh cho nguoi dung.
/// Dinh nghia "admin" khop voi JwtService (claim is_super_admin): SUPER_ADMIN / ADMIN / ten co "Quan tri".
/// </summary>
public static class AccessChangeGuard
{
    public const string CannotModifyOwnAccess = "CANNOT_MODIFY_OWN_ACCESS";
    public const string AdminRoleRequiresAdmin = "ADMIN_ROLE_REQUIRES_ADMIN";
    public const string BranchOutOfScope = "BRANCH_OUT_OF_SCOPE";

    public static bool IsAdminRole(string? code, string? name) =>
        IsAdminText(code) || IsAdminText(name);

    public static bool IsAdminRole(Role role) => IsAdminRole(role.Code, role.Name);

    private static bool IsAdminText(string? v) =>
        !string.IsNullOrWhiteSpace(v) &&
        (v.Equals("SUPER_ADMIN", StringComparison.OrdinalIgnoreCase) ||
         v.Equals("ADMIN", StringComparison.OrdinalIgnoreCase) ||
         v.Contains("Quản trị", StringComparison.OrdinalIgnoreCase) ||
         v.Contains("Quan tri", StringComparison.OrdinalIgnoreCase));

    /// <summary>Nguoi thao tac la admin/super admin (dua tren role name + role code trong JWT).</summary>
    public static bool ActorIsAdmin(ICurrentUser actor) =>
        actor.Roles.Any(r => IsAdminText(r)) || actor.RoleCodes.Any(r => IsAdminText(r));

    public static bool IsSelf(ICurrentUser actor, Guid targetUserId) =>
        actor.UserId.HasValue && actor.UserId.Value == targetUserId;

    public static string SelfMessage => "Bạn không thể tự thay đổi quyền truy cập của chính mình";
    public static string AdminMessage => "Chỉ quản trị viên mới được gán hoặc thay đổi vai trò quản trị";
    public static string BranchMessage => "Bạn chỉ được gán người dùng vào các chi nhánh thuộc phạm vi của mình";
}
