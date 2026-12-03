using System.Data;
using Dapper;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Application.Pharmacy.Approvals;

/// <summary>Dong tac dong ton khi duyet (hien trong hop thoai Duyet, K-207).</summary>
public record StockImpactLine(string WarehouseCode, string DrugId, string? DrugName, string? LotNo, DateOnly? ExpiryDate, decimal Quantity, string? Unit);

/// <summary>
/// Mot loai phieu cam vao engine duyet: doi trang thai phieu goc khi duyet/tu choi va ghi ton (neu co)
/// trong CUNG giao dich voi viec chot yeu cau duyet.
/// </summary>
public interface IApprovalDocument
{
    string DocType { get; }
    Task ApplyApprovedAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string docId, string approverId);
    Task ApplyRejectedAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string docId, string reason);
    Task<IReadOnlyList<StockImpactLine>> GetImpactAsync(IDbConnection conn, int tenantId, string docId);
}

public static class ApprovalEngine
{
    private static readonly Dictionary<string, IApprovalDocument> Documents = new(StringComparer.OrdinalIgnoreCase);

    public static void Register(IApprovalDocument doc) => Documents[doc.DocType] = doc;

    static ApprovalEngine()
    {
        Register(new PurchaseOrderApprovalDocument());
        Register(new GrnApprovalDocument());
        Register(new TransferApprovalDocument());
        Register(new StocktakeApprovalDocument());
    }

    public static IApprovalDocument? Get(string docType) => Documents.TryGetValue(docType, out var d) ? d : null;

    public static async Task<string?> UserNameAsync(IDbConnection conn, string? userId, IDbTransaction? tx = null)
    {
        if (string.IsNullOrWhiteSpace(userId)) return null;
        return await conn.ExecuteScalarAsync<string?>("SELECT full_name FROM diab_his_sec_users WHERE id = @userId", new { userId }, tx);
    }

