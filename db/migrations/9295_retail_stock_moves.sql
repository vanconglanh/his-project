-- 9295: K-407 ban le TPCN tru kho khi hoa don ban le duoc thu du.
-- Bang diab_his_bil_retail_stock_moves: moi dong = 1 lo da tru cho 1 hoa don ban le (kho chi nhanh, FEFO).
--  - Chong tru hai lan: con dong restored_at IS NULL thi khong tru lai.
--  - Huy hoa don / hoan het tien: cong lai dung lo (lot_number + kho) roi danh dau restored_at.
-- Chi them bang moi, khong sua du lieu cu. Idempotent.
SET NAMES utf8mb4;

CREATE TABLE IF NOT EXISTS `diab_his_bil_retail_stock_moves` (
    `id`            CHAR(36)       NOT NULL PRIMARY KEY,
    `tenant_id`     INT            NOT NULL,
    `billing_id`    CHAR(36)       NOT NULL COMMENT 'Hoa don ban le (diab_his_bil_billing.id)',
    `drug_id`       CHAR(36)       NOT NULL,
    `warehouse_id`  INT            NOT NULL COMMENT 'Kho chi nhanh da tru (pha_warehouses.id)',
    `stock_id`      VARCHAR(36)    NULL     COMMENT 'Dong ton (diab_his_pha_stock.id) luc tru',
    `lot_number`    VARCHAR(50)    NOT NULL,
    `exp_date`      DATE           NULL,
    `quantity`      DECIMAL(12,3)  NOT NULL COMMENT 'So don vi co ban da tru',
    `unit_cost`     DECIMAL(15,2)  NULL,
    `restored_at`   DATETIME       NULL     COMMENT 'Thoi diem cong lai (huy/hoan hoa don)',
    `created_by`    CHAR(36)       NULL,
    `created_at`    DATETIME       NOT NULL DEFAULT CURRENT_TIMESTAMP,
    KEY `ix_retail_moves_billing` (`tenant_id`, `billing_id`, `restored_at`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
