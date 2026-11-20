-- =============================================================================
-- 9249_fix_label_dau_gai_den.sql
-- Nguon: Feedback HIS-010 - "sai chinh ta gai den" tren phieu benh an beo phi (SUNS).
-- Bug that: label field 'dau_gai_den' dang la "Dau gai den" (seed 9240, giu lai o 9243).
-- "Dau" (pain) sai - day la DAU HIEU da gai den (acanthosis nigricans, ICD L83 trong repo
-- ghi "Benh gai den"), khong phai con dau. Sua label thanh "Dau gai den" -> "Dau gai den"
-- (dung dau sac: "Dau hieu gai den" rut gon = "Dau gai den").
-- Gia dinh: dung "Dau gai den" (dau hieu lam sang) de hop ngu canh phieu kham Co/Khong.
-- KHONG doi key 'dau_gai_den' -> structured_values_json da nhap van map dung.
-- Idempotent: YES (REPLACE co dieu kieu LIKE, chay lai khong con chuoi cu).
-- Phu thuoc: chay SAU 9240 va 9243.
-- =============================================================================
SET NAMES utf8mb4;

UPDATE diab_his_cli_emr_templates
SET structured_json = REPLACE(structured_json,
        '"label":"Đau gai đen"', '"label":"Dấu gai đen"')
WHERE structured_json LIKE '%"label":"Đau gai đen"%';

-- Rollback:
--   UPDATE diab_his_cli_emr_templates
--   SET structured_json = REPLACE(structured_json,
--           '"label":"Dấu gai đen"', '"label":"Đau gai đen"')
--   WHERE structured_json LIKE '%"label":"Dấu gai đen"%';
