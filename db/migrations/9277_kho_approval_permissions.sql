-- 9277: quyen module Kho dot 3 (K-110, K-201): duyet phieu kho + duyet thay.
--  warehouse.approve          : Duyet/tu choi PO, GRN, chuyen kho, dieu chinh ton -> admin, ke_toan
--  warehouse.approve_override : Duyet thay khi phieu cho qua 1 ngay (Quan ly he thong) -> admin
--  Lap PO/GRN dung quyen co san warehouse.write; gan them warehouse.read/write cho duoc_si (quan ly kho
--  chua co vai tro rieng - gia dinh duoc si kiem quan ly kho), warehouse.read cho ke_toan.
-- Nguoi lap khong tu duyet: kiem o server (ApprovalRules), khong phu thuoc quyen. Idempotent.
SET NAMES utf8mb4;

INSERT INTO diab_his_sec_permissions (id, code, resource, action, description, created_at)
SELECT UUID(), t.code, 'warehouse', SUBSTRING_INDEX(t.code, '.', -1), t.descr, NOW()
FROM (
  SELECT 'warehouse.approve' AS code, 'Duyet/tu choi PO, GRN, chuyen kho, dieu chinh ton' AS descr UNION ALL
  SELECT 'warehouse.approve_override', 'Duyet thay phieu kho cho qua 1 ngay (quan ly he thong)' UNION ALL
  SELECT 'warehouse.read', 'Xem kho, PO, GRN' UNION ALL
  SELECT 'warehouse.write', 'Lap PO, GRN, gui duyet'
) t
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sec_permissions p WHERE p.code = t.code);

DROP PROCEDURE IF EXISTS _kho_grant;
DELIMITER $$
CREATE PROCEDURE _kho_grant(IN p_role VARCHAR(50), IN p_perm VARCHAR(100))
BEGIN
  INSERT INTO diab_his_sec_role_permissions (role_id, permission_id)
  SELECT r.id, p.id FROM diab_his_sec_roles r JOIN diab_his_sec_permissions p ON p.code = p_perm
  WHERE r.code = p_role AND r.tenant_id IS NULL
    AND NOT EXISTS (SELECT 1 FROM diab_his_sec_role_permissions rp WHERE rp.role_id = r.id AND rp.permission_id = p.id);
END$$
DELIMITER ;
CALL _kho_grant('admin', 'warehouse.approve');
CALL _kho_grant('admin', 'warehouse.approve_override');
CALL _kho_grant('admin', 'warehouse.read');
CALL _kho_grant('admin', 'warehouse.write');
CALL _kho_grant('ke_toan', 'warehouse.approve');
CALL _kho_grant('ke_toan', 'warehouse.read');
CALL _kho_grant('duoc_si', 'warehouse.read');
CALL _kho_grant('duoc_si', 'warehouse.write');
DROP PROCEDURE IF EXISTS _kho_grant;
