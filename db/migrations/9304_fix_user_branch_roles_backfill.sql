-- =============================================================================
-- 9304_fix_user_branch_roles_backfill.sql — Ticket #35 (review r1 M5)
-- Sua du lieu backfill cua 9303 (ban cu) tren moi truong da ap:
--  1) Vai tro cap phap nhan (admin, ke_toan, quan_ly_he_thong) bi suy dien thanh dong theo TUNG chi nhanh
--     -> trai quy tac (chi gan o cot "Toan phap nhan"), go 1 dong co the xoa mat vai tro admin.
--     Sua: tao 1 dong branch_id NULL cho moi (user, vai tro cap phap nhan) con trong user_roles,
--     roi ngung (is_active = 0) cac dong theo chi nhanh cua vai tro do. KHONG dong cham user_roles.
--  2) User co vai tro cap phap nhan nhung khong co user_branches -> truoc day khong co dong nao, nay co dong NULL.
--  3) (review r1 B1) Cot granted_at: thoi diem vai tro da duoc dong bo vao user_roles (nguon quyen thuc thi).
--     NULL = chua cap (ngay bat dau o tuong lai) -> job StaffRoleEffectiveSyncJob cap khi toi ngay, thu hoi khi het han.
-- Idempotent: YES (add_col_if_missing + NOT EXISTS + UPDATE co dieu kien). Chay sau 9303. Backup DB truoc khi ap.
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

-- Ghi nhan cot granted_at da ton tai truoc lan chay nay chua (de buoc danh dau ben duoi chi chay 1 lan).
SET @had_granted_at = (SELECT COUNT(*) FROM information_schema.COLUMNS
                        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'diab_his_sec_user_branch_roles'
                          AND COLUMN_NAME = 'granted_at');

CALL add_col_if_missing('diab_his_sec_user_branch_roles', 'granted_at',
  'DATETIME NULL COMMENT ''Thoi diem bang gan da cap vao user_roles; NULL = chua toi ngay bat dau hoac vai tro co tu nguon khac'' AFTER `is_active`');
DROP PROCEDURE IF EXISTS add_col_if_missing;

-- Ban cu luon cap user_roles ngay khi gan -> coi moi dong hien co la da cap.
-- Review r1 (minor 1 / M2): CHI chay khi vua them cot. Chay lai sau khi app da tao dong granted_at NULL co chu dich
-- (ngay bat dau tuong lai / vai tro tu man Quan ly nguoi dung) se khong danh dau sai.
UPDATE diab_his_sec_user_branch_roles SET granted_at = created_at WHERE granted_at IS NULL AND @had_granted_at = 0;

INSERT INTO `diab_his_sec_user_branch_roles` (id, tenant_id, user_id, branch_id, role_id, start_date, is_active, granted_at)
SELECT UUID(), ur.tenant_id, ur.user_id, NULL, ur.role_id, CURDATE(), 1, NOW()
  FROM diab_his_sec_user_roles ur
  JOIN diab_his_sec_roles r ON r.id = ur.role_id
 WHERE r.code IN ('admin', 'ke_toan', 'quan_ly_he_thong')
   AND NOT EXISTS (SELECT 1 FROM diab_his_sec_user_branch_roles x
                    WHERE x.tenant_id = ur.tenant_id AND x.user_id = ur.user_id COLLATE utf8mb4_0900_ai_ci
                      AND x.branch_id IS NULL AND x.role_id = ur.role_id AND x.is_active = 1);

UPDATE diab_his_sec_user_branch_roles a
  JOIN diab_his_sec_roles r ON r.id = a.role_id
   SET a.is_active = 0
 WHERE a.branch_id IS NOT NULL AND a.is_active = 1
   AND r.code IN ('admin', 'ke_toan', 'quan_ly_he_thong');
