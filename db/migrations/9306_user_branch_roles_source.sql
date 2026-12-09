-- =============================================================================
-- 9306_user_branch_roles_source.sql — Ticket #35 (35_review_r1 doc lap, M1)
-- Cot source: nguon cua dong gan tren ma tran Nhan su va phan quyen.
--  - 'MATRIX'   : dong do man ma tran tao (mac dinh cho moi dong app INSERT).
--  - 'BACKFILL' : dong suy dien tu user_branches x user_roles boi 9303/9304 (created_by NULL).
-- BranchScopeMiddleware chi gioi han vai tro theo chi nhanh khi vai tro do do CHINH ma tran cap
-- (source = 'MATRIX', granted_at IS NOT NULL, is_active = 1). Dong BACKFILL khong bao gio lam vai tro bi gioi han,
-- nen them chi nhanh / vai tro o man Quan ly nguoi dung khong lam mat quyen cua user cu.
-- Idempotent: YES (add_col_if_missing; UPDATE danh dau chi chay khi vua them cot). Chay sau 9305, truoc khi deploy backend.
-- Backup DB truoc khi ap.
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

SET @had_source = (SELECT COUNT(*) FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'diab_his_sec_user_branch_roles'
                      AND COLUMN_NAME = 'source');

CALL add_col_if_missing('diab_his_sec_user_branch_roles', 'source',
  'VARCHAR(20) NOT NULL DEFAULT ''MATRIX'' COMMENT ''MATRIX = man ma tran tao; BACKFILL = suy dien boi migration 9303/9304'' AFTER `opened_branch_at`');

DROP PROCEDURE IF EXISTS add_col_if_missing;

-- Dong backfill (9303/9304) khong co created_by; dong do app tao luon co created_by. Chi danh dau 1 lan khi vua them cot.
UPDATE diab_his_sec_user_branch_roles SET source = 'BACKFILL' WHERE created_by IS NULL AND @had_source = 0;
