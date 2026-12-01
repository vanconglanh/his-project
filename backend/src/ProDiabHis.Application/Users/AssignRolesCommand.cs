using MediatR;
using Microsoft.EntityFrameworkCore;
using ProDiabHis.Application.Auth;
using ProDiabHis.Application.Common;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.Users;

public record AssignRolesCommand(Guid UserId, IEnumerable<string> RoleCodes) : IRequest<Result<UserResponse>>;

public class AssignRolesCommandHandler : IRequestHandler<AssignRolesCommand, Result<UserResponse>>
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantProvider _tenantProvider;
    private readonly IAuditService _audit;
    private readonly ICurrentUser _actor;

    public AssignRolesCommandHandler(IApplicationDbContext db, ITenantProvider tenantProvider, IAuditService audit,
        ICurrentUser actor)
    {
        _db = db;
        _tenantProvider = tenantProvider;
        _audit = audit;
        _actor = actor;
    }

    public async Task<Result<UserResponse>> Handle(AssignRolesCommand req, CancellationToken ct)
    {
        // Chong tu cap quyen: khong duoc tu doi vai tro cua chinh minh
        if (AccessChangeGuard.IsSelf(_actor, req.UserId))
            return Result<UserResponse>.Failure(AccessChangeGuard.CannotModifyOwnAccess, AccessChangeGuard.SelfMessage);

        var user = await _db.Users
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
                .ThenInclude(r => r!.RolePermissions).ThenInclude(rp => rp.Permission)
            .FirstOrDefaultAsync(u => u.Id == req.UserId && u.DeletedAt == null, ct);

        if (user is null)
            return Result<UserResponse>.Failure("USER_NOT_FOUND", "Không tìm thấy người dùng");

        var roleCodes = req.RoleCodes.ToList();
        var roles = await _db.Roles.IgnoreQueryFilters()
            .Where(r => roleCodes.Contains(r.Code) && r.DeletedAt == null)
            .ToListAsync(ct);

        if (roles.Count != roleCodes.Count)
            return Result<UserResponse>.Failure("ROLE_NOT_FOUND", "Một hoặc nhiều vai trò không tồn tại");

        if (roleCodes.Count == 0)
            return Result<UserResponse>.Failure("ROLE_REQUIRED", "Người dùng phải có ít nhất một vai trò");

        // Vai tro admin: chi admin moi duoc gan, va chi admin moi duoc sua vai tro cua user dang la admin
        if (!AccessChangeGuard.ActorIsAdmin(_actor)
            && (roles.Any(AccessChangeGuard.IsAdminRole)
                || user.UserRoles.Any(ur => ur.Role is not null && AccessChangeGuard.IsAdminRole(ur.Role))))
            return Result<UserResponse>.Failure(AccessChangeGuard.AdminRoleRequiresAdmin, AccessChangeGuard.AdminMessage);

        // Nhat ky doi quyen: luu vai tro TRUOC khi thay doi
        var rolesBefore = user.UserRoles.Where(ur => ur.Role is not null).Select(ur => ur.Role!.Code).OrderBy(c => c).ToList();

        // Gan = thay the toan bo: go vai tro khong con duoc chon (truoc day chi them, bo tick khong co tac dung)
        var keepIds = roles.Select(r => r.Id).ToHashSet();
        foreach (var ur in user.UserRoles.Where(ur => !keepIds.Contains(ur.RoleId)).ToList())
        {
            user.UserRoles.Remove(ur);
            _db.UserRoles.Remove(ur);
        }

        foreach (var role in roles)
        {
            if (!user.UserRoles.Any(ur => ur.RoleId == role.Id))
            {
                _db.UserRoles.Add(new UserRole
                {
                    UserId = user.Id,
                    RoleId = role.Id,
                    TenantId = _tenantProvider.TenantId
                });
            }
        }

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(AuditAction.Update, "user", req.UserId.ToString(),
            new
            {
                action = "assign_roles",
                roles = roleCodes,
                old_roles = rolesBefore,
                new_roles = roleCodes.OrderBy(c => c).ToList(),
                changed_by = _actor.UserId
            }, ct);

        return Result<UserResponse>.Success(user.ToResponse());
    }
}
