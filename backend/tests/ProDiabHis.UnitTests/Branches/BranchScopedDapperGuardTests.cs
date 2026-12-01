using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ProDiabHis.Application.Common;
using ProDiabHis.Application.Pharmacy;
using ProDiabHis.Application.Pharmacy.Dispensing;
using ProDiabHis.Application.Pharmacy.Prescriptions;
using ProDiabHis.Infrastructure.Pharmacy;
using Xunit;

namespace ProDiabHis.UnitTests.Branches;

/// <summary>Cac duong ghi Dapper (cap phat, tru kho FEFO) phai bi chan o che do "Tat ca chi nhanh".</summary>
public class BranchScopedDapperGuardTests
{
    private static FakeBranchProvider AllMode()
    {
        var b = new FakeBranchProvider();
        b.SetContext(0, true, new[] { 1, 2 });
        return b;
    }

    [Fact]
    public async Task Fefo_AllBranchesMode_Throws()
    {
        var fefo = new FefoStrategyImpl(Substitute.For<IDapperConnectionFactory>(),
            NullLogger<FefoStrategyImpl>.Instance, AllMode());

        var act = () => fefo.PickAsync("wh", 1, "drug", 1m);

        await act.Should().ThrowAsync<BranchRequiredException>();
    }

    [Fact]
    public async Task Dispense_AllBranchesMode_ReturnsBranchRequired()
    {
        var user = Substitute.For<ICurrentUser>();
        user.TenantId.Returns(1);
        var handler = new DispenseHandler(Substitute.For<IDapperConnectionFactory>(), user,
            Substitute.For<IFefoStrategy>(), Substitute.For<IAuditService>(),
            Substitute.For<ICucQldLienThong>(), AllMode());

        var r = await handler.Handle(
            new DispenseCommand("pres-1", new DispenseRequest("wh", null, Array.Empty<DispenseItemRequest>())),
            CancellationToken.None);

        r.IsSuccess.Should().BeFalse();
        r.ErrorCode.Should().Be("BRANCH_REQUIRED_FOR_WRITE");
    }

    [Fact]
    public void BranchSql_IsAllBranchesMode_OnlyWhenIgnoreAndNoBranch()
    {
        BranchSql.IsAllBranchesMode(AllMode()).Should().BeTrue();

        var cross = new FakeBranchProvider();
        cross.SetContext(1, true, new[] { 1 });   // cross_view khong gui header: chi nhanh mac dinh
        BranchSql.IsAllBranchesMode(cross).Should().BeFalse();

        var job = new FakeBranchProvider();       // job nen: BranchId=0, ignore=false
        BranchSql.IsAllBranchesMode(job).Should().BeFalse();
        BranchSql.WriteBranch(job).Should().BeNull();
        BranchSql.WriteBranch(cross).Should().Be(1);
    }

    [Fact]
    public void BranchSql_WriteCondition_KhongCoNhanhBoQuaIgnoreBranch()
    {
        BranchSql.WriteCondition("s").Should().Be("(@writeBranch IS NULL OR s.branch_id IS NULL OR s.branch_id = @writeBranch)");
        BranchSql.WriteCondition("s").Should().NotContain("ignoreBranch");
    }
}
