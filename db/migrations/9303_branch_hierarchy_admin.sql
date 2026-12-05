-- =============================================================================
-- 9303_branch_hierarchy_admin.sql
-- Ticket #35 (FAI-041) - Quan tri phan cap Phap nhan -> Chi nhanh theo Figma 657-2:
--  1) Phap nhan (diab_his_sys_clinics): ten in tren phieu, giay phep, ma lien thong DTQG,
--     mac dinh cho chi nhanh (han cong no, muc petty cash).             (Figma 01.4 - 660-73)
--  2) Chi nhanh (diab_his_sys_branches): ten ngan, tien to chung tu, ghi de han cong no / petty cash.
--                                                                        (Figma 01.2, 01.4, 01.7)
--  3) diab_his_sec_user_branch_roles: ma tran nguoi dung x chi nhanh x vai tro, co hieu luc.
--     branch_id NULL = vai tro cap toan phap nhan.                       (Figma 01.3 - 659-252)
--  4) diab_his_sys_admin_change_logs: nhat ky thay doi cau hinh / gan quyen / trang thai / gia, co gia tri cu-moi
--     (chi INSERT, khong co API sua/xoa).                                (Figma 01.9 - 741-626)
--  5) diab_his_sec_patient_access_logs: nhat ky xem ho so benh nhan cua chi nhanh khac. (Figma 01.9 - 741-689)
-- Idempotent: YES (add_col_if_missing + CREATE TABLE IF NOT EXISTS + NOT EXISTS backfill).
-- Backup DB truoc khi ap. Chay sau 9302.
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

-- 1) Phap nhan
CALL add_col_if_missing('diab_his_sys_clinics', 'print_name', 'VARCHAR(255) NULL COMMENT ''Ten in tren phieu''');
CALL add_col_if_missing('diab_his_sys_clinics', 'license_no', 'VARCHAR(100) NULL COMMENT ''Giay phep hoat dong''');
CALL add_col_if_missing('diab_his_sys_clinics', 'dtqg_link_code', 'VARCHAR(100) NULL COMMENT ''Ma lien thong don thuoc quoc gia (chi luu ma, khong luu token)''');
CALL add_col_if_missing('diab_his_sys_clinics', 'default_debt_days', 'INT NOT NULL DEFAULT 14 COMMENT ''Han thanh toan cong no mac dinh (ngay)''');
CALL add_col_if_missing('diab_his_sys_clinics', 'default_petty_cash', 'DECIMAL(15,2) NOT NULL DEFAULT 2000000 COMMENT ''Muc petty cash gui thong bao mac dinh''');

-- 2) Chi nhanh
CALL add_col_if_missing('diab_his_sys_branches', 'short_name', 'VARCHAR(100) NULL COMMENT ''Ten ngan dung tren man hinh''');
CALL add_col_if_missing('diab_his_sys_branches', 'invoice_prefix', 'VARCHAR(30) NULL COMMENT ''Tien to so chung tu, rieng tung chi nhanh''');
CALL add_col_if_missing('diab_his_sys_branches', 'debt_days', 'INT NULL COMMENT ''Ghi de han cong no (NULL = lay mac dinh phap nhan)''');
CALL add_col_if_missing('diab_his_sys_branches', 'petty_cash_limit', 'DECIMAL(15,2) NULL COMMENT ''Ghi de muc petty cash (NULL = lay mac dinh phap nhan)''');
CALL add_col_if_missing('diab_his_sys_branches', 'catalog_source', 'VARCHAR(50) NULL COMMENT ''Nguon cau hinh danh muc: LEGAL_ENTITY hoac ma chi nhanh nguon''');
-- Chi nhanh dang van hanh tu truoc da dung danh muc phap nhan.
UPDATE diab_his_sys_branches SET catalog_source = 'LEGAL_ENTITY'
 WHERE catalog_source IS NULL AND COALESCE(status, 'ACTIVE') IN ('ACTIVE', 'SUSPENDED', 'CLOSED');

