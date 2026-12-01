namespace ProDiabHis.Application.Common;

/// <summary>
/// Nem khi ghi du lieu co chi nhanh trong che do "Tat ca chi nhanh" (khong chon chi nhanh cu the).
/// ErrorHandlingMiddleware tra HTTP 400 voi code BRANCH_REQUIRED_FOR_WRITE.
/// </summary>
public class BranchRequiredException : Exception
{
    public const string Code = "BRANCH_REQUIRED_FOR_WRITE";
    public const string DefaultMessage = "Vui lòng chọn một chi nhánh cụ thể để thực hiện thao tác này";

    public string ErrorCode => Code;

    public BranchRequiredException() : base(DefaultMessage) { }
}
