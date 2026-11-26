-- 9263: tab Chi dinh theo Figma (25/11/2026).
--  1) So luong cho tung chi dinh XN/CDHA (mac dinh 1, du lieu cu giu nguyen tien).
--  2) Bang chi dinh truoc (FOLLOW_UP: theo ngay tai kham; DATE: ngay rieng, luot khong kham).
-- Can ap TRUOC khi chay backend moi. Idempotent.
SET NAMES utf8mb4;

CALL add_col_if_missing('diab_his_cli_lab_orders', 'quantity', 'INT NOT NULL DEFAULT 1 COMMENT ''So luong chi dinh''');
CALL add_col_if_missing('diab_his_cli_rad_orders', 'quantity', 'INT NOT NULL DEFAULT 1 COMMENT ''So luong chi dinh''');

CREATE TABLE IF NOT EXISTS diab_his_enc_planned_services (
    id                     CHAR(36)     NOT NULL,
    tenant_id              INT          NOT NULL,
    encounter_id           CHAR(36)     NOT NULL COMMENT 'Luot kham da chi dinh truoc',
    patient_id             CHAR(36)     NOT NULL,
    kind                   VARCHAR(8)   NOT NULL COMMENT 'LAB | RAD',
    code                   VARCHAR(50)  NOT NULL,
    name                   VARCHAR(300) NOT NULL,
    quantity               INT          NOT NULL DEFAULT 1,
    note                   TEXT         NULL,
    is_free                TINYINT(1)   NOT NULL DEFAULT 0,
    mode                   VARCHAR(16)  NOT NULL COMMENT 'FOLLOW_UP | DATE',
    planned_date           DATE         NULL COMMENT 'Chi dung cho DATE; FOLLOW_UP tinh theo lich tai kham luc doc',
    status                 VARCHAR(16)  NOT NULL DEFAULT 'PLANNED' COMMENT 'PLANNED | CANCELLED | CONVERTED',
    converted_encounter_id CHAR(36)     NULL,
    converted_order_id     CHAR(36)     NULL,
    converted_billing_id   CHAR(36)     NULL,
    created_at             DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by             CHAR(36)     NULL,
    updated_at             DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    updated_by             CHAR(36)     NULL,
    deleted_at             DATETIME     NULL,
    deleted_by             CHAR(36)     NULL,
    PRIMARY KEY (id),
    INDEX idx_planned_encounter (tenant_id, encounter_id, status),
    INDEX idx_planned_patient (tenant_id, patient_id, status)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Dich vu chi dinh truoc cho lan sau';
