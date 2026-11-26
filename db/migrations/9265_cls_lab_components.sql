-- 9265: thanh phan goi xet nghiem in trong ngoac tren phieu chi dinh (HIS-041, Cam chot 26/11/2026).
-- Nhom ma CLS_THANH_PHAN: ma = ma xet nghiem (test_code), ten = danh sach thanh phan, vd "CHOL, TG, HDL-C, LDL-C".
-- Quan ly o Quan tri > Danh muc ma. Chua co dong nao thi phieu chi in ten dich vu. Idempotent.
SET NAMES utf8mb4;

INSERT INTO diab_his_sys_code_master (id, name, sort_order, is_active, is_system)
SELECT 'CLS_THANH_PHAN', 'Thành phần gói xét nghiệm (mã = mã xét nghiệm)', 320, 1, 1
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sys_code_master WHERE id = 'CLS_THANH_PHAN');
