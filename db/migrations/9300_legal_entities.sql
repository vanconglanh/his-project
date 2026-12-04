-- 9300: Phan cap He thong (tenant) -> Phap nhan -> Chi nhanh -> Kho.
--  Dung lai bang diab_his_sys_clinics lam PHAP NHAN (truoc day deprecated, gan nhu trong).
--  1) Them cot legal_name (ten phap ly in hoa don), tax_code (MST), is_primary (phap nhan chinh), invoice_email.
--  2) Moi tenant chua co phap nhan -> tao 1 phap nhan chinh tu thong tin tenant (company_name/name, tax_code,
--     address, phone, email, cskcb_code).
--  3) Gan clinic_id = phap nhan chinh cho moi chi nhanh dang trong clinic_id.
-- Gia dinh: "Phong kham" trong tai lieu = chi nhanh (co so KCB). Idempotent.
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

CALL add_col_if_missing('diab_his_sys_clinics', 'legal_name', 'VARCHAR(255) NULL COMMENT ''Ten phap nhan in tren hoa don / BHYT''');
CALL add_col_if_missing('diab_his_sys_clinics', 'tax_code', 'VARCHAR(20) NULL COMMENT ''Ma so thue phap nhan''');
CALL add_col_if_missing('diab_his_sys_clinics', 'is_primary', 'TINYINT(1) NOT NULL DEFAULT 0 COMMENT ''Phap nhan chinh cua tenant (1/tenant)''');
CALL add_col_if_missing('diab_his_sys_clinics', 'invoice_email', 'VARCHAR(255) NULL COMMENT ''Email nhan/gui hoa don dien tu''');
CALL add_idx_if_missing('diab_his_sys_clinics', 'idx_clinics_tenant_primary', '(`tenant_id`, `is_primary`)');
CALL add_idx_if_missing('diab_his_sys_branches', 'idx_branches_tenant_clinic', '(`tenant_id`, `clinic_id`)');

-- (2) tao phap nhan chinh cho tenant chua co phap nhan nao
INSERT INTO diab_his_sys_clinics (tenant_id, code, name, legal_name, tax_code, cskcb_code, address, phone, email, is_primary, is_active, created_at, updated_at)
SELECT t.id, 'PN01', COALESCE(NULLIF(t.company_name, ''), t.name), COALESCE(NULLIF(t.company_name, ''), t.name),
       t.tax_code, t.cskcb_code, t.address, t.phone, t.email, 1, 1, NOW(), NOW()
FROM diab_his_sys_tenants t
WHERE t.deleted_at IS NULL
  AND NOT EXISTS (SELECT 1 FROM diab_his_sys_clinics c WHERE c.tenant_id = t.id AND c.deleted_at IS NULL);

-- tenant co phap nhan nhung chua co phap nhan chinh -> dat phap nhan id nho nhat lam chinh
-- (dung bang tam de tranh loi 1093 khi UPDATE tham chieu chinh bang do)
DROP TEMPORARY TABLE IF EXISTS _tmp_9300_primary;
CREATE TEMPORARY TABLE _tmp_9300_primary AS
SELECT tenant_id, MIN(id) AS id FROM diab_his_sys_clinics c
WHERE deleted_at IS NULL
  AND NOT EXISTS (SELECT 1 FROM diab_his_sys_clinics p WHERE p.tenant_id = c.tenant_id AND p.is_primary = 1 AND p.deleted_at IS NULL)
GROUP BY tenant_id;
UPDATE diab_his_sys_clinics c JOIN _tmp_9300_primary t ON t.id = c.id SET c.is_primary = 1;
DROP TEMPORARY TABLE IF EXISTS _tmp_9300_primary;

-- (3) gan chi nhanh dang trong (hoac tro toi phap nhan khong ton tai/khac tenant) cho phap nhan chinh
UPDATE diab_his_sys_branches b
JOIN diab_his_sys_clinics c ON c.tenant_id = b.tenant_id AND c.is_primary = 1 AND c.deleted_at IS NULL
LEFT JOIN diab_his_sys_clinics cur ON cur.id = b.clinic_id AND cur.tenant_id = b.tenant_id AND cur.deleted_at IS NULL
SET b.clinic_id = c.id
WHERE cur.id IS NULL;

DROP PROCEDURE IF EXISTS add_col_if_missing;
DROP PROCEDURE IF EXISTS add_idx_if_missing;
