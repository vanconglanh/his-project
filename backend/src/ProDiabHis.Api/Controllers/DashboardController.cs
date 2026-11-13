using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProDiabHis.Api.Filters;
using ProDiabHis.Application.Dashboard;
using ProDiabHis.Application.Reports;

namespace ProDiabHis.Api.Controllers;

/// <summary>
/// Dashboard tong quan — Sprint 11 EPIC 9 US-RP08.
/// Route: /api/v1/dashboard/*
/// </summary>
[ApiController]
[Route("api/v1/dashboard")]
[Authorize]
[Produces("application/json")]
public class DashboardController : ControllerBase
{
    private readonly IMediator _mediator;

    public DashboardController(IMediator mediator) => _mediator = mediator;

    /// <summary>So lieu tai chinh/kinh doanh tren dashboard (doanh thu, cong no, top bac si/thuoc,
    /// luot kham ky + xu huong luot kham, BN moi/tai kham).
    /// Khong cap cho role nao (migration 9239) -> chi admin (is_super_admin) thay; muon mo cho ke toan
    /// thi tick quyen nay trong Quan tri > Phan quyen. Trang /reports van dung report.read.</summary>
    private const string FinancePermission = "dashboard.finance";

    /// <summary>KPI tong quan hom nay</summary>
    [HttpGet("overview")]
    [RequirePermission("dashboard.read")]
    public async Task<IActionResult> GetOverview(CancellationToken ct)
    {
        var result = await _mediator.Send(new GetDashboardOverviewQuery(), ct);

        // BM-56: overview dung chung quyen "dashboard.read" (cap cho moi role) nhung mang ca
        // "today_revenue". Chi admin (quyen dashboard.finance) moi duoc xem
        // doanh thu -> null-hoa TodayRevenue voi role khac (vd ky_thuat_vien) de khong lo so lieu.
        if (!CurrentUserHasPermission(FinancePermission))
        {
            result = result with { TodayRevenue = null };
        }

        return Ok(new { data = result });
    }

    /// <summary>Kiem tra quyen trong JWT claim "permissions" (tuong thich RequirePermissionAttribute).</summary>
    private bool CurrentUserHasPermission(string permission)
    {
        if (User.FindFirst("is_super_admin")?.Value == "true")
        {
            return true;
        }
        return User.FindAll("permissions").Any(c => c.Value == permission);
    }

    /// <summary>KPI tong hop theo ky [from,to] + so sanh ky truoc (bo sung chi so BI).
    /// Mac dinh 30 ngay gan nhat. Truong tai chinh (doanh thu, doanh thu theo nhom, cong no)
    /// bi null-hoa voi role khong co dashboard.finance (chi admin xem tai chinh).</summary>
    [HttpGet("kpi-summary")]
    [RequirePermission("dashboard.read")]
    public async Task<IActionResult> GetKpiSummary(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var t = to ?? today;
        var f = from ?? today.AddDays(-29);
        var result = await _mediator.Send(new GetDashboardKpiSummaryQuery(f, t), ct);

        if (!CurrentUserHasPermission(FinancePermission))
        {
            result = result with
            {
                Revenue = null, RevenueByGroup = null, OutstandingDebt = null,
                // So lieu kinh doanh toan phong kham (luot kham, BN moi/tai kham) cung chi admin xem
                Encounters = null, NewPatients = null, ReturningPatients = null
            };
        }

        return Ok(new { data = result });
    }

