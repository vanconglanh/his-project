using MediatR;
using Microsoft.EntityFrameworkCore;
using ProDiabHis.Application.Auth;
using ProDiabHis.Application.Common;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.Users;

public record RevokeRoleCommand(Guid UserId, string RoleCode) : IRequest<Result>;

public class RevokeRoleCommandHandler : IRequestHandler<RevokeRoleCommand, Result>
{
    private readonly IApplicationDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentUser _actor;

    public RevokeRoleCommandHandler(IApplicationDbContext db, IAuditService audit, ICurrentUser actor)
    {
        _db = db;
        _audit = audit;
        _actor = actor;
    }

    public async Task<Result> Handle(RevokeRoleCommand req, CancellationToken ct)
    {
        if (AccessChangeGuard.IsSelf(_actor, req.UserId))
            return Result.Failure(AccessChangeGuard.CannotModifyOwnAccess, AccessChangeGuard.SelfMessage);

        var userRole = await _db.UserRoles
            .Include(ur => ur.Role)
            .FirstOrDefaultAsync(ur =>
                ur.UserId == req.UserId &&
                ur.Role != null &&
                ur.Role.Code == req.RoleCode, ct);

        if (userRole is null)
            return Result.Failure("USER_ROLE_NOT_FOUND", "Người dùng không có vai trò này");

        if (userRole.Role is not null && AccessChangeGuard.IsAdminRole(userRole.Role) && !AccessChangeGuard.ActorIsAdmin(_actor))
            return Result.Failure(AccessChangeGuard.AdminRoleRequiresAdmin, AccessChangeGuard.AdminMessage);

        var rolesBefore = await _db.UserRoles
            .Where(ur => ur.UserId == req.UserId && ur.Role != null)
            .Select(ur => ur.Role!.Code)
            .OrderBy(c => c)
            .ToListAsync(ct);

        _db.UserRoles.Remove(userRole);
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(AuditAction.Update, "user", req.UserId.ToString(),
            new
            {
                action = "revoke_role",
                role = req.RoleCode,
                old_roles = rolesBefore,
                new_roles = rolesBefore.Where(c => c != req.RoleCode).ToList(),
                changed_by = _actor.UserId
            }, ct);

        return Result.Success();
    }
}
