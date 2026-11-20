-- =============================================================================
-- 9255_billing_discount_permission.sql
-- HIS-014 (Cam chot 21/11): tach quyen "billing.discount" (giam gia / mien phi theo dong + theo nhom
-- tren hoa don) khoi "billing.update" de vai tro thu ngan giam/mien duoc ma KHONG can toan quyen sua
-- hoa don. Endpoint POST /billings/{id}/items/{itemId}/adjust va /billings/{id}/discount-group
-- enforce quyen nay.
-- Gan cho: admin (role he thong), Ke toan (dang dong vai thu ngan, role id co dinh nhu 9139/9226),
--          DIAB_CO (dang co billing.update), va role thu ngan neu ton tai (code thu_ngan / cashier).
-- KHONG gan cho Le tan.
-- Idempotent: INSERT IGNORE theo code UNIQUE + NOT EXISTS khi grant.
-- =============================================================================
SET NAMES utf8mb4;

INSERT IGNORE INTO diab_his_sec_permissions (id, code, resource, action, description, created_at)
SELECT UUID(), 'billing.discount', 'billing', 'discount',
       'Giảm giá / miễn phí theo dòng và theo nhóm danh mục trên hoá đơn', NOW()
FROM DUAL
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sec_permissions p WHERE p.code = 'billing.discount');

INSERT INTO diab_his_sec_role_permissions (role_id, permission_id)
SELECT r.id, p.id
FROM diab_his_sec_roles r
JOIN diab_his_sec_permissions p ON p.code = 'billing.discount'
WHERE (r.code IN ('admin', 'ke_toan', 'DIAB_CO', 'thu_ngan', 'cashier')
       OR r.id = '00000000-0000-0000-0000-000000000005')
  AND NOT EXISTS (SELECT 1 FROM diab_his_sec_role_permissions rp
                  WHERE rp.role_id = r.id AND rp.permission_id = p.id);
