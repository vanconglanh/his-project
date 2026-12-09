namespace ProDiabHis.Application.BranchAdmin;

/// <summary>Quy tac luu bang Danh muc va gia chi nhanh (Figma 660-216, UAT R4 BUG-4).</summary>
public static class BranchCatalogRules
{
    public const int MaxItems = 1000;

    /// <summary>Tra ve thong bao loi (tieng Viet) hoac null neu hop le.</summary>
    public static string? Validate(IReadOnlyCollection<SaveCatalogItem> items)
    {
        if (items.Count > MaxItems) return $"Mỗi lần lưu tối đa {MaxItems} hàng.";
        if (items.Any(i => string.IsNullOrWhiteSpace(i.DrugId))) return "Thiếu mã hàng hoá.";
        if (items.Any(i => i.BranchPrice < 0m)) return "Giá chi nhánh không được âm.";
        if (items.GroupBy(i => i.DrugId).Any(g => g.Count() > 1)) return "Một hàng hoá chỉ được sửa một lần mỗi lần lưu.";
        return null;
    }

    /// <summary>
    /// Dong gia rieng can ghi. null = ve gia chuan (khong ghi). Ban + gia trong/bang gia chuan => gia chuan.
    /// Khong ban => ghi is_active = 0 (gia = gia nhap hoac gia chuan).
    /// </summary>
    public static (decimal Price, bool IsActive)? ToOverride(decimal? branchPrice, bool sold, decimal standardPrice)
    {
        if (!sold) return (branchPrice ?? standardPrice, false);
        if (branchPrice == null || branchPrice.Value == standardPrice) return null;
        return (branchPrice.Value, true);
    }
}

/// <summary>Quy tac thuan cho man 01.1 Tong quan phap nhan (Figma 657-4).</summary>
public static class OverviewRules
{
    /// <summary>So phieu chuyen kho cho duyet co chi nhanh di HOAC den la <paramref name="branchId"/> (moi phieu dem 1 lan).</summary>
    public static int CountPendingForBranch(int branchId, IEnumerable<(int? From, int? To)> transfers)
        => transfers.Count(t => t.From == branchId || t.To == branchId);
}

/// <summary>
/// Quy tac vong doi chi nhanh (Figma 659-26 / 659-170 / 741-97 / 741-163, dac ta dev "Vong doi chi nhanh").
/// Logic thuan, khong truy cap DB — handler va unit test cung goi.
/// Chuan bi (DRAFT/CONFIGURING/READY_CHECK) -> Dang hoat dong (ACTIVE) -> Tam ngung (SUSPENDED) / Da dong (CLOSED).
/// </summary>
public static class BranchLifecycleRules
{
    public const string Close = "close";
    public const string Suspend = "suspend";
    public const string Reopen = "reopen";

    public static bool IsValidAction(string? action)
        => action is Close or Suspend or Reopen;

    public static bool IsPreparing(string? status)
        => status is "DRAFT" or "CONFIGURING" or "READY_CHECK";

    /// <summary>
    /// Kich hoat go-live (POST /branches/{id}/activate) chi cho chi nhanh dang Chuan bi (review r1 M1).
    /// status null (du lieu cu) / ACTIVE (goi lai, idempotent) -> giu hanh vi cu (cho phep).
    /// </summary>
    public static (string Code, string Message)? CheckActivate(string? status)
    {
        if (status is null or "ACTIVE" || IsPreparing(status)) return null;
        return status switch
        {
            "CLOSED" => ("BRANCH_CLOSED_CANNOT_REOPEN", "Chi nhánh đã đóng không mở lại được."),
            "SUSPENDED" => ("BRANCH_INVALID_TRANSITION", "Chi nhánh đang tạm ngưng — dùng thao tác Mở lại."),
            _ => ("BRANCH_INVALID_TRANSITION", "Trạng thái chi nhánh không cho phép kích hoạt.")
        };
    }

