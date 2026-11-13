using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using ProDiabHis.Api.Controllers;
using ProDiabHis.Application.Reports;
using Xunit;

namespace ProDiabHis.UnitTests.Dashboard;

/// <summary>
/// Endpoint /dashboard/overview + kpi-summary dung chung quyen "dashboard.read" (cap cho moi role)
/// nhung tra ca so lieu tai chinh. Chi admin (quyen "dashboard.finance", khong cap cho role nao)
/// moi duoc xem; "report.read" (bac si/le tan cung co) KHONG du.
/// </summary>
public class DashboardControllerTests
{
    private static DashboardOverviewResponse SampleOverview() => new(
        TodayEncounters: 10,
        WaitingPatients: 3,
        TodayRevenue: 1_250_000m,
        LowStockAlerts: 1,
        NearExpiryAlerts: 2,
        BhytPendingCount: 0,
        DtqgFailedCount: 0);

    private static DashboardController BuildController(IMediator mediator, params string[] permissions)
    {
        var controller = new DashboardController(mediator);
        var claims = permissions.Select(p => new Claim("permissions", p)).ToList();
        var identity = new ClaimsIdentity(claims, authenticationType: "Test");
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
        return controller;
    }

    private static DashboardOverviewResponse ExtractOverview(IActionResult result)
    {
        var ok = result.Should().BeOfType<OkObjectResult>().Subject;
        var data = ok.Value!.GetType().GetProperty("data")!.GetValue(ok.Value!);
        return data.Should().BeOfType<DashboardOverviewResponse>().Subject;
    }

    [Fact]
    public async Task GetOverview_WithDashboardFinance_KeepsTodayRevenue()
    {
        var mediator = Substitute.For<IMediator>();
        mediator.Send(Arg.Any<GetDashboardOverviewQuery>(), Arg.Any<CancellationToken>())
            .Returns(SampleOverview());
        var controller = BuildController(mediator, "dashboard.read", "dashboard.finance");

        var result = await controller.GetOverview(CancellationToken.None);

        ExtractOverview(result).TodayRevenue.Should().Be(1_250_000m);
    }

    [Fact]
    public async Task GetOverview_DoctorWithReportReadOnly_NullsTodayRevenue()
    {
        var mediator = Substitute.For<IMediator>();
        mediator.Send(Arg.Any<GetDashboardOverviewQuery>(), Arg.Any<CancellationToken>())
            .Returns(SampleOverview());
        // Bac si co report.read nhung khong phai admin -> khong thay doanh thu.
        var controller = BuildController(mediator, "dashboard.read", "report.read");

        var result = await controller.GetOverview(CancellationToken.None);

        ExtractOverview(result).TodayRevenue.Should().BeNull();
    }

    [Fact]
    public async Task GetOverview_WithoutReportRead_NullsTodayRevenue()
    {
        var mediator = Substitute.For<IMediator>();
        mediator.Send(Arg.Any<GetDashboardOverviewQuery>(), Arg.Any<CancellationToken>())
            .Returns(SampleOverview());
        // Vai tro ky_thuat_vien: co dashboard.read nhung KHONG co report.read.
        var controller = BuildController(mediator, "dashboard.read");

        var result = await controller.GetOverview(CancellationToken.None);

        var overview = ExtractOverview(result);
        overview.TodayRevenue.Should().BeNull();
        // Cac KPI khac van giu nguyen cho moi role.
        overview.TodayEncounters.Should().Be(10);
        overview.WaitingPatients.Should().Be(3);
    }

    private static DashboardKpiSummaryResponse SampleKpi() => new(
        From: new DateOnly(2026, 10, 12),
        To: new DateOnly(2026, 11, 10),
        Revenue: new KpiCompare(5_000_000m, 4_000_000m, 25m),
        Encounters: new KpiCompare(120, 100, 20m),
        NewPatients: new KpiCompare(10, 8, 25m),
        ReturningPatients: 18,
        WaitingNow: 2,
        InProgressNow: 1,
        RevenueByGroup: new List<RevenueGroupItem> { new("Thuốc", 3_000_000m) },
        OutstandingDebt: 1_200_000m,
        AppointmentsToday: 5,
        AppointmentsAttendedToday: 3,
        AttendanceRate: 60m,
        RecallOverdue: 4,
        Hba1cControlled: 10,
        Hba1cTotal: 25,
        Hba1cControlledPct: 40m,
        HighRiskCount: 0,
        BhytPending: 0);

    private static DashboardKpiSummaryResponse ExtractKpi(IActionResult result)
    {
        var ok = result.Should().BeOfType<OkObjectResult>().Subject;
        var data = ok.Value!.GetType().GetProperty("data")!.GetValue(ok.Value!);
        return data.Should().BeOfType<DashboardKpiSummaryResponse>().Subject;
    }

    [Fact]
    public async Task GetKpiSummary_WithoutReportRead_NullsFinancialFields()
    {
        var mediator = Substitute.For<IMediator>();
        mediator.Send(Arg.Any<GetDashboardKpiSummaryQuery>(), Arg.Any<CancellationToken>())
            .Returns(SampleKpi());
        var controller = BuildController(mediator, "dashboard.read");

        var result = await controller.GetKpiSummary(null, null, CancellationToken.None);

        var kpi = ExtractKpi(result);
        kpi.Revenue.Should().BeNull();
        kpi.RevenueByGroup.Should().BeNull();
        kpi.OutstandingDebt.Should().BeNull();
        // So lieu kinh doanh toan phong kham (luot kham, BN moi/tai kham) cung chi admin xem.
        kpi.Encounters.Should().BeNull();
        kpi.NewPatients.Should().BeNull();
        kpi.ReturningPatients.Should().BeNull();
        // Chi so van hanh/lam sang van giu nguyen cho moi role.
        kpi.WaitingNow.Should().Be(2);
    }

    [Fact]
    public async Task GetKpiSummary_WithDashboardFinance_KeepsFinancialFields()
    {
        var mediator = Substitute.For<IMediator>();
        mediator.Send(Arg.Any<GetDashboardKpiSummaryQuery>(), Arg.Any<CancellationToken>())
            .Returns(SampleKpi());
        var controller = BuildController(mediator, "dashboard.read", "dashboard.finance");

        var result = await controller.GetKpiSummary(null, null, CancellationToken.None);

        var kpi = ExtractKpi(result);
        kpi.Revenue!.Current.Should().Be(5_000_000m);
        kpi.OutstandingDebt.Should().Be(1_200_000m);
        kpi.RevenueByGroup.Should().NotBeNull();
    }

    [Fact]
    public async Task GetOverview_SuperAdmin_KeepsTodayRevenue()
    {
        var mediator = Substitute.For<IMediator>();
        mediator.Send(Arg.Any<GetDashboardOverviewQuery>(), Arg.Any<CancellationToken>())
            .Returns(SampleOverview());
        var controller = new DashboardController(mediator);
        var identity = new ClaimsIdentity(new[] { new Claim("is_super_admin", "true") }, "Test");
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };

        var result = await controller.GetOverview(CancellationToken.None);

        ExtractOverview(result).TodayRevenue.Should().Be(1_250_000m);
    }
}
