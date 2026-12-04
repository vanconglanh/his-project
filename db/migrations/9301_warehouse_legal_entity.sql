-- 9301: Kho tong thuoc phap nhan (moi phap nhan 1 kho tong), kho chi nhanh lay phap nhan theo chi nhanh.
--  Them pha_warehouses.legal_entity_id (= diab_his_sys_clinics.id). Backfill:
--   - kho chi nhanh: phap nhan cua chi nhanh (branch.clinic_id)
--   - kho tong (is_central=1, branch_id NULL): phap nhan chinh cua tenant
-- Chay sau 9300. Idempotent (chi backfill dong legal_entity_id IS NULL).
SET NAMES utf8mb4;

DROP PROCEDURE IF EXISTS add_col_if_missing;
DROP PROCEDURE IF EXISTS add_idx_if_missing;
DELIMITER $$
CREATE PROCEDURE add_col_if_missing(IN p_table VARCHAR(64), IN p_col VARCHAR(64), IN p_def VARCHAR(500))
BEGIN
  IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
                 WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = p_table AND COLUMN_NAME = p_col) THEN
    SET @s = CONCAT('ALTER TABLE `', p_table, '` ADD COLUMN `', p_col, '` ', p_def);
    PREPARE st FROM @s; EXECUTE st; DEALLOCATE PREPARE st;
  END IF;
END$$
CREATE PROCEDURE add_idx_if_missing(IN p_table VARCHAR(64), IN p_idx VARCHAR(64), IN p_cols VARCHAR(200))
BEGIN
  IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS
                 WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = p_table AND INDEX_NAME = p_idx) THEN
    SET @s = CONCAT('ALTER TABLE `', p_table, '` ADD INDEX `', p_idx, '` ', p_cols);
    PREPARE st FROM @s; EXECUTE st; DEALLOCATE PREPARE st;
  END IF;
END$$
DELIMITER ;

CALL add_col_if_missing('pha_warehouses', 'legal_entity_id', 'INT NULL COMMENT ''Phap nhan so huu kho (diab_his_sys_clinics.id)''');
CALL add_idx_if_missing('pha_warehouses', 'idx_wh_tenant_legal', '(`tenant_id`, `legal_entity_id`, `is_central`)');

UPDATE pha_warehouses w
JOIN diab_his_sys_branches b ON b.id = w.branch_id AND b.tenant_id = w.tenant_id
SET w.legal_entity_id = b.clinic_id
WHERE w.legal_entity_id IS NULL AND w.branch_id IS NOT NULL AND b.clinic_id IS NOT NULL;

UPDATE pha_warehouses w
JOIN diab_his_sys_clinics c ON c.tenant_id = w.tenant_id AND c.is_primary = 1 AND c.deleted_at IS NULL
SET w.legal_entity_id = c.id
WHERE w.legal_entity_id IS NULL;

DROP PROCEDURE IF EXISTS add_col_if_missing;
DROP PROCEDURE IF EXISTS add_idx_if_missing;
