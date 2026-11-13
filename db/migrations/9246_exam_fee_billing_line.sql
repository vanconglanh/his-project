-- ============================================================
-- Migration: 9246_exam_fee_billing_line
-- Muc dich: Quy tac nghiep vu PHI KHAM - moi luot kham (encounter) luon co 1 dong
--   phi kham tren hoa don; thu ngan dieu chinh duoc (doi loai kham / sua don gia /
--   giam gia %), khong duoc xoa han dong nay.
--   1) diab_his_enc_encounters.exam_service_id CHAR(36) NULL
--      - snapshot dich vu kham cua LUOT (uu tien theo luot), copy tu patient.exam_service_id
--        luc tiep don / check-in. Fallback khi tinh hoa don: encounter -> patient -> KBTH.
--   2) diab_his_bil_billing_items.is_exam_fee TINYINT(1) NOT NULL DEFAULT 0
--      - danh dau dong phi kham (cam xoa, luon hien thi).
--   3) diab_his_bil_billing_items.adjust_reason VARCHAR(500) NULL
--      - ly do thu ngan dieu chinh dong phi kham (luu kem, ngoai audit log).
-- Idempotent: YES (procedure check information_schema; MySQL 8.0.23 khong ho tro ADD COLUMN IF NOT EXISTS)
-- Khong dung du lieu LEG import (chi them cot, khong tao dong phi kham cho luot cu).
-- ============================================================
SET NAMES utf8mb4;

DROP PROCEDURE IF EXISTS add_col_if_missing_9246;
DELIMITER $$
CREATE PROCEDURE add_col_if_missing_9246(IN p_table VARCHAR(100), IN p_col VARCHAR(100), IN p_def VARCHAR(400))
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = p_table AND COLUMN_NAME = p_col
    ) THEN
        SET @sql = CONCAT('ALTER TABLE `', p_table, '` ADD COLUMN `', p_col, '` ', p_def);
        PREPARE stmt FROM @sql;
        EXECUTE stmt;
        DEALLOCATE PREPARE stmt;
    END IF;
END$$
DELIMITER ;

CALL add_col_if_missing_9246('diab_his_enc_encounters', 'exam_service_id',
    'CHAR(36) NULL COMMENT "Dich vu kham cua luot (snapshot tu patient.exam_service_id luc check-in)"');
CALL add_col_if_missing_9246('diab_his_bil_billing_items', 'is_exam_fee',
    'TINYINT(1) NOT NULL DEFAULT 0 COMMENT "Dong phi kham (cam xoa, luon hien thi)"');
CALL add_col_if_missing_9246('diab_his_bil_billing_items', 'adjust_reason',
    'VARCHAR(500) NULL COMMENT "Ly do thu ngan dieu chinh dong phi kham"');

DROP PROCEDURE IF EXISTS add_col_if_missing_9246;

-- Rollback:
-- ALTER TABLE diab_his_enc_encounters DROP COLUMN exam_service_id;
-- ALTER TABLE diab_his_bil_billing_items DROP COLUMN is_exam_fee;
-- ALTER TABLE diab_his_bil_billing_items DROP COLUMN adjust_reason;
