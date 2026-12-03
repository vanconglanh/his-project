-- 9278: module Kho dot 4 (K-301..K-304): chuyen kho theo kho + yeu cau xin hang.
--  1) diab_his_pha_stock_transfers: kho di / kho den (pha_warehouses), yeu cau goc, ghi chu nhan;
--     from_branch_id/to_branch_id cho phep NULL (kho tong khong thuoc chi nhanh). Phieu cu giu nguyen.
--  2) diab_his_pha_stock_transfer_items: ly do lech khi nhan.
--  3) diab_his_pha_stock_requests (+ _items): yeu cau xin hang chi nhanh -> kho tong
--     (DRAFT|SUBMITTED|PARTIAL|FULFILLED|REJECTED), SL da chuyen tu tinh theo phieu chuyen.
--  4) Quyen stock_request.read/create/process; gan admin, duoc_si (read/create/process - process chi khi duoc gan kho tong), ke_toan (stock_transfer.read/approve).
-- Chi them/noi long, idempotent.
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
CALL add_col_if_missing('diab_his_pha_stock_transfers', 'from_warehouse_id', 'INT NULL');
CALL add_col_if_missing('diab_his_pha_stock_transfers', 'to_warehouse_id', 'INT NULL');
CALL add_col_if_missing('diab_his_pha_stock_transfers', 'request_id', 'CHAR(36) NULL');
CALL add_col_if_missing('diab_his_pha_stock_transfers', 'receive_note', 'VARCHAR(500) NULL');
CALL add_col_if_missing('diab_his_pha_stock_transfers', 'submitted_at', 'DATETIME NULL');
CALL add_col_if_missing('diab_his_pha_stock_transfer_items', 'receive_diff_reason', 'VARCHAR(300) NULL');
DROP PROCEDURE IF EXISTS add_col_if_missing;

DROP PROCEDURE IF EXISTS _kho_transfer_nullable_branch;
DELIMITER $$
CREATE PROCEDURE _kho_transfer_nullable_branch()
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE()
             AND TABLE_NAME = 'diab_his_pha_stock_transfers' AND COLUMN_NAME = 'from_branch_id' AND IS_NULLABLE = 'NO') THEN
    ALTER TABLE diab_his_pha_stock_transfers MODIFY COLUMN from_branch_id INT NULL, MODIFY COLUMN to_branch_id INT NULL;
  END IF;
END$$
DELIMITER ;
CALL _kho_transfer_nullable_branch();
DROP PROCEDURE IF EXISTS _kho_transfer_nullable_branch;

CREATE TABLE IF NOT EXISTS diab_his_pha_stock_requests (
  id                       CHAR(36)     NOT NULL,
  tenant_id                INT          NOT NULL,
  request_no               VARCHAR(30)  NOT NULL,
  requesting_warehouse_id  INT          NOT NULL COMMENT 'Kho chi nhanh xin hang',
  supplying_warehouse_id   INT          NOT NULL COMMENT 'Kho tong',
  status                   VARCHAR(20)  NOT NULL DEFAULT 'DRAFT' COMMENT 'DRAFT|SUBMITTED|PARTIAL|FULFILLED|REJECTED',
  need_by                  DATE         NULL,
  note                     VARCHAR(500) NULL,
  reject_reason            VARCHAR(500) NULL,
  maker_id                 CHAR(36)     NULL,
  submitted_at             DATETIME     NULL,
  decided_by               CHAR(36)     NULL,
  decided_at               DATETIME     NULL,
  created_at               DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
  updated_at               DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  deleted_at               DATETIME     NULL,
  PRIMARY KEY (id),
  UNIQUE KEY uq_stock_request_no (tenant_id, request_no),
  INDEX idx_stock_request_wh (tenant_id, requesting_warehouse_id, status)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Yeu cau xin hang chi nhanh -> kho tong';

CREATE TABLE IF NOT EXISTS diab_his_pha_stock_request_items (
  id              CHAR(36)      NOT NULL,
  tenant_id       INT           NOT NULL,
  request_id      CHAR(36)      NOT NULL,
  drug_id         CHAR(36)      NOT NULL,
  qty_requested   DECIMAL(15,3) NOT NULL COMMENT 'DV dung',
  qty_transferred DECIMAL(15,3) NOT NULL DEFAULT 0 COMMENT 'DV dung, tu tinh tu phieu chuyen da duyet',
  note            VARCHAR(300)  NULL,
  created_at      DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (id),
  INDEX idx_stock_request_items (tenant_id, request_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Dong yeu cau xin hang';

INSERT INTO diab_his_sec_permissions (id, code, resource, action, description, created_at)
SELECT UUID(), t.code, 'stock_request', SUBSTRING_INDEX(t.code, '.', -1), t.descr, NOW()
FROM (
  SELECT 'stock_request.read' AS code, 'Xem yeu cau xin hang' AS descr UNION ALL
  SELECT 'stock_request.create', 'Lap/gui yeu cau xin hang (kho chi nhanh)' UNION ALL
  SELECT 'stock_request.process', 'Kho tong xu ly yeu cau xin hang: lap phieu chuyen, tu choi'
) t
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sec_permissions p WHERE p.code = t.code);

DROP PROCEDURE IF EXISTS _kho_grant;
DELIMITER $$
CREATE PROCEDURE _kho_grant(IN p_role VARCHAR(50), IN p_perm VARCHAR(100))
BEGIN
  INSERT INTO diab_his_sec_role_permissions (role_id, permission_id)
  SELECT r.id, p.id FROM diab_his_sec_roles r JOIN diab_his_sec_permissions p ON p.code = p_perm
  WHERE r.code = p_role AND r.tenant_id IS NULL
    AND NOT EXISTS (SELECT 1 FROM diab_his_sec_role_permissions rp WHERE rp.role_id = r.id AND rp.permission_id = p.id);
END$$
DELIMITER ;
CALL _kho_grant('admin', 'stock_request.read');
CALL _kho_grant('admin', 'stock_request.create');
CALL _kho_grant('admin', 'stock_request.process');
CALL _kho_grant('duoc_si', 'stock_request.read');
CALL _kho_grant('duoc_si', 'stock_request.create');
-- duoc_si xu ly yeu cau chi khi duoc gan vao kho tong (kiem o server)
CALL _kho_grant('duoc_si', 'stock_request.process');
CALL _kho_grant('ke_toan', 'stock_transfer.read');
CALL _kho_grant('ke_toan', 'stock_transfer.approve');
DROP PROCEDURE IF EXISTS _kho_grant;
