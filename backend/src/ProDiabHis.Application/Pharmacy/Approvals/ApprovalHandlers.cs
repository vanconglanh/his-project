using System.Data;
using Dapper;
using MediatR;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.Pharmacy.Approvals;

public record ListApprovalsQuery(string? DocType, string? Status, int Page, int PageSize) : IRequest<Result<PagedResult<ApprovalListItemDto>>>;
public record GetApprovalDetailQuery(string Id) : IRequest<Result<ApprovalDetailDto>>;
/// <summary>Action: approve | override | reject.</summary>
public record DecideApprovalCommand(string Id, string Action, ApprovalDecisionRequest Request) : IRequest<Result<ApprovalDetailDto>>;

internal static class ApprovalQueries
{
    public const string Select = @"
        SELECT id, doc_type, doc_id, doc_no, warehouse_label, maker_id, maker_name, status, submitted_at,
               decided_by_name, decided_at, is_override, reject_reason
        FROM diab_his_pha_approval_requests";

    public static ApprovalListItemDto Map(dynamic r, string? userId, DateTime nowUtc)
    {
        DateTime submitted = DateTime.SpecifyKind((DateTime)r.submitted_at, DateTimeKind.Utc);
        string status = r.status;
        string docType = r.doc_type;
        string? makerId = r.maker_id;
        var isMine = ApprovalRules.IsSameUser(makerId, userId);
        var pending = status == ApprovalStatus.Pending;
        var overdue = pending && ApprovalRules.IsOverdue(submitted, nowUtc);
        return new ApprovalListItemDto((string)r.id, docType, ApprovalDocTypes.Label(docType), (string)r.doc_id, (string?)r.doc_no,
            (string?)r.warehouse_label, (string?)r.maker_name, status, submitted, ApprovalRules.FormatWaiting(nowUtc - submitted),
            overdue, isMine, pending && !isMine, overdue && !isMine, (string?)r.decided_by_name, (DateTime?)r.decided_at,
            Convert.ToInt32(r.is_override) == 1, (string?)r.reject_reason);
    }
}

/// <summary>Hang cho duyet (K-207): PO, GRN, chuyen kho, dieu chinh ton chung mot danh sach, xep theo thoi gian cho.
/// "Qua 1 ngay" tinh luc doc (chua co ha tang background job).</summary>
public class ListApprovalsHandler : IRequestHandler<ListApprovalsQuery, Result<PagedResult<ApprovalListItemDto>>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public ListApprovalsHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public async Task<Result<PagedResult<ApprovalListItemDto>>> Handle(ListApprovalsQuery q, CancellationToken ct)
    {
        using var conn = (IDbConnection)_db.CreateConnection();
        var tenantId = _user.TenantId!.Value;
        var status = string.IsNullOrWhiteSpace(q.Status) ? ApprovalStatus.Pending : q.Status.ToUpperInvariant();
        var where = "tenant_id = @tenantId" + (status == "ALL" ? "" : " AND status = @status")
                    + (string.IsNullOrWhiteSpace(q.DocType) ? "" : " AND doc_type = @docType");
        var prm = new { tenantId, status, docType = q.DocType, limit = q.PageSize, offset = (Math.Max(1, q.Page) - 1) * q.PageSize };
        var total = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM diab_his_pha_approval_requests WHERE {where}", prm);
        var order = status == ApprovalStatus.Pending ? "submitted_at ASC" : "COALESCE(decided_at, submitted_at) DESC";
        var rows = await conn.QueryAsync<dynamic>($"{ApprovalQueries.Select} WHERE {where} ORDER BY {order} LIMIT @limit OFFSET @offset", prm);
        var userId = _user.UserId?.ToString();
        var now = DateTime.UtcNow;
        var items = rows.Select(r => (ApprovalListItemDto)ApprovalQueries.Map(r, userId, now)).ToList();
        return Result<PagedResult<ApprovalListItemDto>>.Success(new PagedResult<ApprovalListItemDto>(items, q.Page, q.PageSize, total));
    }
}