    /// <summary>
    /// PATCH /branches/{id}/status (bat/tat is_active) khong duoc dung cho chi nhanh Da dong / Tam ngung —
    /// phai qua close/suspend/reopen de tranh lech status va is_active (review r1 M1).
    /// </summary>
    public static (string Code, string Message)? CheckSetActiveFlag(string? status, bool isActive)
        => !isActive ? null : status switch
        {
            "CLOSED" => ("BRANCH_CLOSED_CANNOT_REOPEN", "Chi nhánh đã đóng không mở lại được."),
            "SUSPENDED" => ("BRANCH_INVALID_TRANSITION", "Chi nhánh đang tạm ngưng — dùng thao tác Mở lại hoặc Đóng."),
            _ => null
        };

    /// <summary>Kiem tra chuyen trang thai. Tra ve (ma loi, thong bao) hoac null neu hop le.</summary>
    public static (string Code, string Message)? CheckTransition(string? currentStatus, string action, bool isDefault)
    {
        if (!IsValidAction(action))
            return ("VALIDATION_ERROR", "Thao tác không hợp lệ (close, suspend hoặc reopen).");

        if (currentStatus == "CLOSED")
            return action == Reopen
                ? ("BRANCH_CLOSED_CANNOT_REOPEN", "Chi nhánh đã đóng không mở lại được. Chỉ chi nhánh tạm ngưng mới mở lại được.")
                : ("BRANCH_INVALID_TRANSITION", "Chi nhánh đã đóng.");

        if (action == Reopen)
            return currentStatus == "SUSPENDED"
                ? null
                : ("BRANCH_INVALID_TRANSITION", "Chỉ mở lại được chi nhánh đang tạm ngưng.");

        // Tam ngung / dong
        if (isDefault)
            return ("BRANCH_IS_DEFAULT", "Không thể tạm ngưng hoặc đóng chi nhánh mặc định.");
        if (action == Suspend && currentStatus != "ACTIVE")
            return ("BRANCH_INVALID_TRANSITION", "Chỉ tạm ngưng được chi nhánh đang hoạt động.");
        if (action == Close && currentStatus != "ACTIVE" && currentStatus != "SUSPENDED")
            return ("BRANCH_INVALID_TRANSITION", "Chỉ đóng được chi nhánh đang hoạt động hoặc tạm ngưng.");
        return null;
    }

    public static string TargetStatus(string action) => action switch
    {
        Close => "CLOSED",
        Suspend => "SUSPENDED",
        _ => "ACTIVE"
    };

    public static string Title(string action, string branchCode, bool canProceed) => action switch
    {
        Close => canProceed ? $"Đóng chi nhánh {branchCode}" : $"Chưa đóng được chi nhánh {branchCode}",
        Suspend => canProceed ? $"Tạm ngưng chi nhánh {branchCode}" : $"Chưa tạm ngưng được chi nhánh {branchCode}",
        _ => $"Mở lại chi nhánh {branchCode}"
    };

