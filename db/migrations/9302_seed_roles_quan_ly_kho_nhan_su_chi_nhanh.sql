-- =============================================================================
-- 9302_seed_roles_quan_ly_kho_nhan_su_chi_nhanh.sql
-- Phan cap phap nhan: 2 vai tro con thieu (mau 9256_seed_role_thu_ngan).
--  quan_ly_kho       "Quản lý kho": toan quyen kho (warehouse.*, stock.*, stock_transfer.*, stock_request.*,
--                    stocktake.*, drug.*, supplier.*), duyet phieu kho (warehouse.approve), xem moi kho
--                    (warehouse.view_all). KHONG gan warehouse.approve_override (duyet thay - quan ly he thong).
--  nhan_su_chi_nhanh "Nhân sự chi nhánh": chi xem nguoi dung cua chi nhanh minh (branch.read + user.read;
--                    GET /branches/{id}/users chan chi nhanh khong duoc gan). KHONG co user.write /
--                    user.assign_role / role.* -> khong them nguoi, khong gan vai tro (chi o cap phap nhan/admin).
-- Idempotent: YES.
-- =============================================================================
SET NAMES utf8mb4;

INSERT INTO diab_his_sec_roles (id, code, name, description, role_type, tenant_id, is_active, created_at)
SELECT UUID(), 'quan_ly_kho', 'Quản lý kho',
       'Toàn quyền kho: nhập/xuất/chuyển/kiểm kê, duyệt phiếu kho, xem mọi kho', 'SYSTEM', NULL, 1, NOW()
FROM DUAL
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sec_roles WHERE code = 'quan_ly_kho' AND tenant_id IS NULL);

INSERT INTO diab_his_sec_roles (id, code, name, description, role_type, tenant_id, is_active, created_at)
SELECT UUID(), 'nhan_su_chi_nhanh', 'Nhân sự chi nhánh',
       'Xem người dùng thuộc chi nhánh của mình, không gán vai trò', 'SYSTEM', NULL, 1, NOW()
FROM DUAL
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sec_roles WHERE code = 'nhan_su_chi_nhanh' AND tenant_id IS NULL);

-- Dam bao quyen warehouse.view_all ton tai (9271) truoc khi gan
INSERT INTO diab_his_sec_permissions (id, code, resource, action, description, created_at)
SELECT UUID(), 'warehouse.view_all', 'warehouse', 'view_all', 'Xem moi kho', NOW()
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM diab_his_sec_permissions WHERE code = 'warehouse.view_all');

INSERT INTO diab_his_sec_role_permissions (role_id, permission_id)
SELECT r.id, p.id
FROM diab_his_sec_roles r
JOIN diab_his_sec_permissions p
  ON (p.code LIKE 'warehouse.%' OR p.code LIKE 'stock.%' OR p.code LIKE 'stock\_transfer.%'
      OR p.code LIKE 'stock\_request.%' OR p.code LIKE 'stocktake.%' OR p.code LIKE 'drug.%'
      OR p.code LIKE 'supplier.%' OR p.code IN ('branch.read', 'notification.read'))
 AND p.code <> 'warehouse.approve_override'
WHERE r.code = 'quan_ly_kho' AND r.tenant_id IS NULL
  AND NOT EXISTS (SELECT 1 FROM diab_his_sec_role_permissions rp WHERE rp.role_id = r.id AND rp.permission_id = p.id);

INSERT INTO diab_his_sec_role_permissions (role_id, permission_id)
SELECT r.id, p.id
FROM diab_his_sec_roles r
JOIN diab_his_sec_permissions p ON p.code IN ('branch.read', 'user.read', 'notification.read')
WHERE r.code = 'nhan_su_chi_nhanh' AND r.tenant_id IS NULL
  AND NOT EXISTS (SELECT 1 FROM diab_his_sec_role_permissions rp WHERE rp.role_id = r.id AND rp.permission_id = p.id);
