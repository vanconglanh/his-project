-- Migration 9236 (2026-11-10): Sua moc thoi gian hoa don LEG import tu SUNS.
--
-- VAN DE: hoa don legacy (bill_no LIKE 'LEG%') import tu SUNS co created_at = thoi diem
-- chay sync (vd hom nay) thay vi ngay kham/thanh toan that. Hau qua: dashboard "Doanh thu
-- hom nay" gom ca doanh thu lich su (vd 164.930.300d trong khi 0 luot kham hom nay).
-- May man: cot finalized_at DA giu dung ngay kham/thanh toan that (= encounter.started_at).
--
-- FIX DU LIEU: dat created_at = finalized_at cho CHI hoa don LEG co lech ngay.
-- Chi dung mot phia: khong dung voi hoa don thuong (khong co prefix LEG).
--
-- An toan: backup sang bang phu truoc khi update; idempotent (chay lai khong doi them gi
-- vi dieu kien DATE(created_at) <> DATE(finalized_at) khong con thoa).

-- 1) Backup cac dong se bi anh huong (1 lan; khong ghi de neu da ton tai).
CREATE TABLE IF NOT EXISTS diab_his_bil_billing_leg_createdat_bak_9236 (
    id            CHAR(36)    NOT NULL,
    tenant_id     INT         NOT NULL,
    bill_no       VARCHAR(30) NULL,
    old_created_at DATETIME(3) NULL,
    finalized_at  DATETIME(3) NULL,
    backed_up_at  DATETIME(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
    PRIMARY KEY (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

INSERT IGNORE INTO diab_his_bil_billing_leg_createdat_bak_9236
    (id, tenant_id, bill_no, old_created_at, finalized_at)
SELECT b.id, b.tenant_id, b.bill_no, b.created_at, b.finalized_at
FROM diab_his_bil_billing b
WHERE b.bill_no LIKE 'LEG%'
  AND b.finalized_at IS NOT NULL
  AND DATE(b.created_at) <> DATE(b.finalized_at);

-- 2) Cap nhat created_at = finalized_at (ngay kham/thanh toan that).
UPDATE diab_his_bil_billing b
SET b.created_at = b.finalized_at
WHERE b.bill_no LIKE 'LEG%'
  AND b.finalized_at IS NOT NULL
  AND DATE(b.created_at) <> DATE(b.finalized_at);