    /// <summary>Danh sach dieu kien theo hanh dong. Dong/tam ngung: 6 dieu kien; mo lai: 2 dieu kien.</summary>
    public static List<LifecycleItemDto> BuildItems(string action, BranchLifecycleCounts c)
    {
        if (action == Reopen)
        {
            var wh = string.IsNullOrWhiteSpace(c.WarehouseCode) ? "Kho chi nhánh" : c.WarehouseCode!;
            return new List<LifecycleItemDto>
            {
                new() { Key = "warehouse_active", Label = $"{wh} còn hoạt động", Passed = c.WarehouseActive, Count = c.WarehouseActive ? 1 : 0,
                        Detail = c.WarehouseActive ? "Kho còn hoạt động" : "Kho chi nhánh đã ngưng hoặc không tồn tại" },
                new() { Key = "staff", Label = "Nhân sự được gán", Passed = c.StaffCount > 0, Count = c.StaffCount,
                        Detail = c.StaffCount > 0 ? $"{c.StaffCount} người, không đổi" : "Chưa có nhân sự nào được gán" },
            };
        }

        var whCode = string.IsNullOrWhiteSpace(c.WarehouseCode) ? "Kho chi nhánh" : c.WarehouseCode!;
        return new List<LifecycleItemDto>
        {
            new() { Key = "open_shifts", Label = "Ca đang mở", Passed = c.OpenShifts == 0, Count = c.OpenShifts,
                    Detail = c.OpenShifts == 0 ? "Không còn ca mở" : $"{c.OpenShifts} ca đang mở" },
            new() { Key = "stock", Label = "Tồn kho khác 0", Passed = c.StockLines == 0, Count = c.StockLines,
                    Detail = c.StockLines == 0 ? "Tồn kho bằng 0" : $"{whCode}: {c.StockLines} mặt hàng còn tồn" },
            new() { Key = "transfers", Label = "Phiếu chuyển kho đang chuyển", Passed = c.TransfersInTransit == 0, Count = c.TransfersInTransit,
                    Detail = c.TransfersInTransit == 0 ? "Không có phiếu đang chuyển" : $"{c.TransfersInTransit} phiếu" },
            new() { Key = "draft_invoices", Label = "Hoá đơn Nháp", Passed = c.DraftInvoices == 0, Count = c.DraftInvoices,
                    Detail = c.DraftInvoices == 0 ? "Không có hoá đơn nháp" : $"{c.DraftInvoices} hoá đơn" },
            new() { Key = "debts", Label = "Công nợ chưa xử lý", Passed = c.UnsettledDebts == 0, Count = c.UnsettledDebts,
                    Detail = c.UnsettledDebts == 0 ? "Không có công nợ chưa xử lý" : $"{c.UnsettledDebts} hoá đơn" },
            new() { Key = "appointments", Label = "Lịch hẹn tương lai", Passed = c.FutureAppointments == 0, Count = c.FutureAppointments,
                    Detail = c.FutureAppointments == 0 ? "Không có lịch hẹn tương lai" : $"{c.FutureAppointments} lịch hẹn" },
        };
    }

    /// <summary>3 dieu kien chuyen Chuan bi -> Dang hoat dong (Figma 741-406).</summary>
    public static List<LifecycleItemDto> BuildActivationItems(ActivationCounts c) => new()
    {
        new() { Key = "warehouse", Label = "Có kho chi nhánh", Passed = c.HasWarehouse, Count = c.HasWarehouse ? 1 : 0,
                Detail = c.HasWarehouse ? $"{c.WarehouseCode} (tự tạo khi lưu)" : "Chưa có kho chi nhánh" },
        new() { Key = "catalog", Label = "Có bản cấu hình danh mục", Passed = c.HasCatalogConfig, Count = c.HasCatalogConfig ? 1 : 0,
                Detail = c.HasCatalogConfig ? $"Sao chép từ {c.CatalogSource}" : "Chưa có bản cấu hình danh mục" },
        new() { Key = "staff", Label = "Có ít nhất một nhân sự được gán", Passed = c.StaffCount > 0, Count = c.StaffCount,
                Detail = c.StaffCount > 0 ? $"{c.StaffCount} nhân sự" : "Gán ở màn Nhân sự và phân quyền" },
    };
}

/// <summary>Quy tac gan quyen (Figma 659-252 / 741-318): khong tu gan, khong tu nang quyen, vai tro cap phap nhan chi o cot Toan phap nhan.</summary>
public static class StaffAssignmentRules
{
    /// <summary>Vai tro chi gan duoc o cap toan phap nhan (branch_id = NULL).</summary>
    public static readonly string[] LegalEntityLevelRoleCodes = { "admin", "ke_toan", "quan_ly_he_thong" };

    public static bool IsLegalEntityLevel(string? roleCode)
        => !string.IsNullOrEmpty(roleCode) && LegalEntityLevelRoleCodes.Contains(roleCode);

    /// <summary>So chi nhanh toi da trong 1 lan gan hang loat.</summary>
    public const int MaxBranchesPerRequest = 200;

