-- 9264: hen tai kham theo luot kham (tab Tai kham, Figma 25/11/2026). Idempotent, chi them moi.
SET NAMES utf8mb4;

CREATE TABLE IF NOT EXISTS diab_his_enc_follow_ups (
    id              INT AUTO_INCREMENT PRIMARY KEY,
    tenant_id       INT          NOT NULL,
    branch_id       INT          NULL,
    encounter_id    CHAR(36)     NOT NULL,
    is_enabled      TINYINT(1)   NOT NULL DEFAULT 1,
    days            INT          NOT NULL,
    days_manual     TINYINT(1)   NOT NULL DEFAULT 0 COMMENT '1 = bac si tu sua so ngay/ngay, khong tu cap nhat theo toa',
    follow_up_date  DATE         NOT NULL,
    content         TEXT         NULL,
    appointment_id  INT          NULL COMMENT 'FK -> diab_his_sch_appointments.id',
    created_at      DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    created_by      CHAR(36)     NULL,
    updated_at      DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    updated_by      CHAR(36)     NULL,
    deleted_at      DATETIME     NULL,
    UNIQUE KEY ux_enc_follow_up (tenant_id, encounter_id),
    KEY idx_enc_follow_up_date (tenant_id, follow_up_date)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO diab_his_sys_code_master (id, name, sort_order, is_active, is_system)
SELECT 'HINT_NOI_DUNG_TAI_KHAM', 'Gợi ý nhanh: Nội dung tái khám', 310, 1, 1
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sys_code_master WHERE id = 'HINT_NOI_DUNG_TAI_KHAM');

INSERT INTO diab_his_sys_code_detail (code_master_id, code, name, sort_order, is_active, is_system, is_hidden)
SELECT 'HINT_NOI_DUNG_TAI_KHAM', x.code, x.name, x.so, 1, 1, 0
FROM (SELECT 'H01' code, 'Tái khám theo lịch hẹn' name, 1 so
      UNION ALL SELECT 'H02', 'Mang theo kết quả xét nghiệm', 2
      UNION ALL SELECT 'H03', 'Tái khám sớm nếu đau tăng', 3) x
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sys_code_detail d
                  WHERE d.code_master_id = 'HINT_NOI_DUNG_TAI_KHAM' AND d.code = x.code);
