-- 9267: module Kho theo Figma (27/11/2026), dot 1: Danh muc hang hoa + Cau hinh kho.
--  1) diab_his_pha_drugs: loai hang (THUOC/TPCN/VATTU), quy cach dong goi + he so,
--     gia ban theo quy cach (co co ghi de), ton toi thieu, theo doi lo/HSD,
--     muc dich Tinh kho / Dich vu (HIS-047), thong tin rieng TPCN.
--  2) Bo dem ma hang tu sinh TH/TP/VT theo tenant.
--  3) Danh muc ma DRUG_UNIT (don vi su dung) va PACK_UNIT (don vi dong goi).
--  4) pha_warehouses: co kho tong, trang thai; bang gan nhan su theo kho.
-- Khong doi ma hang cu. Idempotent.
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

CALL add_col_if_missing('diab_his_pha_drugs', 'item_type', "VARCHAR(10) NOT NULL DEFAULT 'THUOC'");
CALL add_col_if_missing('diab_his_pha_drugs', 'pack_unit', 'VARCHAR(30) NULL');
CALL add_col_if_missing('diab_his_pha_drugs', 'pack_factor', 'INT NOT NULL DEFAULT 1');
CALL add_col_if_missing('diab_his_pha_drugs', 'pack_desc', 'VARCHAR(100) NULL');
CALL add_col_if_missing('diab_his_pha_drugs', 'pack_price', 'DECIMAL(18,2) NULL');
CALL add_col_if_missing('diab_his_pha_drugs', 'pack_price_overridden', 'TINYINT(1) NOT NULL DEFAULT 0');
CALL add_col_if_missing('diab_his_pha_drugs', 'min_stock', 'INT NULL');
CALL add_col_if_missing('diab_his_pha_drugs', 'track_lot', 'TINYINT(1) NOT NULL DEFAULT 1');
-- HIS-047: SALE = Dich vu (dung de ban) | CONSUME = Tinh kho (tru kho theo dich vu y te thuc hien, khong ban le)
CALL add_col_if_missing('diab_his_pha_drugs', 'usage_kind', "VARCHAR(10) NOT NULL DEFAULT 'SALE'");
CALL add_col_if_missing('diab_his_pha_drugs', 'tpcn_ingredients', 'TEXT NULL');
CALL add_col_if_missing('diab_his_pha_drugs', 'tpcn_announce_no', 'VARCHAR(100) NULL');
CALL add_col_if_missing('diab_his_pha_drugs', 'storage_condition', 'VARCHAR(255) NULL');
CALL add_col_if_missing('diab_his_pha_drugs', 'mandatory_warning', 'VARCHAR(500) NULL');
CALL add_col_if_missing('diab_his_pha_drugs', 'allow_retail', 'TINYINT(1) NOT NULL DEFAULT 0');

CALL add_col_if_missing('pha_warehouses', 'is_central', 'TINYINT(1) NOT NULL DEFAULT 0');
CALL add_col_if_missing('pha_warehouses', 'is_active', 'TINYINT(1) NOT NULL DEFAULT 1');

DROP PROCEDURE IF EXISTS add_col_if_missing;

