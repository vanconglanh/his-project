using System.Globalization;
using ProDiabHis.Application.Common;
using ProDiabHis.Domain.Entities;

namespace ProDiabHis.Application.CLS;

/// <summary>Quy tac thuan cua bang chi dinh, tach rieng de unit test.</summary>
public static class ClsOrderSheetRules
{
    public const int MaxQuantity = 99;
    public const string FollowUpOffMessage = "Hẹn tái khám đang tắt. Bật Hẹn tái khám ở tab Tái khám trước.";

    /// <summary>Ly do khong duoc sua/xoa; null = sua duoc.</summary>
    public static string? LockReason(string orderStatus, bool hasResult, string? roundStatus, string? paymentStatus)
    {
        if (hasResult) return "Dịch vụ đã có kết quả";
        if (orderStatus != LabOrderStatus.Ordered) return "Dịch vụ đã hoặc đang thực hiện";
        if (roundStatus is null) return null; // chi dinh chua gom dot
        if (paymentStatus == ClsRoundPaymentStatus.Paid) return "Dịch vụ đã thu tiền";
        if (paymentStatus == ClsRoundPaymentStatus.Waived) return "Đợt chỉ định đã miễn phí";
        if (roundStatus != ClsRoundStatus.Open) return "Đợt chỉ định đã chốt";
        return null;
    }

    public static bool CanReuseRound(string status, string paymentStatus)
        => status == ClsRoundStatus.Open && paymentStatus == ClsRoundPaymentStatus.Unpaid;

    public static Result ValidatePlan(SheetPlanRequest plan, bool followUpEnabled, DateOnly today)
    {
        if (plan.Mode == PlannedServiceMode.FollowUp)
            return followUpEnabled
                ? Result.Success()
                : Result.Failure("FOLLOW_UP_DISABLED", FollowUpOffMessage);
        if (plan.Mode != PlannedServiceMode.Date)
            return Result.Failure("VALIDATION_ERROR", "Cách chỉ định trước không hợp lệ");
        if (plan.Date is null)
            return Result.Failure("VALIDATION_ERROR", "Chọn ngày thực hiện");
        if (plan.Date <= today)
            return Result.Failure("VALIDATION_ERROR", "Ngày thực hiện phải sau hôm nay");
        return Result.Success();
    }

    public static bool IsQuantityValid(int q) => q is >= 1 and <= MaxQuantity;

    public static (string Key, string Name) Group(string kind, string? modality)
    {
        if (kind == ClsOrderKind.Lab) return ("LAB", "Xét nghiệm");
        return ClsSlipGroups.FromModality(modality) switch
        {
            "XRAY" => ("XRAY", "X-quang"),
            "ECG" => ("ECG", "Điện tim"),
            _ => ("IMAGING", "Chẩn đoán hình ảnh"),
        };
    }

    /// <summary>So khop ten dich vu cua goi voi danh muc CLS: bo khoang trang thua, khong phan biet hoa thuong.</summary>
    public static string NormalizeName(string s)
        => string.Join(' ', s.Normalize().ToLower(CultureInfo.GetCultureInfo("vi-VN"))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