    /// <summary>
    /// Gan 1 nguoi vao nhieu chi nhanh (yeu cau PO): bo trung, giu thu tu. Rong / id &lt;= 0 / qua nhieu → loi.
    /// </summary>
    public static (List<int> BranchIds, (string Code, string Message)? Error) NormalizeBranchIds(IEnumerable<int>? branchIds)
    {
        var ids = (branchIds ?? Enumerable.Empty<int>()).Distinct().ToList();
        if (ids.Count == 0)
            return (ids, ("VALIDATION_ERROR", "Chọn ít nhất một chi nhánh."));
        if (ids.Any(i => i <= 0))
            return (ids, ("VALIDATION_ERROR", "Mã chi nhánh không hợp lệ."));
        if (ids.Count > MaxBranchesPerRequest)
            return (ids, ("VALIDATION_ERROR", $"Mỗi lần gán tối đa {MaxBranchesPerRequest} chi nhánh."));
        return (ids, null);
    }

    /// <summary>Thong bao trung dong gan. Gan 1 chi nhanh giu nguyen cau cu; gan nhieu chi nhanh thi neu ro chi nhanh bi trung.</summary>
    public static string DuplicateMessage(int requestedCount, IReadOnlyCollection<string> duplicatedLabels)
        => requestedCount <= 1
            ? "Người dùng đã có vai trò này tại chi nhánh đã chọn."
            : $"Người dùng đã có vai trò này tại: {string.Join(", ", duplicatedLabels)}. Bỏ chọn các chi nhánh này rồi lưu lại.";

    /// <summary>
    /// Chong leo thang dac quyen: nguoi gan chi duoc cap vai tro co tap quyen la tap con cua tap quyen cua minh;
    /// vai tro cap phap nhan chi admin moi duoc gan/go. Tra ve (ma loi, thong bao) hoac null neu hop le.
    /// </summary>
    public static (string Code, string Message)? CheckGrantAuthority(IEnumerable<string> actorRoleCodes, string? roleCode, bool isSuperAdmin,
        IEnumerable<string> rolePermissionsActorLacks)
    {
        if (isSuperAdmin) return null;
        var isAdmin = IsAdmin(actorRoleCodes);
        if (IsLegalEntityLevel(roleCode) && !isAdmin)
            return ("ROLE_GRANT_FORBIDDEN", "Chỉ quản trị viên mới được gán hoặc gỡ vai trò cấp pháp nhân.");
        if (!isAdmin && rolePermissionsActorLacks.Any())
            return ("ROLE_GRANT_FORBIDDEN", "Không được cấp vai trò có quyền vượt quá quyền của bạn.");
        return null;
    }

    /// <summary>
    /// Dong gan co hieu luc vao ngay <paramref name="today"/>: start &lt;= today &lt;= end (end null = khong thoi han).
    /// Chi dong co hieu luc moi duoc dong bo vao user_roles (review r1 B1).
    /// </summary>
    public static bool IsEffective(DateTime startDate, DateTime? endDate, DateTime today)
        => startDate.Date <= today.Date && (endDate is null || endDate.Value.Date >= today.Date);

    /// <summary>Dong gan da tung co hieu luc (da toi ngay bat dau) — chi dong nay moi tung mo quyen vao chi nhanh (review r1 M1).</summary>
    public static bool HasTakenEffect(DateTime startDate, DateTime today) => startDate.Date <= today.Date;

    /// <summary>
    /// Review r1 M2: danh dau granted_at (bang gan "so huu" vai tro trong user_roles) chi khi INSERT IGNORE thuc su chen
    /// hoac vai tro do da thuoc bang gan (con dong khac cung vai tro da granted). Vai tro co san tu man Quan ly nguoi dung
    /// thi khong danh dau → go/het han dong gan khong xoa vai tro do.
    /// </summary>
    public static bool ShouldMarkGranted(int insertedUserRoleRows, bool alreadyOwnedByAssignments)
        => insertedUserRoleRows > 0 || alreadyOwnedByAssignments;

    /// <summary>Review r1 M2: chi xoa user_roles khi dong bi go/het han da cap quyen that va khong con dong hieu luc nao cung vai tro.</summary>
    public static bool ShouldRemoveUserRole(bool rowGranted, int otherEffectiveRowsSameRole)
        => rowGranted && otherEffectiveRowsSameRole <= 0;

