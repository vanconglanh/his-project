using Dapper;
using Microsoft.Extensions.Logging;
using ProDiabHis.Application.Common;

namespace ProDiabHis.Infrastructure.Jobs;

/// <summary>
/// K-208: quet phieu kho (PO, GRN, chuyen kho, dieu chinh) cho duyet qua 1 ngay -> tao thong bao in-app
/// cho nguoi co quyen duyet (warehouse.approve) / duyet thay (warehouse.approve_override) / admin cua kho do.
/// Chong gui trung: moi phieu chi thong bao 1 lan, danh dau bang cot escalated_at (dang NULL -> set UTC now).
/// Pham vi kho: nguoi duoc gan diab_his_pha_warehouse_staff chi nhan phieu cua kho minh (gan kho tong -> moi kho);
/// nguoi chua gan kho nao nhan moi phieu cua tenant. Chay moi 30 phut.
/// </summary>
public class WarehouseApprovalOverdueAlertJob
{
    private readonly IDapperConnectionFactory _db;
    private readonly ILogger<WarehouseApprovalOverdueAlertJob> _logger;

    public WarehouseApprovalOverdueAlertJob(IDapperConnectionFactory db, ILogger<WarehouseApprovalOverdueAlertJob> logger)
    {
        _db = db;
        _logger = logger;
    }

    private sealed class OverdueRow
    {
        public string Id { get; set; } = "";
        public int TenantId { get; set; }
        public string DocType { get; set; } = "";
        public string? DocNo { get; set; }
        public int? WarehouseId { get; set; }
        public string? WarehouseLabel { get; set; }
        public string? MakerId { get; set; }
        public string? MakerName { get; set; }
        public DateTime SubmittedAt { get; set; }
    }

    private static string DocLabel(string docType) => docType switch
    {
        "PO" => "Đơn đặt hàng",
        "GRN" => "Phiếu nhập kho",
        "TRANSFER" => "Phiếu chuyển kho",
        "ADJUSTMENT" => "Phiếu điều chỉnh tồn",
        _ => "Phiếu kho",
    };

    public async Task Execute()
    {
        using var conn = _db.CreateConnection();
        conn.Open();
        var rows = (await conn.QueryAsync<OverdueRow>(@"
            SELECT id AS Id, tenant_id AS TenantId, doc_type AS DocType, doc_no AS DocNo, warehouse_id AS WarehouseId,
                   warehouse_label AS WarehouseLabel, maker_id AS MakerId, maker_name AS MakerName, submitted_at AS SubmittedAt
            FROM diab_his_pha_approval_requests
            WHERE status = 'PENDING' AND escalated_at IS NULL
              AND submitted_at < DATE_SUB(UTC_TIMESTAMP(), INTERVAL 1 DAY)
            ORDER BY tenant_id, submitted_at
            LIMIT 500")).ToList();
        _logger.LogInformation("WarehouseApprovalOverdueAlertJob: {Count} phieu qua han", rows.Count);

        foreach (var r in rows)
        {
            try
            {
                var recipients = (await conn.QueryAsync<string>(@"
                    SELECT DISTINCT u.id
                    FROM diab_his_sec_users u
                    JOIN diab_his_sec_user_roles ur ON ur.user_id = u.id
                    JOIN diab_his_sec_roles r ON r.id = ur.role_id
                    LEFT JOIN diab_his_sec_role_permissions rp ON rp.role_id = r.id
                    LEFT JOIN diab_his_sec_permissions p ON p.id = rp.permission_id
                    WHERE u.tenant_id = @tenantId AND u.deleted_at IS NULL
                      AND (p.code IN ('warehouse.approve', 'warehouse.approve_override')
                           OR LOWER(r.code) IN ('admin', 'super_admin'))
                      AND (@makerId IS NULL OR u.id <> @makerId)
                      AND (
                            @warehouseId IS NULL
                         OR NOT EXISTS (SELECT 1 FROM diab_his_pha_warehouse_staff ws
                                        WHERE ws.tenant_id = @tenantId AND ws.user_id = u.id)
                         OR EXISTS (SELECT 1 FROM diab_his_pha_warehouse_staff ws
                                    LEFT JOIN pha_warehouses w ON w.id = ws.warehouse_id AND w.tenant_id = @tenantId
                                    WHERE ws.tenant_id = @tenantId AND ws.user_id = u.id
                                      AND (ws.warehouse_id = @warehouseId OR COALESCE(w.is_central, 0) = 1))
                      )",
                    new { tenantId = r.TenantId, makerId = r.MakerId, warehouseId = r.WarehouseId })).ToList();

                var now = DateTime.UtcNow;
                var hours = (int)Math.Floor((now - DateTime.SpecifyKind(r.SubmittedAt, DateTimeKind.Utc)).TotalHours);
                var title = $"Phiếu chờ duyệt quá hạn: {r.DocNo ?? DocLabel(r.DocType)}";
                var body = $"{DocLabel(r.DocType)} {r.DocNo} ({r.WarehouseLabel ?? "không rõ kho"}) do {r.MakerName ?? "N/A"} lập "
                           + $"đã chờ duyệt {hours} giờ (quá 1 ngày). Người có quyền duyệt thay có thể xử lý.";

                using var tx = conn.BeginTransaction();
                // Khoa phieu: chi 1 lan chay danh dau duoc (chong trung khi job chay chong nhau).
                var marked = await conn.ExecuteAsync(
                    "UPDATE diab_his_pha_approval_requests SET escalated_at = @now WHERE id = @id AND tenant_id = @tenantId AND escalated_at IS NULL AND status = 'PENDING'",
                    new { now, id = r.Id, tenantId = r.TenantId }, tx);
                if (marked == 0) { tx.Rollback(); continue; }
                foreach (var uid in recipients)
                {
                    await conn.ExecuteAsync(@"
                        INSERT INTO diab_his_nti_notifications (id, tenant_id, user_id, type, title, body, data_json, created_at)
                        VALUES (UUID(), @tenantId, @uid, 'WAREHOUSE_APPROVAL_OVERDUE', @title, @body,
                                JSON_OBJECT('ref_type', 'WarehouseApproval', 'ref_id', @refId, 'doc_type', @docType,
                                            'url', CONCAT('/pharmacy/approvals?id=', @refId)), @now)",
                        new { tenantId = r.TenantId, uid, title, body, refId = r.Id, docType = r.DocType, now }, tx);
                }
                tx.Commit();
                _logger.LogInformation("Da thong bao phieu {Id} qua han cho {Count} nguoi", r.Id, recipients.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Loi thong bao phieu cho duyet qua han {Id}", r.Id);
            }
        }
    }
}