public class GetApprovalDetailHandler : IRequestHandler<GetApprovalDetailQuery, Result<ApprovalDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    public GetApprovalDetailHandler(IDapperConnectionFactory db, ICurrentUser user) { _db = db; _user = user; }

    public Task<Result<ApprovalDetailDto>> Handle(GetApprovalDetailQuery q, CancellationToken ct) =>
        LoadAsync(_db, _user, q.Id);

    public static async Task<Result<ApprovalDetailDto>> LoadAsync(IDapperConnectionFactory db, ICurrentUser user, string id)
    {
        using var conn = (IDbConnection)db.CreateConnection();
        var tenantId = user.TenantId!.Value;
        var r = await conn.QueryFirstOrDefaultAsync<dynamic>($"{ApprovalQueries.Select} WHERE id = @id AND tenant_id = @tenantId", new { id, tenantId });
        if (r == null) return Result<ApprovalDetailDto>.Failure(ApprovalErrors.NotFound, "Không tìm thấy yêu cầu duyệt");
        ApprovalListItemDto item = ApprovalQueries.Map(r, user.UserId?.ToString(), DateTime.UtcNow);
        var doc = ApprovalEngine.Get(item.DocType);
        var impact = doc == null ? Array.Empty<StockImpactLine>() : await doc.GetImpactAsync(conn, tenantId, item.DocId);
        var history = await PurchasingShared.HistoryAsync(conn, tenantId, item.DocType, item.DocId);
        return Result<ApprovalDetailDto>.Success(new ApprovalDetailDto(item, impact, impact.Sum(i => i.Quantity), history));
    }
}

public class DecideApprovalHandler : IRequestHandler<DecideApprovalCommand, Result<ApprovalDetailDto>>
{
    private readonly IDapperConnectionFactory _db;
    private readonly ICurrentUser _user;
    private readonly ICucQldLienThong _cucQld;
    private readonly IAuditService _audit;

    public DecideApprovalHandler(IDapperConnectionFactory db, ICurrentUser user, ICucQldLienThong cucQld, IAuditService audit)
    { _db = db; _user = user; _cucQld = cucQld; _audit = audit; }

    public async Task<Result<ApprovalDetailDto>> Handle(DecideApprovalCommand cmd, CancellationToken ct)
    {
        var approve = cmd.Action is "approve" or "override";
        var isOverride = cmd.Action == "override";
        if (approve && !cmd.Request.Confirmed)
            return Result<ApprovalDetailDto>.Failure(ApprovalErrors.ConfirmRequired, "Xác nhận đã đối chiếu phiếu trước khi duyệt");
        var userId = _user.UserId?.ToString() ?? "";
        Result<string> decided;
        using (var conn = (IDbConnection)_db.CreateConnection())
        {
            decided = await ApprovalEngine.DecideAsync(conn, _user.TenantId!.Value, cmd.Id, userId, approve, isOverride, cmd.Request.Reason);
        }
        if (!decided.IsSuccess) return Result<ApprovalDetailDto>.Failure(decided.ErrorCode!, decided.ErrorMessage!);

        var detail = await GetApprovalDetailHandler.LoadAsync(_db, _user, cmd.Id);
        if (detail.IsSuccess)
        {
            var req = detail.Value!.Request;
            await _audit.LogAsync(isOverride ? "WAREHOUSE_APPROVAL_OVERRIDE" : approve ? "WAREHOUSE_APPROVAL_APPROVE" : "WAREHOUSE_APPROVAL_REJECT",
                req.DocType, req.DocId, new { request_id = cmd.Id, req.DocNo, reason = cmd.Request.Reason }, ct);
            if (approve && req.DocType == ApprovalDocTypes.Grn && Guid.TryParse(req.DocId, out var grnGuid))
                await _cucQld.ReportImportAsync(grnGuid, ct);
        }
        return detail;
    }
}
