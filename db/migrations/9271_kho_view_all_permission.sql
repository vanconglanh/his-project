-- 9271: quyen warehouse.view_all (xem moi kho, bo qua gan nhan su theo kho).
-- Nguoi duoc gan o diab_his_pha_warehouse_staff chi thay kho minh; admin / ke_toan / quan ly kho thay tat ca.
-- Gan cho role he thong admin, ke_toan (va quan_ly_kho neu role nay ton tai). Idempotent.
SET NAMES utf8mb4;

INSERT INTO diab_his_sec_permissions (id, code, resource, action, description, created_at)
SELECT UUID(), 'warehouse.view_all', 'warehouse', 'view_all', 'Xem ton kho va bao cao cua moi kho', NOW()
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM diab_his_sec_permissions WHERE code = 'warehouse.view_all');

INSERT INTO diab_his_sec_role_permissions (role_id, permission_id)
SELECT r.id, p.id FROM diab_his_sec_roles r JOIN diab_his_sec_permissions p ON p.code = 'warehouse.view_all'
WHERE r.code IN ('admin', 'ke_toan', 'quan_ly_kho') AND r.tenant_id IS NULL
  AND NOT EXISTS (SELECT 1 FROM diab_his_sec_role_permissions rp WHERE rp.role_id = r.id AND rp.permission_id = p.id);
