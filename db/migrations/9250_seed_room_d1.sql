-- =============================================================================
-- 9250_seed_room_d1.sql
-- Nguon: Feedback HIS-001 - "Thieu phong kham D1 trong danh muc phong kham".
-- Bo sung phong 'D1' (EXAM) cho moi tenant dang co phong kham ma chua co D1.
-- branch_id: copy tu phong hien co cua tenant (MIN) de D1 nam dung chi nhanh dang
-- dung, thay vi hard-code (cac seed cu de branch_id = NULL = chi nhanh chinh).
-- Idempotent: YES (NOT EXISTS theo (tenant_id, code='D1') + UNIQUE uq_rooms_code_tenant).
-- Gia dinh: D1 la phong KHAM (room_type=EXAM). Neu khach can loai khac thi sua qua
-- Admin -> Phong kham. Tenant chua co phong nao se khong duoc insert (khong biet branch).
-- =============================================================================
SET NAMES utf8mb4;

INSERT IGNORE INTO diab_his_sys_rooms
    (id, tenant_id, branch_id, code, name, room_type, is_active, created_at)
SELECT UUID(), t.tenant_id, t.branch_id, 'D1', N'Phòng khám D1', 'EXAM', 1, NOW()
FROM (
    SELECT tenant_id, MIN(branch_id) AS branch_id
    FROM diab_his_sys_rooms
    WHERE deleted_at IS NULL
    GROUP BY tenant_id
) t
WHERE NOT EXISTS (
    SELECT 1 FROM diab_his_sys_rooms r
    WHERE r.tenant_id = t.tenant_id AND r.code = 'D1'
);

-- Rollback (chi xoa phong D1 chua duoc su dung):
--   DELETE FROM diab_his_sys_rooms WHERE code = 'D1';
