-- ============================================================
-- Migration: 9242_revoke_dashboard_from_bac_si
-- Mo ta: TAM THOI bac si khong xem man Tong quan (dashboard). Go dashboard.read khoi role bac_si.
--   FE: an menu Tong quan, bac si dang nhap vao thang /encounters, mo "/" tu chuyen ve /encounters.
--   Cap lai sau: Quan tri > Phan quyen tick dashboard.read cho Bac si (hoac INSERT lai).
-- Idempotent: YES
-- ============================================================
SET NAMES utf8mb4;

DELETE rp FROM `diab_his_sec_role_permissions` rp
JOIN `diab_his_sec_roles` r ON r.`id` = rp.`role_id`
JOIN `diab_his_sec_permissions` p ON p.`id` = rp.`permission_id`
WHERE r.`code` = 'bac_si' AND p.`code` = 'dashboard.read';
