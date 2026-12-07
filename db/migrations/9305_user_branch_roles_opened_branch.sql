-- =============================================================================
-- 9305_user_branch_roles_opened_branch.sql — Ticket #35 (35_review_r1 M1)
-- Cot opened_branch_at: thoi diem CHINH dong gan (user_branch_roles) da INSERT/khoi phuc diab_his_sec_user_branches.
--  - Go / het han dong gan chi go user_branches khi dong do da mo (opened_branch_at IS NOT NULL) va user khong con dong
--    hieu luc nao tai chi nhanh. user_branches tao tu man Quan ly nguoi dung khong bi go nham.
--  - Du lieu cu: de NULL (an toan — khong biet dong user_branches co phai do bang gan mo hay khong, nen giu nguyen quyen vao
--    chi nhanh; quan tri go thu cong o man Quan ly nguoi dung neu can).
-- Idempotent: YES (add_col_if_missing). Chay sau 9304, truoc khi deploy backend. Backup DB truoc khi ap.
-- =============================================================================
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

CALL add_col_if_missing('diab_his_sec_user_branch_roles', 'opened_branch_at',
  'DATETIME NULL COMMENT ''Thoi diem dong gan da mo user_branches; NULL = quyen vao chi nhanh co tu nguon khac hoac chua hieu luc'' AFTER `granted_at`');

DROP PROCEDURE IF EXISTS add_col_if_missing;
