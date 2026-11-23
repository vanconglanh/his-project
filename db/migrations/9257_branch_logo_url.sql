-- =============================================================================
-- 9257_branch_logo_url.sql
-- Ban in Benh an ngoai tru DiaB (MS 15/BV-01) dot 1: header lay theo chi nhanh.
-- Them cot logo_url cho chi nhanh; trong / NULL thi ban in dung diab_his_sys_tenants.logo_url.
-- Idempotent: YES (kiem information_schema truoc khi ADD COLUMN).
-- =============================================================================
SET NAMES utf8mb4;

DROP PROCEDURE IF EXISTS add_col_if_missing_9257;
DELIMITER $$
CREATE PROCEDURE add_col_if_missing_9257(IN p_table VARCHAR(64), IN p_col VARCHAR(64), IN p_def VARCHAR(255))
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.COLUMNS
         WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = p_table AND COLUMN_NAME = p_col
    ) THEN
        SET @ddl = CONCAT('ALTER TABLE `', p_table, '` ADD COLUMN `', p_col, '` ', p_def);
        PREPARE stmt FROM @ddl;
        EXECUTE stmt;
        DEALLOCATE PREPARE stmt;
    END IF;
END$$
DELIMITER ;

CALL add_col_if_missing_9257('diab_his_sys_branches', 'logo_url', 'VARCHAR(500) NULL AFTER email');

DROP PROCEDURE IF EXISTS add_col_if_missing_9257;
