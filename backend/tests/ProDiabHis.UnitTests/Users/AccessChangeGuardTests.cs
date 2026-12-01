using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Users;
using ProDiabHis.Domain.Entities;
using ProDiabHis.Infrastructure.Persistence;
using Xunit;

namespace ProDiabHis.UnitTests.Users;

/// <summary>Chan tu cap / tu nang quyen: gan vai tro, thu hoi vai tro, gan chi nhanh.</summary>
public class AccessChangeGuardTests
{
    private readonly IAuditService _audit = Substitute.For<IAuditService>();
    private readonly Guid _actorId = Guid.NewGuid();

    private ICurrentUser Actor(bool admin, Guid? id = null)
    {
        var u = Substitute.For<ICurrentUser>();
        u.UserId.Returns(id ?? _actorId);
        u.Roles.Returns(admin ? new[] { "Quản trị viên" } : new[] { "Bác sĩ" });
        u.RoleCodes.Returns(admin ? new[] { "admin" } : new[] { "bac_si" });
        return u;
    }

    private static Role NewRole(string code, string name) => new() { Id = Guid.NewGuid(), Code = code, Name = name, TenantId = null };

    private (AppDbContext db, Role admin, Role doctor, User target) Seed()
    {
        var db = TestDbContextFactory.Create();
        var admin = NewRole("admin", "Quản trị viên");
        var doctor = NewRole("bac_si", "Bác sĩ");
        db.Set<Role>().AddRange(admin, doctor);
        var target = new User { Id = Guid.NewGuid(), TenantId = 1, Email = "t@x.vn", FullName = "T", PasswordHash = "x" };
        db.Users.Add(target);
        db.SaveChanges();
        return (db, admin, doctor, target);
    }

    private AssignRolesCommandHandler Assign(AppDbContext db, ICurrentUser actor) =>
        new(db, new FakeTenantProvider(1), _audit, actor);

    [Fact]
    public async Task AssignRoles_Self_IsRejected()
    {
        var (db, _, doctor, _) = Seed();

        var r = await Assign(db, Actor(admin: true)).Handle(
            new AssignRolesCommand(_actorId, new[] { doctor.Code }), CancellationToken.None);

        r.IsSuccess.Should().BeFalse();
        r.ErrorCode.Should().Be("CANNOT_MODIFY_OWN_ACCESS");
    }

    [Fact]
    public async Task AssignRoles_NonAdminGrantsAdminRole_IsRejected()
    {
        var (db, admin, _, target) = Seed();

        var r = await Assign(db, Actor(admin: false)).Handle(
            new AssignRolesCommand(target.Id, new[] { admin.Code }), CancellationToken.None);

        r.IsSuccess.Should().BeFalse();
        r.ErrorCode.Should().Be("ADMIN_ROLE_REQUIRES_ADMIN");
    }

    [Fact]
    public async Task AssignRoles_NonAdminEditsCurrentAdmin_IsRejected()
    {
        var (db, admin, doctor, target) = Seed();
        db.UserRoles.Add(new UserRole { UserId = target.Id, RoleId = admin.Id, TenantId = 1 });
        db.SaveChanges();

        var r = await Assign(db, Actor(admin: false)).Handle(
            new AssignRolesCommand(target.Id, new[] { doctor.Code }), CancellationToken.None);

        r.ErrorCode.Should().Be("ADMIN_ROLE_REQUIRES_ADMIN");
    }

