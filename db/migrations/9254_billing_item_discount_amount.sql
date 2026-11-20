-- 9254: Thu ngan giam gia / mien phi theo DONG va theo NHOM danh muc tren hoa don (HIS-014 bo sung).
-- Them cot discount_amount (giam theo so tien) cho dong hoa don; giam % van dung cot discount_percent,
-- ly do dung cot adjust_reason (9246). line_total = max(0, quantity*unit_price*(1-discount_percent/100) - discount_amount).
-- Idempotent: kiem tra information_schema truoc khi ALTER (MySQL 8.0.23 khong co ADD COLUMN IF NOT EXISTS).
SET NAMES utf8mb4;

DROP PROCEDURE IF EXISTS add_col_if_missing_9254;
DELIMITER //
CREATE PROCEDURE add_col_if_missing_9254(IN tbl VARCHAR(64), IN col VARCHAR(64), IN ddl VARCHAR(255))
BEGIN
  IF NOT EXISTS (
    SELECT 1 FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = tbl AND COLUMN_NAME = col
  ) THEN
    SET @s = CONCAT('ALTER TABLE `', tbl, '` ADD COLUMN `', col, '` ', ddl);
    PREPARE st FROM @s;
    EXECUTE st;
    DEALLOCATE PREPARE st;
  END IF;
END //
DELIMITER ;

CALL add_col_if_missing_9254('diab_his_bil_billing_items', 'discount_amount',
  'DECIMAL(18,2) NOT NULL DEFAULT 0 COMMENT ''Giam gia theo so tien tren dong (thu ngan)'' AFTER discount_percent');

DROP PROCEDURE IF EXISTS add_col_if_missing_9254;