    /// <summary>
    /// Gui duyet: tao mot yeu cau Cho duyet cho phieu (moi phieu chi mot yeu cau Cho duyet tai mot thoi diem) + ghi nhat ky.
    /// Phieu goc doi trang thai do handler goi (cung giao dich).
    /// </summary>
    public static async Task<string> SubmitAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string docType, string docId,
        string docNo, int? warehouseId, string? warehouseLabel, string makerId)
    {
        var pending = await conn.ExecuteScalarAsync<int>(
            @"SELECT COUNT(*) FROM diab_his_pha_approval_requests
              WHERE tenant_id = @tenantId AND doc_type = @docType AND doc_id = @docId AND status = 'PENDING' FOR UPDATE",
            new { tenantId, docType, docId }, tx);
        if (pending > 0) throw new StockLedgerException(ApprovalErrors.AlreadyPending, "Phiếu đang chờ duyệt");

        var id = Guid.NewGuid().ToString();
        var now = DateTime.UtcNow;
        var makerName = await UserNameAsync(conn, makerId, tx);
        await conn.ExecuteAsync(
            @"INSERT INTO diab_his_pha_approval_requests
                (id, tenant_id, doc_type, doc_id, doc_no, warehouse_id, warehouse_label, maker_id, maker_name, status, submitted_at, due_at, created_at, updated_at)
              VALUES (@id, @tenantId, @docType, @docId, @docNo, @warehouseId, @warehouseLabel, @makerId, @makerName, 'PENDING', @now, @due, NOW(), NOW())",
            new { id, tenantId, docType, docId, docNo, warehouseId, warehouseLabel, makerId, makerName, now, due = ApprovalRules.DueAt(now) }, tx);
        await LogAsync(conn, tx, tenantId, id, docType, docId, "SUBMIT", makerId, makerName, null, "DRAFT", "PENDING");
        return id;
    }

    /// <summary>Thu hoi ve Du thao (nguoi lap) — huy yeu cau Cho duyet.</summary>
    public static async Task CancelPendingAsync(IDbConnection conn, IDbTransaction tx, int tenantId, string docType, string docId, string userId)
    {
        var reqId = await conn.ExecuteScalarAsync<string?>(
            "SELECT id FROM diab_his_pha_approval_requests WHERE tenant_id = @tenantId AND doc_type = @docType AND doc_id = @docId AND status = 'PENDING' FOR UPDATE",
            new { tenantId, docType, docId }, tx);
        if (reqId == null) return;
        await conn.ExecuteAsync(
            "UPDATE diab_his_pha_approval_requests SET status = 'CANCELLED', updated_at = NOW() WHERE id = @reqId AND tenant_id = @tenantId AND status = 'PENDING'",
            new { reqId, tenantId }, tx);
        await LogAsync(conn, tx, tenantId, reqId, docType, docId, "RECALL", userId, await UserNameAsync(conn, userId, tx), null, "PENDING", "DRAFT");
    }

    public static Task LogAsync(IDbConnection conn, IDbTransaction? tx, int tenantId, string? requestId, string docType, string docId,
        string action, string? actorId, string? actorName, string? reason, string? before, string? after) =>
        conn.ExecuteAsync(
            @"INSERT INTO diab_his_pha_approval_logs (tenant_id, request_id, doc_type, doc_id, action, actor_id, actor_name, reason, before_status, after_status, created_at)
              VALUES (@tenantId, @requestId, @docType, @docId, @action, @actorId, @actorName, @reason, @before, @after, NOW())",
            new { tenantId, requestId, docType, docId, action, actorId, actorName, reason, before, after }, tx);

    /// <summary>
    /// Duyet / duyet thay: khoa yeu cau, kiem quy tac, chot yeu cau co dieu kien (status = PENDING) roi ap dung phieu goc
    /// trong mot giao dich. Duyet lan hai bi chan boi trang thai + khoa dong, nen khong ghi ton lan hai.
    /// </summary>
    public static async Task<Result<string>> DecideAsync(IDbConnection conn, int tenantId, string requestId, string userId,
        bool approve, bool isOverride, string? reason)
    {
        if (conn.State != ConnectionState.Open) conn.Open();
        using var tx = conn.BeginTransaction();
        try
        {
            var req = await conn.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT id, doc_type, doc_id, status, maker_id, submitted_at FROM diab_his_pha_approval_requests WHERE id = @requestId AND tenant_id = @tenantId FOR UPDATE",
                new { requestId, tenantId }, tx);
            if (req == null) { tx.Rollback(); return Result<string>.Failure(ApprovalErrors.NotFound, "Không tìm thấy yêu cầu duyệt"); }

            string status = req.status, docType = req.doc_type, docId = req.doc_id;
            string? makerId = req.maker_id;
            DateTime submittedAt = DateTime.SpecifyKind((DateTime)req.submitted_at, DateTimeKind.Utc);
            var check = approve
                ? ApprovalRules.CanApprove(status, makerId, userId, isOverride, submittedAt, DateTime.UtcNow)
                : ApprovalRules.CanReject(status, makerId, userId, reason);
            if (!check.Ok) { tx.Rollback(); return Result<string>.Failure(check.ErrorCode!, check.Message!); }

            var doc = Get(docType);
            if (doc == null) { tx.Rollback(); return Result<string>.Failure(ApprovalErrors.InvalidState, "Loại phiếu chưa hỗ trợ duyệt"); }

            var newStatus = approve ? ApprovalStatus.Approved : ApprovalStatus.Rejected;
            var userName = await UserNameAsync(conn, userId, tx);
            var rows = await conn.ExecuteAsync(
                @"UPDATE diab_his_pha_approval_requests
                  SET status = @newStatus, decided_by = @userId, decided_by_name = @userName, decided_at = UTC_TIMESTAMP(),
                      reject_reason = @reason, is_override = @isOverride,
                      escalated_at = CASE WHEN @isOverride = 1 AND escalated_at IS NULL THEN UTC_TIMESTAMP() ELSE escalated_at END,
                      updated_at = NOW()
                  WHERE id = @requestId AND tenant_id = @tenantId AND status = 'PENDING'",
                new { newStatus, userId, userName, reason = approve ? null : reason!.Trim(), isOverride = isOverride ? 1 : 0, requestId, tenantId }, tx);
            if (rows != 1) { tx.Rollback(); return Result<string>.Failure(ApprovalErrors.AlreadyDecided, "Phiếu đã được người khác xử lý"); }

            if (approve) await doc.ApplyApprovedAsync(conn, tx, tenantId, docId, userId);
            else await doc.ApplyRejectedAsync(conn, tx, tenantId, docId, reason!.Trim());

            await LogAsync(conn, tx, tenantId, requestId, docType, docId,
                approve ? (isOverride ? "OVERRIDE_APPROVE" : "APPROVE") : "REJECT",
                userId, userName, approve ? null : reason!.Trim(), "PENDING", approve ? "APPROVED" : "DRAFT");
            tx.Commit();
            return Result<string>.Success(newStatus);
        }
        catch (StockLedgerException ex)
        {
            tx.Rollback();
            return Result<string>.Failure(ex.Code, ex.Message);
        }
    }
}
