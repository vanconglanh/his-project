-- 9276: module Kho dot 3 (K-202..K-206, Lark HIS-039/HIS-055): PO va GRN theo Figma.
--  1) PO: status ENUM -> VARCHAR(20) (them PENDING/APPROVED), so hop dong, nguoi lap (UUID), gui duyet,
--     duyet, da gui NCC; dong PO luu quy cach + he so tai thoi diem dat; drug_id INT -> CHAR(36) (id hang la UUID).
--  2) GRN: so phieu, trang thai (DRAFT|PENDING|APPROVED; GRN cu = APPROVED vi da cong ton), kho, NCC,
--     hoa don (so, ky hieu, ngay), hop dong, ly do ngoai PO, nguoi lap/duyet, da in, tong tien.
--  3) diab_his_pha_grn_items: dong GRN (DV nhap, he so, SL quy doi, lo, HSD, don gia, VAT, chenh lech, ly do lech,
--     don gia ban KHONG bat buoc - HIS-055).
-- Chi them/noi rong, idempotent. Chay TRUOC khi deploy backend dot 3.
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

-- PO status: ENUM -> VARCHAR (giu gia tri cu)
DROP PROCEDURE IF EXISTS _kho_po_status_varchar;
DELIMITER $$
CREATE PROCEDURE _kho_po_status_varchar()
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE()
             AND TABLE_NAME = 'diab_his_pha_purchase_orders' AND COLUMN_NAME = 'status' AND DATA_TYPE = 'enum') THEN
    ALTER TABLE diab_his_pha_purchase_orders MODIFY COLUMN status VARCHAR(20) NOT NULL DEFAULT 'DRAFT';
  END IF;
  IF EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE()
             AND TABLE_NAME = 'diab_his_pha_purchase_order_items' AND COLUMN_NAME = 'drug_id' AND DATA_TYPE = 'int') THEN
    ALTER TABLE diab_his_pha_purchase_order_items MODIFY COLUMN drug_id CHAR(36) NOT NULL;
  END IF;
END$$
DELIMITER ;
CALL _kho_po_status_varchar();
DROP PROCEDURE IF EXISTS _kho_po_status_varchar;

CALL add_col_if_missing('diab_his_pha_purchase_orders', 'contract_no', 'VARCHAR(100) NULL');
CALL add_col_if_missing('diab_his_pha_purchase_orders', 'maker_id', 'CHAR(36) NULL');
CALL add_col_if_missing('diab_his_pha_purchase_orders', 'submitted_at', 'DATETIME NULL');
CALL add_col_if_missing('diab_his_pha_purchase_orders', 'approved_by', 'CHAR(36) NULL');
CALL add_col_if_missing('diab_his_pha_purchase_orders', 'approved_at', 'DATETIME NULL');
CALL add_col_if_missing('diab_his_pha_purchase_orders', 'sent_at', 'DATETIME NULL');
CALL add_col_if_missing('diab_his_pha_purchase_order_items', 'pack_unit', 'VARCHAR(30) NULL');
CALL add_col_if_missing('diab_his_pha_purchase_order_items', 'pack_factor', 'INT NOT NULL DEFAULT 1');