CREATE TABLE IF NOT EXISTS diab_his_pha_item_code_counters (
  tenant_id  INT         NOT NULL,
  prefix     VARCHAR(5)  NOT NULL,
  last_no    INT         NOT NULL DEFAULT 0,
  updated_at DATETIME    NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (tenant_id, prefix)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci
  COMMENT='Bo dem ma hang tu sinh TH/TP/VT';

CREATE TABLE IF NOT EXISTS diab_his_pha_warehouse_staff (
  id           INT         NOT NULL AUTO_INCREMENT,
  tenant_id    INT         NOT NULL,
  warehouse_id INT         NOT NULL,
  user_id      CHAR(36)    NOT NULL,
  duty         VARCHAR(20) NOT NULL DEFAULT 'MAKER' COMMENT 'MAKER lap phieu | APPROVER duyet | DELEGATE duyet thay',
  created_at   DATETIME    NOT NULL DEFAULT CURRENT_TIMESTAMP,
  created_by   CHAR(36)    NULL,
  PRIMARY KEY (id),
  UNIQUE KEY uq_wh_staff (tenant_id, warehouse_id, user_id, duty),
  INDEX idx_wh_staff_user (tenant_id, user_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci
  COMMENT='Gan nhan su theo kho (Cau hinh kho)';

-- Danh muc don vi su dung / don vi dong goi (HIS-045). Ma = ten hien thi de giu tuong thich cot unit cu.
INSERT INTO diab_his_sys_code_master (id, name, sort_order, is_active, is_system)
SELECT x.id, x.name, x.so, 1, 1
FROM (SELECT 'DRUG_UNIT' id, 'Đơn vị sử dụng' name, 141 so
      UNION ALL SELECT 'PACK_UNIT', 'Đơn vị đóng gói', 142) x
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sys_code_master m WHERE m.id = x.id);

INSERT INTO diab_his_sys_code_detail (code_master_id, code, name, sort_order, is_active)
SELECT x.gid, x.code, x.code, x.so, 1
FROM (SELECT 'DRUG_UNIT' gid, 'Viên' code, 1 so
      UNION ALL SELECT 'DRUG_UNIT', 'Ống', 2 UNION ALL SELECT 'DRUG_UNIT', 'Lọ', 3
      UNION ALL SELECT 'DRUG_UNIT', 'Chai', 4 UNION ALL SELECT 'DRUG_UNIT', 'Gói', 5
      UNION ALL SELECT 'DRUG_UNIT', 'Tuýp', 6 UNION ALL SELECT 'DRUG_UNIT', 'Bút', 7
      UNION ALL SELECT 'DRUG_UNIT', 'Ml', 8 UNION ALL SELECT 'DRUG_UNIT', 'Miếng', 9
      UNION ALL SELECT 'DRUG_UNIT', 'Cái', 10 UNION ALL SELECT 'DRUG_UNIT', 'Hộp', 11
      UNION ALL SELECT 'DRUG_UNIT', 'Que', 12 UNION ALL SELECT 'DRUG_UNIT', 'Kim', 13
      UNION ALL SELECT 'PACK_UNIT', 'Hộp', 1 UNION ALL SELECT 'PACK_UNIT', 'Chai', 2
      UNION ALL SELECT 'PACK_UNIT', 'Lọ', 3 UNION ALL SELECT 'PACK_UNIT', 'Vỉ', 4
      UNION ALL SELECT 'PACK_UNIT', 'Túi', 5 UNION ALL SELECT 'PACK_UNIT', 'Thùng', 6
      UNION ALL SELECT 'PACK_UNIT', 'Tuýp', 7 UNION ALL SELECT 'PACK_UNIT', 'Gói', 8) x
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sys_code_detail d WHERE d.code_master_id = x.gid AND d.code = x.code);

-- Quyen cau hinh kho (Quan ly he thong): warehouse.config
INSERT INTO diab_his_sec_permissions (id, code, resource, action, description, created_at)
SELECT UUID(), 'warehouse.config', 'warehouse', 'config', 'Cau hinh kho: kho tong, kho chi nhanh, gan nhan su', NOW()
FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM diab_his_sec_permissions WHERE code = 'warehouse.config');

INSERT INTO diab_his_sec_role_permissions (role_id, permission_id)
SELECT r.id, p.id FROM diab_his_sec_roles r JOIN diab_his_sec_permissions p ON p.code = 'warehouse.config'
WHERE r.code = 'admin' AND r.tenant_id IS NULL
  AND NOT EXISTS (SELECT 1 FROM diab_his_sec_role_permissions rp WHERE rp.role_id = r.id AND rp.permission_id = p.id);