    /// <summary>Bieu do xu huong doanh thu</summary>
    [HttpGet("charts/revenue-trend")]
    [RequirePermission(FinancePermission)] // so lieu doanh thu dashboard - chi admin (dashboard.finance)
    public async Task<IActionResult> GetRevenueTrend(
        [FromQuery] string range = "30d",
        [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null,
        CancellationToken ct = default)
    {
        var series = await _mediator.Send(new GetRevenueTrendChartQuery(range, from, to), ct);
        return Ok(new { data = new { series } });
    }

    /// <summary>Bieu do xu huong luot kham</summary>
    [HttpGet("charts/encounters-trend")]
    [RequirePermission(FinancePermission)] // luot kham toan phong kham = so lieu kinh doanh, chi admin
    public async Task<IActionResult> GetEncountersTrend(
        [FromQuery] string range = "30d",
        [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null,
        CancellationToken ct = default)
    {
        var series = await _mediator.Send(new GetEncountersTrendChartQuery(range, from, to), ct);
        return Ok(new { data = new { series } });
    }

    /// <summary>Top bac si theo doanh thu</summary>
    [HttpGet("charts/top-doctors")]
    [RequirePermission(FinancePermission)] // doanh thu theo bac si - chi admin (dashboard.finance)
    public async Task<IActionResult> GetTopDoctors(
        [FromQuery] string range = "30d",
        [FromQuery] int top = 5,
        [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null,
        CancellationToken ct = default)
    {
        var (rf, rt) = ParseRange(range);
        var rows = await _mediator.Send(new GetDoctorKpiQuery(from ?? rf, to ?? rt, top), ct);
        var series = rows.Select(r => new ChartDataPoint(r.DoctorName, r.TotalRevenue)).ToList();
        return Ok(new { data = new { series } });
    }

    /// <summary>Top thuoc theo doanh thu — du lieu tai chinh, chi admin (dashboard.finance).</summary>
    [HttpGet("charts/top-drugs")]
    [RequirePermission(FinancePermission)]
    public async Task<IActionResult> GetTopDrugs(
        [FromQuery] string range = "30d",
        [FromQuery] int top = 5,
        [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null,
        CancellationToken ct = default)
    {
        var (rf, rt) = ParseRange(range);
        var rows = await _mediator.Send(new GetTopDrugsQuery(from ?? rf, to ?? rt, top), ct);
        // Card "Top thuoc (doanh thu)" -> tra TotalRevenue de khop nhan truc/tooltip "Doanh thu".
        var series = rows.Select(r => new ChartDataPoint(r.DrugName, r.TotalRevenue)).ToList();
        return Ok(new { data = new { series } });
    }

    private static (DateOnly From, DateOnly To) ParseRange(string range)
    {
        var days = range switch { "7d" => 7, "90d" => 90, _ => 30 };
        var to = DateOnly.FromDateTime(DateTime.Today);
        return (to.AddDays(-days), to);
    }

    /// <summary>Phan phoi HbA1c dai thao duong</summary>
    [HttpGet("charts/diabetes-hba1c")]
    [RequirePermission("dashboard.read")]
    public async Task<IActionResult> GetDiabetesHba1c(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var from = today.AddDays(-90);
        var result = await _mediator.Send(new GetDiabetesCohortQuery(from, today), ct);
        var series = result.Buckets.Select(b => new ChartDataPoint(b.Label, b.PatientCount)).ToList();
        return Ok(new { data = new { series } });
    }

    /// <summary>Hoat dong gan day (luot kham, thu tien, ke don, BN moi, KQ XN)</summary>
    [HttpGet("recent-activity")]
    [RequirePermission("dashboard.read")]
    public async Task<IActionResult> GetRecentActivity([FromQuery] int limit = 12, CancellationToken ct = default)
    {
        var result = await _mediator.Send(new GetRecentActivityQuery(limit), ct);
        return Ok(new { data = result });
    }

    /// <summary>Danh sach canh bao hoat dong</summary>
    [HttpGet("alerts")]
    [RequirePermission("dashboard.read")]
    public async Task<IActionResult> GetAlerts(
        [FromQuery] string? severity,
        [FromQuery] string? type,
        CancellationToken ct = default)
    {
        var result = await _mediator.Send(new GetAlertsQuery(severity, type), ct);
        return Ok(new { data = result });
    }

    /// <summary>US-6.1 - Bang xep hang chi nhanh (BR-90..96). Pham vi tu dong theo S1/S2/S3
    /// (IBranchProvider), KHONG duoc client truyen branch tuy y.
    /// BM-10 (Lark Bug-Feedback): truoc day dung chung "dashboard.read" voi cac widget
    /// tong quan trang chu (overview/charts/alerts) - permission nay duoc cap rong cho
    /// MOI role (ke ca ky_thuat_vien) nen KTV vao duoc trang xep hang doanh thu chi nhanh
    /// du khong thuoc pham vi cong viec. Doi sang "report.read" (dung nhu cac endpoint
    /// bao cao khac trong ReportsController) - ky_thuat_vien khong duoc cap quyen nay.
    /// BM-01 (tiep, Lark 2026-09-16): "report.read" van la CHUA du - role le_tan cung
    /// duoc cap report.read (de xem BAO CAO DOANH THU NGAY theo dung pham vi BM-01) nen
    /// vo tinh lai vao duoc trang xep hang chi nhanh (du lieu XUYEN CHI NHANH, ngoai pham
    /// vi 1 le tan tai 1 chi nhanh). Doi tiep sang "branch.group_view" - permission co san
    /// danh rieng cho nhu cau "xem du lieu xuyen chi nhanh trong cung nhom/khu vuc"
    /// (migration 9150), hien chi cap cho admin + ke_toan, KHONG cap le_tan/ky_thuat_vien.</summary>
    [HttpGet("branch-ranking")]
    [RequirePermission("branch.group_view")]
    public async Task<IActionResult> GetBranchRanking(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct = default)
    {
        var (f, t) = ResolveDateRange(from, to);
        var result = await _mediator.Send(new GetBranchRankingQuery(f, t), ct);
        return Ok(new { data = result.Value!.Items, meta = result.Value!.Meta });
    }

    /// <summary>AC-6.1.2 - drill-down xep hang chi nhanh xuong danh sach bac si cua 1 chi nhanh.
    /// BM-10/BM-01 (tiep): cung nhom voi branch-ranking, doi sang "branch.group_view"
    /// (xem ghi chu tren) - "report.read" van bi le_tan giu chung nen chua du chan.</summary>
    [HttpGet("branch/{branchId:int}/detail")]
    [RequirePermission("branch.group_view")]
    public async Task<IActionResult> GetBranchDetail(
        int branchId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct = default)
    {
        var (f, t) = ResolveDateRange(from, to);
        var result = await _mediator.Send(new GetBranchDetailQuery(branchId, f, t), ct);
        if (!result.IsSuccess)
        {
            var status = result.ErrorCode == ChainDashboardErrors.BranchAccessDenied
                ? StatusCodes.Status403Forbidden : StatusCodes.Status422UnprocessableEntity;
            return new ObjectResult(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } }) { StatusCode = status };
        }
        return Ok(new { data = result.Value });
    }

    private static (DateOnly From, DateOnly To) ResolveDateRange(DateOnly? from, DateOnly? to)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        return (from ?? today.AddDays(-29), to ?? today);
    }
}
