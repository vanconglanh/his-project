-- 9279: module Kho dot 5 (K-501): kiem ke theo kho + phieu dieu chinh duyet qua engine.
--  1) diab_his_pha_stocktakes: kho kiem (warehouse_id), so phieu dieu chinh, nguoi lap, gui duyet, duyet/tu choi;
--     status mo rong VARCHAR(20): DRAFT|PENDING_APPROVAL|APPROVED|CANCELLED (phien cu COMPLETED giu nguyen).
--  2) diab_his_pha_stocktake_items: counted_qty cho phep NULL (chua dem), ly do lech, HSD, gia von.
--  3) Quyen stocktake.read/write; gan admin, duoc_si (read/write), ke_toan (read). Duyet dung warehouse.approve (9277).
-- Ton chi doi khi phieu dieu chinh duoc duyet. Chi them/noi long, idempotent.
SET NAMES utf8mb4;

DROP PROCEDURE IF EXISTS add_col_if_missing;
DELIMITER $$
CREATE PROCEDURE add_col_if_missing(IN p_table VARCHAR(64), IN p_col VARCHAR(64), IN p_def VARCHAR(500))
BEGIN
  IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
                 WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = p_table AND COLUMN_NAME = p_col) THEN
    SET @s = CONCAT('ALTER TABLE `', p_table, '` ADD COLUMN `', p_col, '` ', p_def);
    PREPARE st FROM @s; EXECUTE st; DEALLOCATE PREPARE st;
  END IF;
END$$
DELIMITER ;
CALL add_col_if_missing('diab_his_pha_stocktakes', 'warehouse_id', 'INT NULL');
CALL add_col_if_missing('diab_his_pha_stocktakes', 'adjust_no', 'VARCHAR(30) NULL');
CALL add_col_if_missing('diab_his_pha_stocktakes', 'maker_id', 'CHAR(36) NULL');
CALL add_col_if_missing('diab_his_pha_stocktakes', 'submitted_at', 'DATETIME NULL');
CALL add_col_if_missing('diab_his_pha_stocktakes', 'approved_by', 'CHAR(36) NULL');
CALL add_col_if_missing('diab_his_pha_stocktakes', 'approved_at', 'DATETIME NULL');
CALL add_col_if_missing('diab_his_pha_stocktakes', 'reject_reason', 'VARCHAR(500) NULL');
CALL add_col_if_missing('diab_his_pha_stocktake_items', 'reason', 'VARCHAR(300) NULL');
CALL add_col_if_missing('diab_his_pha_stocktake_items', 'expiry_date', 'DATE NULL');
CALL add_col_if_missing('diab_his_pha_stocktake_items', 'unit_cost', 'DECIMAL(15,2) NULL');
DROP PROCEDURE IF EXISTS add_col_if_missing;

DROP PROCEDURE IF EXISTS _kho_stocktake_widen;
DELIMITER $$
CREATE PROCEDURE _kho_stocktake_widen()
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE()
             AND TABLE_NAME = 'diab_his_pha_stocktakes' AND COLUMN_NAME = 'status' AND CHARACTER_MAXIMUM_LENGTH < 20) THEN
    ALTER TABLE diab_his_pha_stocktakes MODIFY COLUMN status VARCHAR(20) NOT NULL DEFAULT 'DRAFT';
  END IF;
  IF EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE()
             AND TABLE_NAME = 'diab_his_pha_stocktake_items' AND COLUMN_NAME = 'counted_qty' AND IS_NULLABLE = 'NO') THEN
    ALTER TABLE diab_his_pha_stocktake_items MODIFY COLUMN counted_qty INT NULL, MODIFY COLUMN difference INT NULL;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = DATABASE()
                 AND TABLE_NAME = 'diab_his_pha_stocktakes' AND INDEX_NAME = 'idx_stocktakes_tenant_wh') THEN
    ALTER TABLE diab_his_pha_stocktakes ADD INDEX idx_stocktakes_tenant_wh (tenant_id, warehouse_id, status);
  END IF;
END$$
DELIMITER ;
CALL _kho_stocktake_widen();
DROP PROCEDURE IF EXISTS _kho_stocktake_widen;

INSERT INTO diab_his_sec_permissions (id, code, resource, action, description, created_at)
SELECT UUID(), t.code, 'stocktake', SUBSTRING_INDEX(t.code, '.', -1), t.descr, NOW()
FROM (
  SELECT 'stocktake.read' AS code, 'Xem phien kiem ke va lich su dieu chinh' AS descr UNION ALL
  SELECT 'stocktake.write', 'Lap phien kiem ke, nhap SL dem, gui duyet phieu dieu chinh'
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
CALL _kho_grant('admin', 'stocktake.read');
CALL _kho_grant('admin', 'stocktake.write');
CALL _kho_grant('duoc_si', 'stocktake.read');
CALL _kho_grant('duoc_si', 'stocktake.write');
CALL _kho_grant('ke_toan', 'stocktake.read');
DROP PROCEDURE IF EXISTS _kho_grant;