    [Fact]
    public async Task AssignRoles_AdminGrantsAdminRoleToOther_Succeeds()
    {
        var (db, admin, _, target) = Seed();

        var r = await Assign(db, Actor(admin: true)).Handle(
            new AssignRolesCommand(target.Id, new[] { admin.Code }), CancellationToken.None);

        r.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task AssignRoles_NonAdminGrantsNormalRole_Succeeds()
    {
        var (db, _, doctor, target) = Seed();

        var r = await Assign(db, Actor(admin: false)).Handle(
            new AssignRolesCommand(target.Id, new[] { doctor.Code }), CancellationToken.None);

        r.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task RevokeRole_Self_IsRejected()
    {
        var (db, _, _, _) = Seed();

        var r = await new RevokeRoleCommandHandler(db, _audit, Actor(admin: true))
            .Handle(new RevokeRoleCommand(_actorId, "bac_si"), CancellationToken.None);

        r.ErrorCode.Should().Be("CANNOT_MODIFY_OWN_ACCESS");
    }

    [Fact]
    public async Task RevokeRole_NonAdminRevokesAdminRole_IsRejected()
    {
        var (db, admin, _, target) = Seed();
        db.UserRoles.Add(new UserRole { UserId = target.Id, RoleId = admin.Id, TenantId = 1 });
        db.SaveChanges();

        var r = await new RevokeRoleCommandHandler(db, _audit, Actor(admin: false))
            .Handle(new RevokeRoleCommand(target.Id, "admin"), CancellationToken.None);

        r.ErrorCode.Should().Be("ADMIN_ROLE_REQUIRES_ADMIN");
    }

    // ---- nhat ky old/new ----

    [Fact]
    public async Task AssignRoles_Audit_ContainsOldAndNewRoles()
    {
        var (db, admin, doctor, target) = Seed();
        db.UserRoles.Add(new UserRole { UserId = target.Id, RoleId = doctor.Id, TenantId = 1 });
        db.SaveChanges();
        object? captured = null;
        await _audit.LogAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string?>(),
            Arg.Do<object?>(d => captured = d), Arg.Any<CancellationToken>());

        var r = await Assign(db, Actor(admin: true)).Handle(
            new AssignRolesCommand(target.Id, new[] { admin.Code }), CancellationToken.None);

        r.IsSuccess.Should().BeTrue();
        var json = System.Text.Json.JsonSerializer.Serialize(captured);
        json.Should().Contain("\"old_roles\":[\"bac_si\"]").And.Contain("\"new_roles\":[\"admin\"]");
    }

    // ---- gan chi nhanh ----

    private (SetUserBranchesCommandHandler h, AppDbContext db, User target) BranchSetup(bool crossView, int[] actorScope)
    {
        var (db, _, _, target) = Seed();
        foreach (var id in new[] { 1, 2, 3 })
            db.Branches.Add(new Branch { Id = id, TenantId = 1, Code = $"CN{id}", Name = $"Chi nhánh {id}" });
        db.SaveChanges();

        var branch = new FakeBranchProvider();
        branch.SetContext(actorScope.FirstOrDefault(), false, actorScope);
        var perm = Substitute.For<IPermissionChecker>();
        perm.HasPermission("branch.cross_view").Returns(crossView);

        var h = new SetUserBranchesCommandHandler(db, new FakeTenantProvider(1), _audit,
            Actor(admin: true), branch, perm);
        return (h, db, target);
    }

    [Fact]
    public async Task SetBranches_Self_IsRejected()
    {
        var (h, _, _) = BranchSetup(crossView: true, new[] { 1, 2, 3 });

        var r = await h.Handle(new SetUserBranchesCommand(_actorId, new SetUserBranchesRequest(new[] { 1 }, 1)), CancellationToken.None);

        r.ErrorCode.Should().Be("CANNOT_MODIFY_OWN_ACCESS");
    }

    [Fact]
    public async Task SetBranches_OutsideActorScope_IsRejected()
    {
        var (h, _, target) = BranchSetup(crossView: false, new[] { 1 });

        var r = await h.Handle(new SetUserBranchesCommand(target.Id, new SetUserBranchesRequest(new[] { 1, 2 }, 1)), CancellationToken.None);

        r.ErrorCode.Should().Be("BRANCH_OUT_OF_SCOPE");
    }

    [Fact]
    public async Task SetBranches_InsideActorScope_Succeeds()
    {
        var (h, _, target) = BranchSetup(crossView: false, new[] { 1, 2 });

        var r = await h.Handle(new SetUserBranchesCommand(target.Id, new SetUserBranchesRequest(new[] { 1, 2 }, 1)), CancellationToken.None);

        r.IsSuccess.Should().BeTrue();
        r.Value!.Select(b => b.BranchId).Should().BeEquivalentTo(new[] { 1, 2 });
    }

    [Fact]
    public async Task SetBranches_CrossView_CanAssignAnyBranch()
    {
        var (h, _, target) = BranchSetup(crossView: true, new[] { 1 });

        var r = await h.Handle(new SetUserBranchesCommand(target.Id, new SetUserBranchesRequest(new[] { 3 }, 3)), CancellationToken.None);

        r.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task SetBranches_NonCrossView_KeepsTargetBranchesOutsideActorScope()
    {
        var (h, db, target) = BranchSetup(crossView: false, new[] { 1 });
        db.UserBranches.Add(new UserBranch { Id = Guid.NewGuid(), TenantId = 1, UserId = target.Id, BranchId = 3, IsPrimary = false });
        db.SaveChanges();

        var r = await h.Handle(new SetUserBranchesCommand(target.Id, new SetUserBranchesRequest(new[] { 1 }, 1)), CancellationToken.None);

        r.IsSuccess.Should().BeTrue();
        (await db.UserBranches.AnyAsync(ub => ub.UserId == target.Id && ub.BranchId == 3 && ub.DeletedAt == null)).Should().BeTrue();
    }
}
