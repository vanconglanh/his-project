-- ============================================================
-- Migration: 9241_revoke_report_from_bac_si
-- Mo ta: Bac si KHONG duoc xem so lieu kinh doanh/tai chinh. Go cac quyen bao cao khoi role bac_si:
--   report.read (trang /reports: doanh thu, KPI bac si theo doanh thu, cong no...),
--   report.build (tu tao bao cao / dashboard tuy bien / lich gui bao cao - truy van duoc ca doanh thu),
--   report.date_range.extended (chi co y nghia khi co quyen bao cao).
--   Bac si mat menu Bao cao / Trinh tao bao cao / Bang dieu khien / Lich bao cao.
--   Muon cap lai: Quan tri > Phan quyen. Ap dung cho moi tenant (role theo code).
-- Idempotent: YES (DELETE theo dieu kien)
-- ============================================================
SET NAMES utf8mb4;

DELETE rp FROM `diab_his_sec_role_permissions` rp
JOIN `diab_his_sec_roles` r ON r.`id` = rp.`role_id`
JOIN `diab_his_sec_permissions` p ON p.`id` = rp.`permission_id`
WHERE r.`code` = 'bac_si'
  AND p.`code` IN ('report.read', 'report.build', 'report.date_range.extended');

UPDATE `diab_his_sec_permissions`
SET `description` = 'Xem số liệu kinh doanh trên màn Tổng quan (doanh thu, công nợ, lượt khám, bệnh nhân mới/tái khám)'
WHERE `code` = 'dashboard.finance';
