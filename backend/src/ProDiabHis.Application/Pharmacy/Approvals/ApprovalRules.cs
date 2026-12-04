namespace ProDiabHis.Application.Pharmacy.Approvals;

/// <summary>Loai phieu dung chung engine duyet (K-201): PO, GRN, chuyen kho, dieu chinh ton.</summary>
public static class ApprovalDocTypes
{
    public const string PurchaseOrder = "PO";
    public const string Grn = "GRN";
    public const string Transfer = "TRANSFER";
    public const string Adjustment = "ADJUSTMENT";

    public static readonly IReadOnlyList<string> All = new[] { PurchaseOrder, Grn, Transfer, Adjustment };

    public static string Label(string docType) => docType switch
    {
        PurchaseOrder => "Đơn đặt hàng (PO)",
        Grn => "Nhập kho (GRN)",
        Transfer => "Chuyển kho",
        Adjustment => "Điều chỉnh tồn",
        _ => docType,
    };
}

public static class ApprovalStatus
{
    public const string Pending = "PENDING";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
    public const string Cancelled = "CANCELLED";
}

public static class ApprovalErrors
{
    public const string NotFound = "APPROVAL_NOT_FOUND";
    public const string AlreadyDecided = "APPROVAL_ALREADY_DECIDED";
    public const string SelfApproval = "SELF_APPROVAL_NOT_ALLOWED";
    public const string ReasonRequired = "REJECT_REASON_REQUIRED";
    public const string OverrideNotDue = "APPROVAL_OVERRIDE_NOT_DUE";
    public const string ConfirmRequired = "APPROVAL_CONFIRM_REQUIRED";
    public const string AlreadyPending = "APPROVAL_ALREADY_PENDING";
    public const string InvalidState = "DOCUMENT_INVALID_STATE";
}

/// <summary>Ket qua kiem tra quy tac duyet (thuan, khong cham DB) — de unit test.</summary>
public record ApprovalCheck(bool Ok, string? ErrorCode = null, string? Message = null)
{
    public static readonly ApprovalCheck Pass = new(true);
    public static ApprovalCheck Fail(string code, string message) => new(false, code, message);
}

/// <summary>
/// Quy tac engine duyet (K-201, K-207, K-208). Kiem o server, khong chi an nut tren UI:
/// nguoi lap khong tu duyet (ke ca duyet thay); tu choi bat buoc ly do; chi phieu Cho duyet moi duyet/tu choi duoc
/// (duyet lan 2 tra loi, khong ghi lan 2); duyet thay chi khi cho qua 1 ngay.
/// </summary>
public static class ApprovalRules
{
    public static readonly TimeSpan EscalateAfter = TimeSpan.FromDays(1);

    public static bool IsOverdue(DateTime submittedAtUtc, DateTime nowUtc) => nowUtc - submittedAtUtc >= EscalateAfter;

    public static DateTime DueAt(DateTime submittedAtUtc) => submittedAtUtc + EscalateAfter;

    public static bool IsSameUser(string? makerId, string? userId) =>
        !string.IsNullOrWhiteSpace(makerId) && !string.IsNullOrWhiteSpace(userId)
        && string.Equals(makerId.Trim(), userId.Trim(), StringComparison.OrdinalIgnoreCase);

    public static ApprovalCheck CanApprove(string status, string? makerId, string? approverId, bool isOverride,
        DateTime submittedAtUtc, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(approverId))
            return ApprovalCheck.Fail(ApprovalErrors.SelfApproval, "Không xác định được người duyệt");
        if (!string.Equals(status, ApprovalStatus.Pending, StringComparison.OrdinalIgnoreCase))
            return ApprovalCheck.Fail(ApprovalErrors.AlreadyDecided, "Phiếu không còn ở trạng thái Chờ duyệt (có thể đã được người khác xử lý)");
        if (IsSameUser(makerId, approverId))
            return ApprovalCheck.Fail(ApprovalErrors.SelfApproval, "Người lập không được tự duyệt phiếu của mình");
        if (isOverride && !IsOverdue(submittedAtUtc, nowUtc))
            return ApprovalCheck.Fail(ApprovalErrors.OverrideNotDue, "Chỉ duyệt thay khi phiếu chờ kế toán quá 1 ngày");
        return ApprovalCheck.Pass;
    }

    public static ApprovalCheck CanReject(string status, string? makerId, string? userId, string? reason)
    {
        if (!string.Equals(status, ApprovalStatus.Pending, StringComparison.OrdinalIgnoreCase))
            return ApprovalCheck.Fail(ApprovalErrors.AlreadyDecided, "Phiếu không còn ở trạng thái Chờ duyệt");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 3)
            return ApprovalCheck.Fail(ApprovalErrors.ReasonRequired, "Từ chối bắt buộc ghi lý do");
        if (IsSameUser(makerId, userId))
            return ApprovalCheck.Fail(ApprovalErrors.SelfApproval, "Người lập không tự từ chối phiếu của mình; hãy thu hồi về Dự thảo");
        return ApprovalCheck.Pass;
    }

    /// <summary>Hien thi "1 ngay 3 gio", "4 gio", "30 phut".</summary>
    public static string FormatWaiting(TimeSpan span)
    {
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        if (span.TotalDays >= 1) return span.Hours > 0 ? $"{(int)span.TotalDays} ngày {span.Hours} giờ" : $"{(int)span.TotalDays} ngày";
        if (span.TotalHours >= 1) return $"{(int)span.TotalHours} giờ";
        return $"{Math.Max(1, (int)span.TotalMinutes)} phút";
    }
}
