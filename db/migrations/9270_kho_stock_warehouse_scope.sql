-- 9270: module Kho theo Figma, dot 2 (K-401 doc, K-502, K-503).
--  1) diab_his_pha_stock them cot warehouse_id (ton theo lo gan voi kho). Truoc day bang ton
--     chi co tenant_id + branch_id nen khong loc duoc theo kho.
--  2) Backfill warehouse_id: lay kho cua dong bien dong som nhat cua lo (diab_his_pha_stock_movements);
--     lo khong co bien dong -> kho chi nhanh dau tien cung branch_id; con lai -> kho tong cua tenant.
--  3) Index (tenant_id, warehouse_id) cho bang ton va bang bien dong.
-- Idempotent (chi backfill dong warehouse_id IS NULL). Cot co the da duoc nhanh khac them (add_col_if_missing).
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

CALL add_col_if_missing('diab_his_pha_stock', 'warehouse_id', 'INT NULL COMMENT ''Kho chua lo (pha_warehouses.id)''');
CALL add_idx_if_missing('diab_his_pha_stock', 'idx_stock_tenant_wh', '(`tenant_id`, `warehouse_id`)');
CALL add_idx_if_missing('diab_his_pha_stock_movements', 'idx_stock_mov_tenant_wh', '(`tenant_id`, `warehouse_id`, `movement_at`)');

-- (2a) theo bien dong som nhat cua lo
UPDATE diab_his_pha_stock s
JOIN (
  SELECT m.tenant_id, m.stock_id, SUBSTRING_INDEX(GROUP_CONCAT(m.warehouse_id ORDER BY m.movement_at, m.id), ',', 1) AS wh
  FROM diab_his_pha_stock_movements m
  WHERE m.warehouse_id REGEXP '^[0-9]+$'
  GROUP BY m.tenant_id, m.stock_id
) x ON x.tenant_id = s.tenant_id AND CAST(x.stock_id AS CHAR) = CAST(s.id AS CHAR)
JOIN pha_warehouses w ON w.id = CAST(x.wh AS UNSIGNED) AND w.tenant_id = s.tenant_id
SET s.warehouse_id = w.id
WHERE s.warehouse_id IS NULL;

-- (2b) theo chi nhanh cua lo
UPDATE diab_his_pha_stock s
JOIN (SELECT tenant_id, branch_id, MIN(id) AS wid FROM pha_warehouses
      WHERE deleted_at IS NULL AND branch_id IS NOT NULL GROUP BY tenant_id, branch_id) w
  ON w.tenant_id = s.tenant_id AND w.branch_id = s.branch_id
SET s.warehouse_id = w.wid
WHERE s.warehouse_id IS NULL;

-- (2c) con lai -> kho tong
UPDATE diab_his_pha_stock s
JOIN (SELECT tenant_id, MIN(id) AS wid FROM pha_warehouses
      WHERE deleted_at IS NULL AND is_central = 1 GROUP BY tenant_id) w
  ON w.tenant_id = s.tenant_id
SET s.warehouse_id = w.wid
WHERE s.warehouse_id IS NULL;

DROP PROCEDURE IF EXISTS add_col_if_missing;
DROP PROCEDURE IF EXISTS add_idx_if_missing;
