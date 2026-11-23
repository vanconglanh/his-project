-- =============================================================================
-- 9258_bv01_year_only_dob_customer_source.sql
-- Benh an ngoai tru BV-01 (Cam chot 23/11, Lanh chot lam luon 24/11):
--  1) diab_his_pat_patients.dob_year_only: benh nhan chi biet nam sinh (date_of_birth luu yyyy-01-01).
--  2) Danh muc nguon khach CUSTOMER_SOURCE (dung bang danh muc ma co san, tenant ghi de duoc);
--     extra.referral_group = Y_TE | TU_DEN -> tu tick "Noi gioi thieu" tren ban in.
-- Chi THEM, khong sua/xoa du lieu cu. Idempotent: YES.
-- Cac o benh an (benh su, kham toan than...) luu trong structured_values_json (da co) -> khong can bang moi,
-- duoc chup version + nam trong payload ky so nhu cac o khac.
-- =============================================================================
SET NAMES utf8mb4;

DROP PROCEDURE IF EXISTS add_col_if_missing_9258;
DELIMITER $$
CREATE PROCEDURE add_col_if_missing_9258(IN p_table VARCHAR(64), IN p_col VARCHAR(64), IN p_def VARCHAR(255))
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
                   WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = p_table AND COLUMN_NAME = p_col) THEN
        SET @ddl = CONCAT('ALTER TABLE `', p_table, '` ADD COLUMN `', p_col, '` ', p_def);
        PREPARE stmt FROM @ddl; EXECUTE stmt; DEALLOCATE PREPARE stmt;
    END IF;
END$$
DELIMITER ;
CALL add_col_if_missing_9258('diab_his_pat_patients', 'dob_year_only',
    'TINYINT(1) NOT NULL DEFAULT 0 COMMENT "1 = chi biet nam sinh, date_of_birth = yyyy-01-01"');
DROP PROCEDURE IF EXISTS add_col_if_missing_9258;

INSERT INTO diab_his_sys_code_master (id, name, sort_order, is_active, is_system)
SELECT 'CUSTOMER_SOURCE', 'Nguồn khách', 200, 1, 1 FROM DUAL
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sys_code_master WHERE id = 'CUSTOMER_SOURCE');

INSERT INTO diab_his_sys_code_detail (code_master_id, code, name, sort_order, is_active, is_system, is_hidden, extra)
SELECT 'CUSTOMER_SOURCE', x.code, x.name, x.so, 1, 1, 0, JSON_OBJECT('referral_group', x.grp)
FROM (SELECT 'WALK_IN' code, 'Vãng lai' name, 1 so, 'TU_DEN' grp
      UNION ALL SELECT 'REFERRAL', 'Giới thiệu', 2, 'Y_TE'
      UNION ALL SELECT 'B2B', 'Doanh nghiệp (B2B)', 3, 'TU_DEN'
      UNION ALL SELECT 'MKT', 'Marketing', 4, 'TU_DEN') x
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sys_code_detail d
                  WHERE d.code_master_id = 'CUSTOMER_SOURCE' AND d.code = x.code AND d.tenant_id IS NULL);
