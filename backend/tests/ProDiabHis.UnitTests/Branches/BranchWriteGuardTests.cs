using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ProDiabHis.Application.Common;
using ProDiabHis.Domain.Entities;
using ProDiabHis.Domain.Entities.Pharmacy;
using ProDiabHis.Infrastructure.Persistence;
using Xunit;

namespace ProDiabHis.UnitTests.Branches;

/// <summary>Chan ghi o che do "Tat ca chi nhanh" + tu gan branch hien tai (BranchWriteGuard / AppDbContext.SaveChanges).</summary>
public class BranchWriteGuardTests
{
    private static (AppDbContext db, FakeBranchProvider branch) Create(int branchId, bool ignore)
    {
        var branch = new FakeBranchProvider();
        branch.SetContext(branchId, ignore, new[] { 1, 2 });
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        return (new AppDbContext(options, new FakeTenantProvider(1), branch), branch);
    }

    private static Prescription NewRx(int? branchId = null) => new()
    {
        Id = Guid.NewGuid(), TenantId = 1, BranchId = branchId,
        EncounterId = Guid.NewGuid(), PatientId = Guid.NewGuid(), DoctorId = Guid.NewGuid()
    };

    [Fact]
    public async Task AllBranchesMode_WriteBranchEntity_Throws()
    {
        var (db, _) = Create(branchId: 0, ignore: true);
        db.Add(NewRx());

        var act = () => db.SaveChangesAsync();

        var ex = await act.Should().ThrowAsync<BranchRequiredException>();
        ex.Which.ErrorCode.Should().Be("BRANCH_REQUIRED_FOR_WRITE");
        ex.Which.Message.Should().Be("Vui lòng chọn một chi nhánh cụ thể để thực hiện thao tác này");
    }

    [Fact]
    public async Task AllBranchesMode_UpdateExistingBranchEntity_Throws()
    {
        var (db, branch) = Create(branchId: 2, ignore: false);
        var rx = NewRx(2);
        db.Add(rx);
        await db.SaveChangesAsync();

        branch.SetContext(0, true, new[] { 1, 2 });
        rx.Note = "sua";
        var act = () => db.SaveChangesAsync();

        await act.Should().ThrowAsync<BranchRequiredException>();
    }

    [Fact]
    public async Task AllBranchesMode_AuditLogAndUser_AreExempt()
    {
        var (db, _) = Create(branchId: 0, ignore: true);
        db.Add(new AuditLog { Id = Guid.NewGuid(), TenantId = 1 });
        db.Add(new User { Id = Guid.NewGuid(), TenantId = 1, Email = "a@b.c", PasswordHash = "x", FullName = "A" });

        var saved = await db.SaveChangesAsync();

        saved.Should().Be(2);
    }

    [Fact]
    public async Task CrossViewWithDefaultBranch_NoHeader_StillWrites()
    {
        // Admin cross_view khong gui X-Branch-Id: middleware set BranchId=mac dinh (>0), ignore=true
        var (db, _) = Create(branchId: 1, ignore: true);
        var rx = NewRx();
        db.Add(rx);

        await db.SaveChangesAsync();

        rx.BranchId.Should().Be(1);
    }

    [Fact]
    public async Task SpecificBranch_NewEntityWithNullBranch_GetsCurrentBranch()
    {
        var (db, _) = Create(branchId: 2, ignore: false);
        var rx = NewRx();
        db.Add(rx);

        await db.SaveChangesAsync();

        rx.BranchId.Should().Be(2);
    }

    [Fact]
    public async Task SpecificBranch_ExplicitBranchIsKept()
    {
        var (db, _) = Create(branchId: 2, ignore: false);
        var rx = NewRx(1);
        db.Add(rx);

        await db.SaveChangesAsync();

        rx.BranchId.Should().Be(1);
    }

    [Fact]
    public async Task BackgroundJobContext_NoBranchNoIgnore_IsNotBlocked()
    {
        var (db, _) = Create(branchId: 0, ignore: false);
        var rx = NewRx();
        db.Add(rx);

        await db.SaveChangesAsync();

        rx.BranchId.Should().BeNull();
    }
}
