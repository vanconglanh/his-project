-- 9262: tab Xu tri thuoc theo Figma (25/11/2026).
--  1) Thuoc ngoai danh muc: prescription_items.drug_id cho phep NULL (ten luu o drug_name).
--  2) Cot moi: don vi lieu, SL sua tay, thu tu dong; don: ghi chu di ung, TG dung chung.
--  3) Bang toa mau (rieng tung bac si, giong chi dinh mau 9210).
--  4) Goi y Loi dan BS, Cach dung (nhom HINT_*), quan ly o Quan tri > Danh muc ma.
-- Idempotent. Ap TRUOC khi deploy backend.
SET NAMES utf8mb4;

DROP PROCEDURE IF EXISTS add_col_9262;
DELIMITER $$
CREATE PROCEDURE add_col_9262(IN p_table VARCHAR(100), IN p_col VARCHAR(100), IN p_def VARCHAR(500))
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.columns
                   WHERE table_schema = DATABASE() AND table_name = p_table AND column_name = p_col) THEN
        SET @s = CONCAT('ALTER TABLE `', p_table, '` ADD COLUMN `', p_col, '` ', p_def);
        PREPARE st FROM @s; EXECUTE st; DEALLOCATE PREPARE st;
    END IF;
END$$
DELIMITER ;

CALL add_col_9262('diab_his_pha_prescription_items', 'dose_unit', 'VARCHAR(50) NULL');
CALL add_col_9262('diab_his_pha_prescription_items', 'is_manual_quantity', 'TINYINT(1) NOT NULL DEFAULT 0');
CALL add_col_9262('diab_his_pha_prescription_items', 'sort_order', 'INT NOT NULL DEFAULT 0');
CALL add_col_9262('diab_his_pha_prescriptions', 'allergy_note', 'TEXT NULL');
CALL add_col_9262('diab_his_pha_prescriptions', 'default_days', 'INT NULL');
DROP PROCEDURE IF EXISTS add_col_9262;

DROP PROCEDURE IF EXISTS nullable_drug_9262;
DELIMITER $$
CREATE PROCEDURE nullable_drug_9262()
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.columns
               WHERE table_schema = DATABASE() AND table_name = 'diab_his_pha_prescription_items'
                 AND column_name = 'drug_id' AND is_nullable = 'NO') THEN
        ALTER TABLE diab_his_pha_prescription_items
            MODIFY COLUMN drug_id CHAR(36) NULL COMMENT 'FK -> diab_his_pha_drugs.id; NULL = thuoc ngoai danh muc';
    END IF;
END$$
DELIMITER ;
CALL nullable_drug_9262();
DROP PROCEDURE IF EXISTS nullable_drug_9262;

CREATE TABLE IF NOT EXISTS diab_his_pha_prescription_templates (
    id CHAR(36) NOT NULL PRIMARY KEY,
    tenant_id INT NOT NULL,
    doctor_id CHAR(36) NOT NULL,
    name VARCHAR(200) NOT NULL,
    items_json LONGTEXT NOT NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by CHAR(36) NULL,
    updated_at DATETIME NULL ON UPDATE CURRENT_TIMESTAMP,
    updated_by CHAR(36) NULL,
    deleted_at DATETIME NULL,
    INDEX idx_pres_templates_doctor (tenant_id, doctor_id, deleted_at)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO diab_his_sys_code_master (id, name, sort_order, is_active, is_system)
SELECT x.id, x.name, x.so, 1, 1
FROM (SELECT 'HINT_LOI_DAN_BS' id, 'Gợi ý nhanh: Lời dặn bác sĩ' name, 310 so
      UNION ALL SELECT 'HINT_CACH_DUNG', 'Gợi ý nhanh: Cách dùng thuốc', 311) x
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sys_code_master m WHERE m.id = x.id);

INSERT INTO diab_his_sys_code_detail (code_master_id, code, name, sort_order, is_active, is_system, is_hidden)
SELECT x.gid, x.code, x.name, x.so, 1, 1, 0
FROM (SELECT 'HINT_LOI_DAN_BS' gid, 'H01' code, 'Tái khám nếu đau tăng hoặc có phản ứng với thuốc' name, 1 so
      UNION ALL SELECT 'HINT_LOI_DAN_BS', 'H02', 'Uống thuốc đúng giờ, đủ liều', 2
      UNION ALL SELECT 'HINT_LOI_DAN_BS', 'H03', 'Theo dõi đường huyết tại nhà', 3
      UNION ALL SELECT 'HINT_CACH_DUNG', 'H01', 'Uống sau ăn', 1
      UNION ALL SELECT 'HINT_CACH_DUNG', 'H02', 'Uống sau ăn no', 2
      UNION ALL SELECT 'HINT_CACH_DUNG', 'H03', 'Uống trước ăn', 3
      UNION ALL SELECT 'HINT_CACH_DUNG', 'H04', 'Uống trong bữa ăn', 4
      UNION ALL SELECT 'HINT_CACH_DUNG', 'H05', 'Tiêm dưới da', 5
      UNION ALL SELECT 'HINT_CACH_DUNG', 'H06', 'Bôi ngoài da', 6) x
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sys_code_detail d
                  WHERE d.code_master_id = x.gid AND d.code = x.code AND d.tenant_id IS NULL);
