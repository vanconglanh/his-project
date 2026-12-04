-- 9275: module Kho dot 3 (K-201, K-207, K-208): engine yeu cau duyet dung chung + bo dem so phieu
--       + cot warehouse_id cho ton theo lo.
--  1) diab_his_pha_approval_requests: mot bang cho PO, GRN, chuyen kho, dieu chinh ton
--     (nguoi lap, nguoi duyet, trang thai, ly do tu choi, han 1 ngay, duyet thay).
--  2) diab_his_pha_approval_logs: nhat ky gui duyet / duyet / tu choi / duyet thay / thu hoi.
--  3) diab_his_pha_doc_counters: bo dem so phieu PO/GRN/CK/YC/DC theo tenant.
--  4) diab_his_pha_stock.warehouse_id: ton theo kho + lo (dong cu NULL = kho cua chi nhanh branch_id).
-- Chi them, idempotent.
SET NAMES utf8mb4;

CREATE TABLE IF NOT EXISTS diab_his_pha_approval_requests (
  id              CHAR(36)      NOT NULL,
  tenant_id       INT           NOT NULL,
  doc_type        VARCHAR(20)   NOT NULL COMMENT 'PO|GRN|TRANSFER|ADJUSTMENT',
  doc_id          CHAR(36)      NOT NULL,
  doc_no          VARCHAR(50)   NULL,
  warehouse_id    INT           NULL,
  warehouse_label VARCHAR(100)  NULL COMMENT 'vd KHO-TONG hoac KHO-TONG -> KHO-D1',
  maker_id        CHAR(36)      NULL,
  maker_name      VARCHAR(200)  NULL,
  status          VARCHAR(20)   NOT NULL DEFAULT 'PENDING' COMMENT 'PENDING|APPROVED|REJECTED|CANCELLED',
  submitted_at    DATETIME      NOT NULL COMMENT 'UTC',
  due_at          DATETIME      NOT NULL COMMENT 'UTC, submitted_at + 1 ngay',
  decided_by      CHAR(36)      NULL,
  decided_by_name VARCHAR(200)  NULL,
  decided_at      DATETIME      NULL,
  reject_reason   VARCHAR(1000) NULL,
  is_override     TINYINT(1)    NOT NULL DEFAULT 0 COMMENT '1 = quan ly he thong duyet thay khi qua han',
  escalated_at    DATETIME      NULL,
  created_at      DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
  updated_at      DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (id),
  INDEX idx_appr_queue (tenant_id, status, submitted_at),
  INDEX idx_appr_doc (tenant_id, doc_type, doc_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Yeu cau duyet phieu kho (engine chung)';

CREATE TABLE IF NOT EXISTS diab_his_pha_approval_logs (
  id            BIGINT        NOT NULL AUTO_INCREMENT,
  tenant_id     INT           NOT NULL,
  request_id    CHAR(36)      NULL,
  doc_type      VARCHAR(20)   NOT NULL,
  doc_id        CHAR(36)      NOT NULL,
  action        VARCHAR(30)   NOT NULL COMMENT 'SUBMIT|APPROVE|OVERRIDE_APPROVE|REJECT|RECALL|MARK_SENT|CANCEL|RECEIVE',
  actor_id      CHAR(36)      NULL,
  actor_name    VARCHAR(200)  NULL,
  reason        VARCHAR(1000) NULL,
  before_status VARCHAR(30)   NULL,
  after_status  VARCHAR(30)   NULL,
  created_at    DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (id),
  INDEX idx_appr_log_doc (tenant_id, doc_type, doc_id, created_at)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Nhat ky thao tac duyet phieu kho';

CREATE TABLE IF NOT EXISTS diab_his_pha_doc_counters (
  tenant_id INT         NOT NULL,
  prefix    VARCHAR(10) NOT NULL,
  last_no   BIGINT      NOT NULL DEFAULT 0,
  PRIMARY KEY (tenant_id, prefix)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Bo dem so phieu kho';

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

CALL add_col_if_missing('diab_his_pha_stock', 'warehouse_id', 'INT NULL');

DROP PROCEDURE IF EXISTS add_col_if_missing;

-- Index ton theo kho + hang + lo
DROP PROCEDURE IF EXISTS add_idx_if_missing;
DELIMITER $$
CREATE PROCEDURE add_idx_if_missing(IN p_table VARCHAR(64), IN p_idx VARCHAR(64), IN p_cols VARCHAR(300))
BEGIN
  IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS
                 WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = p_table AND INDEX_NAME = p_idx) THEN
    SET @s = CONCAT('ALTER TABLE `', p_table, '` ADD INDEX `', p_idx, '` (', p_cols, ')');
    PREPARE st FROM @s; EXECUTE st; DEALLOCATE PREPARE st;
  END IF;
END$$
DELIMITER ;
CALL add_idx_if_missing('diab_his_pha_stock', 'idx_stock_wh_drug_lot', 'tenant_id, warehouse_id, drug_id, lot_number');
DROP PROCEDURE IF EXISTS add_idx_if_missing;