-- GRN cu da cong ton ngay khi tao -> danh dau APPROVED
CALL add_col_if_missing('diab_his_pha_grn', 'status', "VARCHAR(20) NOT NULL DEFAULT 'APPROVED'");
CALL add_col_if_missing('diab_his_pha_grn', 'grn_no', 'VARCHAR(30) NULL');
CALL add_col_if_missing('diab_his_pha_grn', 'branch_id', 'INT NULL');
CALL add_col_if_missing('diab_his_pha_grn', 'warehouse_id', 'INT NULL');
CALL add_col_if_missing('diab_his_pha_grn', 'supplier_id', 'CHAR(36) NULL');
CALL add_col_if_missing('diab_his_pha_grn', 'invoice_no', 'VARCHAR(50) NULL');
CALL add_col_if_missing('diab_his_pha_grn', 'invoice_series', 'VARCHAR(30) NULL');
CALL add_col_if_missing('diab_his_pha_grn', 'invoice_date', 'DATE NULL');
CALL add_col_if_missing('diab_his_pha_grn', 'contract_no', 'VARCHAR(100) NULL');
CALL add_col_if_missing('diab_his_pha_grn', 'outside_po_reason', 'VARCHAR(500) NULL');
CALL add_col_if_missing('diab_his_pha_grn', 'amount', 'DECIMAL(15,2) NOT NULL DEFAULT 0');
CALL add_col_if_missing('diab_his_pha_grn', 'vat_amount', 'DECIMAL(15,2) NOT NULL DEFAULT 0');
CALL add_col_if_missing('diab_his_pha_grn', 'total_amount', 'DECIMAL(15,2) NOT NULL DEFAULT 0');
CALL add_col_if_missing('diab_his_pha_grn', 'maker_id', 'CHAR(36) NULL');
CALL add_col_if_missing('diab_his_pha_grn', 'submitted_at', 'DATETIME NULL');
CALL add_col_if_missing('diab_his_pha_grn', 'approved_by', 'CHAR(36) NULL');
CALL add_col_if_missing('diab_his_pha_grn', 'approved_at', 'DATETIME NULL');
CALL add_col_if_missing('diab_his_pha_grn', 'printed_at', 'DATETIME NULL');
CALL add_col_if_missing('diab_his_pha_grn', 'deleted_at', 'DATETIME NULL');
DROP PROCEDURE IF EXISTS add_col_if_missing;

-- GRN moi tao sau migration mac dinh DRAFT (backend luon gan status tuong minh)
ALTER TABLE diab_his_pha_grn ALTER COLUMN status SET DEFAULT 'DRAFT';

-- GRN cu chua co so phieu: dat GRN-CU-<8 ky tu id>
UPDATE diab_his_pha_grn SET grn_no = CONCAT('GRN-CU-', LEFT(id, 8)) WHERE grn_no IS NULL;

CREATE TABLE IF NOT EXISTS diab_his_pha_grn_items (
  id             CHAR(36)      NOT NULL,
  tenant_id      INT           NOT NULL,
  grn_id         CHAR(36)      NOT NULL,
  line_no        INT           NOT NULL DEFAULT 1,
  drug_id        CHAR(36)      NOT NULL,
  po_item_id     CHAR(36)      NULL,
  unit_kind      VARCHAR(10)   NOT NULL DEFAULT 'PACK' COMMENT 'PACK = theo quy cach, BASE = theo DV dung',
  unit_name      VARCHAR(30)   NULL,
  pack_factor    INT           NOT NULL DEFAULT 1,
  quantity       DECIMAL(15,3) NOT NULL COMMENT 'SL thuc nhan theo DV nhap',
  base_quantity  DECIMAL(15,3) NOT NULL COMMENT 'SL quy ra DV dung',
  lot_no         VARCHAR(100)  NULL,
  mfg_date       DATE          NULL,
  expiry_date    DATE          NULL,
  unit_price     DECIMAL(15,2) NOT NULL DEFAULT 0 COMMENT 'Don gia theo DV nhap',
  vat_percent    DECIMAL(5,2)  NOT NULL DEFAULT 0,
  amount         DECIMAL(15,2) NOT NULL DEFAULT 0,
  vat_amount     DECIMAL(15,2) NOT NULL DEFAULT 0,
  total_amount   DECIMAL(15,2) NOT NULL DEFAULT 0,
  sale_price     DECIMAL(15,2) NULL COMMENT 'Don gia ban (khong bat buoc, HIS-055)',
  diff_reason    VARCHAR(500)  NULL,
  note           VARCHAR(500)  NULL,
  created_at     DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
  updated_at     DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (id),
  INDEX idx_grn_items_grn (tenant_id, grn_id),
  INDEX idx_grn_items_po_item (tenant_id, po_item_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Dong phieu nhap kho (GRN)';
