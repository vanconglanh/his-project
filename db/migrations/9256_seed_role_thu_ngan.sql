-- =============================================================================
-- 9256_seed_role_thu_ngan.sql
-- HIS-014 (Cam chot 21/11, phuong an b): tao VAI TRO RIENG "Thu ngan" (thu_ngan), tach khoi Ke toan.
-- Quyen = cac quyen thu ngan Ke toan dang dung: xem/lap/chot hoa don, in, giam gia/mien phi
-- (billing.discount - 9255), thu tien, QR, in phieu thu, mo/dong ca, xem ca cua minh (cashier.report
-- la quyen cua man ca thu ngan: closing/today, shift), cong no, hoa don dien tu (xem/xuat),
-- thu tien dot CLS + goi; quyen xem toi thieu (benh nhan, dich vu, voucher, goi, chi nhanh, thong bao).
-- KHONG gan: billing.update (toan quyen sua hoa don), billing.void, billing.apply_bhyt,
-- payment.refund/void, einvoice.cancel, cls_round.waive, report.* (bao cao tai chinh cua Ke toan),
-- dashboard.*, bhyt.*, quyen lien chi nhanh. Ke toan GIU NGUYEN quyen (khong go gi).
-- Idempotent: YES (INSERT IGNORE theo code/id + NOT EXISTS khi grant).
-- =============================================================================
SET NAMES utf8mb4;

INSERT IGNORE INTO diab_his_sec_roles
    (id, code, name, description, role_type, tenant_id, is_active, created_at)
SELECT '00000000-0000-0000-0000-000000000009', 'thu_ngan', 'Thu ngân',
       'Lập/chốt hoá đơn, giảm giá/miễn phí, thu tiền, in phiếu thu, mở/đóng ca thu ngân',
       'SYSTEM', NULL, 1, NOW()
FROM DUAL
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sec_roles WHERE code = 'thu_ngan' AND tenant_id IS NULL);

INSERT INTO diab_his_sec_role_permissions (role_id, permission_id)
SELECT r.id, p.id
FROM diab_his_sec_roles r
JOIN diab_his_sec_permissions p ON p.code IN (
    'billing.read', 'billing.create', 'billing.finalize', 'billing.print', 'billing.discount',
    'payment.read', 'payment.collect', 'payment_qr.generate',
    'cashier.shift_open', 'cashier.shift_close', 'cashier.report', 'cashier.print_receipt', 'cashier.debt_view',
    'einvoice.read', 'einvoice.issue',
    'cls_round.read', 'cls_round.pay',
    'package.read', 'package_subscription.read', 'package_subscription.collect',
    'patient.read', 'service.read', 'voucher.read', 'branch.read', 'notification.read'
)
WHERE r.code = 'thu_ngan' AND r.tenant_id IS NULL
  AND NOT EXISTS (SELECT 1 FROM diab_his_sec_role_permissions rp
                  WHERE rp.role_id = r.id AND rp.permission_id = p.id);
