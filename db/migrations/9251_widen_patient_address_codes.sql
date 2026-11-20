-- 9251: Noi rong cot dia chi benh nhan (province/district/ward) tu VARCHAR(10) len VARCHAR(100).
-- Ly do: o "Ma tinh/thanh" la o nhap tu do; nguoi dung go ten tinh (vd "Ho Chi Minh") hoac quet CCCD
-- -> vuot 10 ky tu -> "Data too long for column 'province_code'" -> tao benh nhan bao "Loi he thong".
-- Idempotent: MODIFY COLUMN chay lai nhieu lan khong sao.
ALTER TABLE diab_his_pat_patients
  MODIFY COLUMN `province_code` VARCHAR(100) NULL COMMENT 'Mã/tên tỉnh/thành',
  MODIFY COLUMN `district_code` VARCHAR(100) NULL COMMENT 'Mã/tên quận/huyện',
  MODIFY COLUMN `ward_code`     VARCHAR(100) NULL COMMENT 'Mã/tên phường/xã';
