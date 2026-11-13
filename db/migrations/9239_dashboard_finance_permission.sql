-- ============================================================
-- Migration: 9239_dashboard_finance_permission
-- Mo ta: Tao quyen "dashboard.finance" cho so lieu tai chinh tren man Tong quan (doanh thu, cong no,
--   doanh thu theo nhom, top bac si/thuoc theo doanh thu). KHONG cap cho role nao -> chi admin
--   (is_super_admin) thay. Truoc day dung chung "report.read" nen bac si/le tan cung thay doanh thu.
--   Muon mo cho ke toan: Quan tri > Phan quyen tick "dashboard.finance". Trang /reports giu report.read.
-- Idempotent: YES (INSERT IGNORE theo code UNIQUE)
-- ============================================================
SET NAMES utf8mb4;

INSERT IGNORE INTO `diab_his_sec_permissions` (`id`, `code`, `resource`, `action`, `description`)
VALUES (UUID(), 'dashboard.finance', 'dashboard', 'finance', 'Xem số liệu doanh thu trên màn Tổng quan');