    /// <summary>
    /// Review r1 (35_review_r1 M1): danh dau opened_branch_at (bang gan "so huu" dong user_branches) chi khi chinh dong gan
    /// INSERT/khoi phuc user_branches, hoac quyen vao chi nhanh do da thuoc bang gan (dong khac tai chi nhanh da danh dau).
    /// user_branches co san tu man Quan ly nguoi dung thi khong danh dau → go/het han dong gan khong xoa quyen vao chi nhanh.
    /// </summary>
    public static bool ShouldMarkBranchOpened(bool insertedOrRestored, bool alreadyOwnedByAssignments)
        => insertedOrRestored || alreadyOwnedByAssignments;

    /// <summary>
    /// Review r1 M1: go quyen vao chi nhanh (user_branches, tru chi nhanh chinh) chi khi dong bi go/het han la dong da mo
    /// user_branches (opened_branch_at) va khong con dong hieu luc nao cua user tai chi nhanh do.
    /// </summary>
    public static bool ShouldReleaseUserBranch(bool rowOpenedBranch, int otherEffectiveRowsAtBranch)
        => rowOpenedBranch && otherEffectiveRowsAtBranch <= 0;

    /// <summary>
    /// Review r1 M2: nguoi gan khong phai admin chi duoc gan/go cho user ma moi chi nhanh hien co cua user deu nam trong
    /// pham vi cua minh. 35_review_r1 (doc lap) M1 da thuc thi vai tro theo chi nhanh (<see cref="BranchRoleScopeRules"/>);
    /// kiem tra nay giu lai de phong thu nhieu lop (che do Tat ca chi nhanh van tinh hop quyen cac chi nhanh).
    /// </summary>
    public static (string Code, string Message)? CheckTargetUserScope(bool actorIsAdmin, IEnumerable<int> actorAllowedBranchIds,
        IEnumerable<int> targetUserBranchIds)
    {
        if (actorIsAdmin) return null;
        var allowed = actorAllowedBranchIds.ToHashSet();
        return targetUserBranchIds.Any(b => !allowed.Contains(b))
            ? ("TARGET_USER_OUT_OF_SCOPE",
               "Người dùng đang làm việc ở chi nhánh ngoài phạm vi của bạn nên chỉ quản trị viên mới được gán hoặc gỡ vai trò.")
            : null;
    }

    /// <summary>
    /// Pham vi chi nhanh duoc gan/go vai tro.
    /// Loi QC 07/12 + PO (Lark 09/12 "quan tri vien toan phap nhan khong gan duoc vai tro xuong chi nhanh"):
    /// - Che do Tat ca chi nhanh hoac chi nhanh nam trong AllowedBranchIds → hop le.
    /// - Nguoi gan cap toan phap nhan (quan tri vien, hoac co quyen xem moi chi nhanh branch.cross_view) → hop le o MOI
    ///   chi nhanh cua tenant. Vai tro cap phap nhan gan o cot "Toan phap nhan" (branch_id NULL) ap cho moi chi nhanh,
    ///   nen KHONG con gioi han theo phap nhan cua chi nhanh nguoi gan dang lam viec (ban cu chan khi chi nhanh dich
    ///   thuoc phap nhan khac → gan nhieu chi nhanh hong ca luot). Chi nhanh dich da duoc kiem tra thuoc tenant truoc do.
    /// - Nguoi gan cap chi nhanh → chi trong AllowedBranchIds.
    /// </summary>
    public static bool CanGrantAtBranch(bool actorIsLegalEntityLevel, bool ignoreBranchFilter, IEnumerable<int> actorAllowedBranchIds,
        int branchId)
        => ignoreBranchFilter || actorIsLegalEntityLevel || actorAllowedBranchIds.Contains(branchId);

