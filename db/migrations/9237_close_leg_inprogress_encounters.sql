-- Migration 9237 (2026-11-10): Dong cac luot kham legacy (LEG) con ket IN_PROGRESS.
--
-- VAN DE: 59 luot kham import tu SUNS (encounter_no LIKE 'LEG-%') con o trang thai
-- IN_PROGRESS -> dashboard "Dang cho / dang kham" hien 0/59 (sai: day la luot lich su
-- da kham xong, khong phai dang kham realtime).
--
-- FIX: dua ve trang thai hoan tat DONE + set finished_at = ngay kham that
-- (started_at, fallback created_at). CHI dung luot LEG (encounter_no LIKE 'LEG-%'),
-- KHONG dung luot native (nhap truc tiep tren he thong).
--
-- An toan: backup sang bang phu truoc khi update; idempotent (chay lai khong doi them
-- vi dieu kien status='IN_PROGRESS' khong con thoa).

-- 1) Backup cac dong se bi anh huong (1 lan).
CREATE TABLE IF NOT EXISTS diab_his_enc_encounters_leg_status_bak_9237 (
    id            CHAR(36)    NOT NULL,
    tenant_id     INT         NOT NULL,
    encounter_no  VARCHAR(50) NULL,
    old_status    VARCHAR(30) NULL,
    old_finished_at DATETIME(3) NULL,
    started_at    DATETIME(3) NULL,
    backed_up_at  DATETIME(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
    PRIMARY KEY (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

INSERT IGNORE INTO diab_his_enc_encounters_leg_status_bak_9237
    (id, tenant_id, encounter_no, old_status, old_finished_at, started_at)
SELECT e.id, e.tenant_id, e.encounter_no, e.status, e.finished_at, e.started_at
FROM diab_his_enc_encounters e
WHERE e.encounter_no LIKE 'LEG-%'
  AND e.status = 'IN_PROGRESS'
  AND e.deleted_at IS NULL;

-- 2) Dong luot: IN_PROGRESS -> DONE, set finished_at = ngay kham that.
UPDATE diab_his_enc_encounters e
SET e.status = 'DONE',
    e.finished_at = COALESCE(e.finished_at, e.started_at, e.created_at)
WHERE e.encounter_no LIKE 'LEG-%'
  AND e.status = 'IN_PROGRESS'
  AND e.deleted_at IS NULL;

-- 3) Billing LEG: da kiem tra deu o trang thai PAID (balance=0) — KHONG co hoa don LEG
--    ket trang thai DRAFT/FINALIZED chua thu. Khong can cap nhat. (Neu phat sinh sau nay,
--    xem migration 9236 cho moc thoi gian va bo sung dieu kien tuong tu tai day.)
