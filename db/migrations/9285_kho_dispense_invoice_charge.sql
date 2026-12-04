-- 9285: module Kho theo Figma, dot 6 (07.1 Ke don/Hoa don, 07.2 Phat thuoc).
--  1) diab_his_pha_dispense_items.stock_id: luu dung dong ton (lo + kho chi nhanh) da tru,
--     de hoan tra cong lai DUNG lo do (truoc day cong theo drug + so lo -> co the cong nham kho khac).
--  2) diab_his_pha_prescription_items: tinh trang thu tien theo dong (K-404/K-405):
--     charge_status CHARGE (dang thu) | NO_CHARGE (Khong thu) + ly do, nguoi/thoi diem.
--     Dong Khong thu: khong tinh tong, khong tru kho, khong vao hang cho phat.
--  3) diab_his_pha_prescriptions.rx_kind: THUOC | TPCN (K-403 toa TPCN rieng).
-- Khong sua du lieu cu (mac dinh CHARGE / THUOC). Idempotent.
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

CALL add_col_if_missing('diab_his_pha_dispense_items', 'stock_id', 'VARCHAR(36) NULL');
CALL add_col_if_missing('diab_his_pha_prescription_items', 'charge_status', "VARCHAR(12) NOT NULL DEFAULT 'CHARGE'");
CALL add_col_if_missing('diab_his_pha_prescription_items', 'no_charge_reason', 'VARCHAR(255) NULL');
CALL add_col_if_missing('diab_his_pha_prescription_items', 'no_charge_by', 'CHAR(36) NULL');
CALL add_col_if_missing('diab_his_pha_prescription_items', 'no_charge_at', 'DATETIME NULL');
CALL add_col_if_missing('diab_his_pha_prescriptions', 'rx_kind', "VARCHAR(10) NOT NULL DEFAULT 'THUOC'");

DROP PROCEDURE IF EXISTS add_col_if_missing;