-- 3) Ma tran gan quyen
CREATE TABLE IF NOT EXISTS `diab_his_sec_user_branch_roles` (
    `id`          CHAR(36)    NOT NULL,
    `tenant_id`   INT         NOT NULL,
    `user_id`     CHAR(36)    NOT NULL,
    `branch_id`   INT         NULL COMMENT 'NULL = toan phap nhan (chi vai tro cap phap nhan)',
    `role_id`     CHAR(36)    NOT NULL,
    `start_date`  DATE        NOT NULL,
    `end_date`    DATE        NULL,
    `is_active`   TINYINT(1)  NOT NULL DEFAULT 1,
    `created_at`  DATETIME    NOT NULL DEFAULT CURRENT_TIMESTAMP,
    `created_by`  CHAR(36)    NULL,
    `updated_at`  DATETIME    NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    PRIMARY KEY (`id`),
    INDEX `idx_ubr_user`   (`tenant_id`, `user_id`, `is_active`),
    INDEX `idx_ubr_branch` (`tenant_id`, `branch_id`, `is_active`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci
  COMMENT='Gan nguoi dung - chi nhanh - vai tro (nguon hien thi ma tran Nhan su va phan quyen)';

-- Backfill tu du lieu cu: moi (user_branches x user_roles) thanh 1 dong gan quyen.
-- LUU Y: day la SUY DIEN (du lieu cu khong co vai tro theo chi nhanh) — user co n vai tro x m chi nhanh -> n*m dong.
-- Chi lay user_roles cung tenant; go dong suy dien chi thu hoi vai tro that khi khong con dong nao khac cung vai tro.
-- Review r1 M5: vai tro cap phap nhan (admin, ke_toan, quan_ly_he_thong) KHONG gan theo chi nhanh -> 1 dong branch_id NULL;
-- user co vai tro nhung chua co user_branches cung duoc backfill. 9304 sua du lieu cho moi truong da ap ban cu.
INSERT INTO `diab_his_sec_user_branch_roles` (id, tenant_id, user_id, branch_id, role_id, start_date, is_active)
SELECT UUID(), ub.tenant_id, ub.user_id, ub.branch_id, ur.role_id, DATE(ub.created_at), 1
  FROM diab_his_sec_user_branches ub
  JOIN diab_his_sec_user_roles ur ON ur.user_id = ub.user_id COLLATE utf8mb4_0900_ai_ci AND ur.tenant_id = ub.tenant_id
  JOIN diab_his_sec_roles r ON r.id = ur.role_id
 WHERE ub.deleted_at IS NULL
   AND r.code NOT IN ('admin', 'ke_toan', 'quan_ly_he_thong')
   AND NOT EXISTS (SELECT 1 FROM diab_his_sec_user_branch_roles x
                    WHERE x.tenant_id = ub.tenant_id AND x.user_id = ub.user_id AND x.branch_id = ub.branch_id AND x.role_id = ur.role_id);

INSERT INTO `diab_his_sec_user_branch_roles` (id, tenant_id, user_id, branch_id, role_id, start_date, is_active)
SELECT UUID(), ur.tenant_id, ur.user_id, NULL, ur.role_id, CURDATE(), 1
  FROM diab_his_sec_user_roles ur
  JOIN diab_his_sec_roles r ON r.id = ur.role_id
 WHERE r.code IN ('admin', 'ke_toan', 'quan_ly_he_thong')
   AND NOT EXISTS (SELECT 1 FROM diab_his_sec_user_branch_roles x
                    WHERE x.tenant_id = ur.tenant_id AND x.user_id = ur.user_id COLLATE utf8mb4_0900_ai_ci
                      AND x.branch_id IS NULL AND x.role_id = ur.role_id AND x.is_active = 1);

-- 4) Nhat ky thay doi (chi ghi them)
CREATE TABLE IF NOT EXISTS `diab_his_sys_admin_change_logs` (
    `id`            CHAR(36)     NOT NULL,
    `tenant_id`     INT          NOT NULL,
    `changed_at`    DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    `actor_user_id` CHAR(36)     NULL,
    `actor_name`    VARCHAR(200) NULL,
    `change_type`   VARCHAR(40)  NOT NULL COMMENT 'ASSIGN_ROLE|REVOKE_ROLE|SELF_ASSIGN_DENIED|LEGAL_CONFIG|BRANCH_STATUS|BRANCH_PRICE|BRANCH_CATALOG',
    `object_label`  VARCHAR(300) NULL,
    `branch_id`     INT          NULL,
    `old_value`     VARCHAR(500) NULL,
    `new_value`     VARCHAR(500) NULL,
    PRIMARY KEY (`id`),
    INDEX `idx_acl_tenant_time` (`tenant_id`, `changed_at`),
    INDEX `idx_acl_branch` (`tenant_id`, `branch_id`, `changed_at`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci
  COMMENT='Nhat ky thay doi quan tri (chi doc, khong sua/xoa)';

-- 5) Nhat ky truy cap ho so benh nhan lien chi nhanh (chi ghi ai xem ho so nao, luc nao)
CREATE TABLE IF NOT EXISTS `diab_his_sec_patient_access_logs` (
    `id`               CHAR(36)     NOT NULL,
    `tenant_id`        INT          NOT NULL,
    `accessed_at`      DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    `viewer_user_id`   CHAR(36)     NULL,
    `viewer_name`      VARCHAR(200) NULL,
    `viewer_branch_id` INT          NULL,
    `action`           VARCHAR(100) NOT NULL,
    `patient_id`       VARCHAR(36)  NULL,
    `patient_label`    VARCHAR(300) NULL,
    `target_branch_id` INT          NULL COMMENT 'Chi nhanh cua luot kham duoc xem',
    `scope_note`       VARCHAR(300) NULL,
    PRIMARY KEY (`id`),
    INDEX `idx_pal_tenant_time` (`tenant_id`, `accessed_at`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci
  COMMENT='Nhat ky truy cap ho so benh nhan cua chi nhanh khac';