    public static bool IsAdmin(IEnumerable<string> actorRoleCodes)
        => actorRoleCodes.Any(c => string.Equals(c, "admin", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(c, "super_admin", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Nhan dien quan tri vien theo CA ma vai tro lan ten vai tro — cung quy tac voi JwtService (is_super_admin) va
    /// AccessChangeGuard: ma admin/super_admin hoac ten chua "Quản trị"/"Quan tri". Truoc day chi xet ma vai tro nen
    /// tai khoan co vai tro ten "Quản trị ..." (JWT coi la quan tri) van bi chan khi gan xuong chi nhanh.
    /// </summary>
    public static bool IsAdmin(IEnumerable<string> actorRoleCodes, IEnumerable<string> actorRoleNames)
        => IsAdmin(actorRoleCodes) || actorRoleNames.Concat(actorRoleCodes).Any(IsAdminText);

    private static bool IsAdminText(string? v)
        => !string.IsNullOrWhiteSpace(v)
           && (v.Equals("SUPER_ADMIN", StringComparison.OrdinalIgnoreCase)
               || v.Equals("ADMIN", StringComparison.OrdinalIgnoreCase)
               || v.Contains("Quản trị", StringComparison.OrdinalIgnoreCase)
               || v.Contains("Quan tri", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Chan go vai tro admin cuoi cung cua tenant (review r1 M5). <paramref name="otherAdminCount"/> = so user KHAC
    /// van con vai tro admin; <paramref name="willRemoveRealRole"/> = thao tac nay se xoa user_roles.
    /// </summary>
    public static (string Code, string Message)? CheckLastAdmin(string? roleCode, bool willRemoveRealRole, int otherAdminCount)
        => willRemoveRealRole && string.Equals(roleCode, "admin", StringComparison.OrdinalIgnoreCase) && otherAdminCount <= 0
            ? ("LAST_ADMIN_FORBIDDEN", "Không gỡ được quản trị viên cuối cùng của phòng khám.")
            : null;

    /// <summary>Tra ve (ma loi, thong bao) hoac null neu hop le.</summary>
    public static (string Code, string Message)? Validate(string actorUserId, string targetUserId, int? branchId, string? roleCode,
        DateTime startDate, DateTime? endDate)
    {
        if (string.Equals(actorUserId, targetUserId, StringComparison.OrdinalIgnoreCase))
            return ("SELF_ASSIGN_FORBIDDEN", "Không gán hay nâng quyền cho chính mình.");
        if (string.IsNullOrWhiteSpace(roleCode))
            return ("VALIDATION_ERROR", "Chọn vai trò cần gán.");
        if (branchId is null && !IsLegalEntityLevel(roleCode))
            return ("VALIDATION_ERROR", "Vai trò này phải gán theo chi nhánh cụ thể, không gán toàn pháp nhân.");
        if (branchId is not null && IsLegalEntityLevel(roleCode))
            return ("VALIDATION_ERROR", "Vai trò cấp pháp nhân chỉ gán ở cột Toàn pháp nhân.");
        if (endDate.HasValue && endDate.Value.Date < startDate.Date)
            return ("VALIDATION_ERROR", "Ngày hết hiệu lực không được trước ngày bắt đầu.");
        return null;
    }
}

/// <summary>Che do "Tat ca chi nhanh" chi xem va duyet — server chan moi thao tac ghi van hanh (Figma 741-596).</summary>
public static class AllBranchWriteGuard
{
    private static readonly string[] OperationalPrefixes =
    {
        "/api/v1/encounters", "/api/v1/billings", "/api/v1/payments", "/api/v1/cashier", "/api/v1/prescriptions",
        "/api/v1/pharmacy", "/api/v1/stock-transfers", "/api/v1/reception", "/api/v1/emr", "/api/v1/einvoices",
        "/api/v1/internal-referrals", "/api/v1/doctor-schedules", "/api/v1/bil/", "/api/v1/inter-branch-debts",
    };

    // Duyet phieu van duoc phep o che do Tat ca chi nhanh — chi khop theo TUNG DOAN path (khong Contains chuoi con).
    private static readonly string[] ApprovalSegments = { "approve", "reject", "approval", "approvals" };

    // Hanh dong chi doc dung POST (tim kiem / in / xem truoc / xuat) khong ghi du lieu van hanh.
    private static readonly string[] ReadOnlyActionSegments = { "search", "print", "preview", "export", "validate", "check" };

    public static bool IsBlocked(string? method, string? path)
    {
        if (string.IsNullOrEmpty(method) || string.IsNullOrEmpty(path)) return false;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method)) return false;
        var p = path.ToLowerInvariant().TrimEnd('/');
        if (!OperationalPrefixes.Any(prefix => p.StartsWith(prefix, StringComparison.Ordinal))) return false;
        var segments = p.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Any(sg => ApprovalSegments.Contains(sg))) return false;
        // Chi mien tru khi doan cuoi la hanh dong chi doc.
        return !ReadOnlyActionSegments.Contains(segments[^1]);
    }

    private static class HttpMethods
    {
        public static bool IsGet(string m) => string.Equals(m, "GET", StringComparison.OrdinalIgnoreCase);
        public static bool IsHead(string m) => string.Equals(m, "HEAD", StringComparison.OrdinalIgnoreCase);
        public static bool IsOptions(string m) => string.Equals(m, "OPTIONS", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Quy tac cau hinh phap nhan / ghi de theo chi nhanh (Figma 660-73).</summary>
public static class LegalEntityConfigRules
{
    public const int MaxDebtDays = 365;

    /// <summary>Tra ve thong bao loi hoac null.</summary>
    public static string? ValidateConfig(string? taxCode, int? debtDays, decimal? pettyCash, string? printName)
    {
        if (!ProDiabHis.Application.LegalEntities.LegalEntityRules.IsValidTaxCode(taxCode))
            return "Mã số thuế phải gồm 10 hoặc 13 chữ số.";
        if (debtDays is < 0 or > MaxDebtDays)
            return $"Hạn thanh toán công nợ phải từ 0 đến {MaxDebtDays} ngày.";
        if (pettyCash is < 0)
            return "Mức petty cash không được âm.";
        if (printName is { Length: > 255 })
            return "Tên in trên phiếu tối đa 255 ký tự.";
        return null;
    }

    /// <summary>Payload co truong khong nhan dien duoc (vd defaultDebtDays thay vi default_debt_days) → thong bao loi, null neu sach.</summary>
    public static string? CheckUnknownFields(IReadOnlyDictionary<string, System.Text.Json.JsonElement>? unknown)
    {
        if (unknown is null || unknown.Count == 0) return null;
        return "Trường không hợp lệ: " + string.Join(", ", unknown.Keys.OrderBy(k => k, StringComparer.Ordinal)) + ".";
    }

    /// <summary>Tien to chung tu: chu in hoa, so, dau gach; 2-30 ky tu.</summary>
    public static bool IsValidInvoicePrefix(string? prefix)
    {
        if (string.IsNullOrWhiteSpace(prefix)) return false;
        var v = prefix.Trim();
        return v.Length is >= 2 and <= 30 && v.All(c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_');
    }

    /// <summary>Ngu nghia PATCH cho truong chuoi: null = giu gia tri hien tai, rong/khoang trang = xoa (null), con lai = Trim.</summary>
    public static string? Patch(string? incoming, string? current)
        => incoming is null ? current : (string.IsNullOrWhiteSpace(incoming) ? null : incoming.Trim());

    /// <summary>Gia tri hieu luc cua chi nhanh: ghi de rieng, neu null thi lay mac dinh phap nhan.</summary>
    public static int EffectiveDebtDays(int? branchOverride, int legalEntityDefault) => branchOverride ?? legalEntityDefault;
    public static decimal EffectivePettyCash(decimal? branchOverride, decimal legalEntityDefault) => branchOverride ?? legalEntityDefault;
}

/// <summary>Phan trang nhat ky quan tri (review r1 M1).</summary>
public static class AdminLogPaging
{
    public const int MaxPageSize = 200;

    public static (int Page, int Size) Normalize(int page, int pageSize) => (Math.Max(1, page), Math.Clamp(pageSize, 1, MaxPageSize));

    public static int Offset(int page, int size) => (page - 1) * size;
}

/// <summary>
/// 35_review_r1 (doc lap) M1: thuc thi vai tro theo chi nhanh. user_roles (nguon permission trong JWT) khong co branch_id,
/// nen khi request lam viec tai 1 chi nhanh cu the, vai tro nao do CHINH ma tran (diab_his_sec_user_branch_roles) cap
/// va chi gan o chi nhanh khac se bi loai khoi quyen cua request.
/// Quy tac cho tung vai tro R trong user_roles cua user (ban r1 doc lap — phuong an (a)+(b)):
///  - R chi bi gioi han khi co it nhat 1 dong "so huu" DANG HIEU LUC: is_active = 1, granted_at IS NOT NULL
///    (ma tran thuc su cap R vao user_roles) va source = 'MATRIX' (khong phai dong backfill 9303/9304).
///    → Vai tro cap tu man Quan ly nguoi dung, vai tro cua user cu (backfill), hay vai tro chi con dong da go/het han
///      deu ap toan phap nhan (giu) — them chi nhanh / go 1 dong khong lam mat quyen hop le.
///  - R bi gioi han: giu neu co dong (bat ky nguon) dang hieu luc hom nay (is_active, start_date/end_date) voi branch_id NULL
///    (toan phap nhan) hoac = chi nhanh dang lam viec; nguoc lai loai.
/// </summary>
public static class BranchRoleScopeRules
{
    /// <param name="OwnsRole">granted_at IS NOT NULL va source = 'MATRIX' (ma tran da cap vai tro vao user_roles).</param>
    public sealed record AssignmentRow(string RoleId, int? BranchId, bool IsActive, bool IsEffectiveToday, bool OwnsRole);

    /// <summary>Vai tro bi gioi han theo chi nhanh khi con dong so huu dang hoat dong (is_active) tren ma tran.</summary>
    public static bool IsRoleRestricted(IEnumerable<AssignmentRow> rowsOfRole)
        => rowsOfRole.Any(r => r.OwnsRole && r.IsActive);

    /// <summary>Tra ve tap role_id KHONG co hieu luc tai <paramref name="branchId"/>.</summary>
    public static HashSet<string> RolesNotEffectiveAtBranch(IEnumerable<string> userRoleIds,
        IEnumerable<AssignmentRow> assignmentRows, int branchId)
    {
        var rowsByRole = assignmentRows.GroupBy(r => r.RoleId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var denied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var roleId in userRoleIds.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!rowsByRole.TryGetValue(roleId, out var rows) || !IsRoleRestricted(rows)) continue;
            var effectiveHere = rows.Any(r => r.IsActive && r.IsEffectiveToday && (r.BranchId is null || r.BranchId == branchId));
            if (!effectiveHere) denied.Add(roleId);
        }
        return denied;
    }

    /// <summary>
    /// Quyen con lai cua request = quyen trong token GIAO voi quyen cua cac vai tro con hieu luc
    /// (khong cap them quyen ngoai token, ke ca khi DB da doi sau luc dang nhap).
    /// </summary>
    public static List<string> EffectivePermissions(IEnumerable<string> tokenPermissions, IEnumerable<string> permissionsOfAllowedRoles)
    {
        var allowed = permissionsOfAllowedRoles.ToHashSet(StringComparer.Ordinal);
        return tokenPermissions.Where(allowed.Contains).Distinct(StringComparer.Ordinal).ToList();
    }
}

/// <summary>Quyet dinh ghi nhat ky truy cap ho so lien chi nhanh (review r1 M2, dac ta muc 3 quy tac 11).</summary>
public static class CrossBranchAccessRules
{
    public const string DefaultScopeNote = "Chỉ đọc, theo quyền vai trò";
    public const string AllBranchesScopeNote = "Chế độ Tất cả chi nhánh";

    /// <param name="currentBranchId">Chi nhanh dang chon; 0 = che do Tat ca chi nhanh.</param>
    /// <param name="allowedBranchIds">Chi nhanh duoc gan cho nguoi xem (claim branch_ids).</param>
    public static (bool ShouldLog, int? ViewerBranchId, string ScopeNote) Decide(int currentBranchId, IReadOnlyCollection<int> allowedBranchIds, int targetBranchId)
    {
        if (currentBranchId > 0)
            return (targetBranchId != currentBranchId, currentBranchId, DefaultScopeNote);

        // Che do Tat ca chi nhanh: khong co chi nhanh dang chon -> so voi chi nhanh "nha" (duoc gan).
        // Khong duoc gan chi nhanh nao -> moi luot xem deu ghi.
        var isHome = allowedBranchIds.Contains(targetBranchId);
        return (!isHome, null, AllBranchesScopeNote);
    }
}
