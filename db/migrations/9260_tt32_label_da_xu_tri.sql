-- 9260: sua nhan "Da xu ly" -> "Da xu tri" o mau he thong "Benh an ngoai tru (TT32)". Khong dong den benh an da luu. Idempotent.
SET NAMES utf8mb4;

UPDATE diab_his_cli_emr_templates
SET structured_json = CAST(REPLACE(CAST(structured_json AS CHAR), '5. Đã xử lý (thuốc, chăm sóc)', '5. Đã xử trí (thuốc, chăm sóc)') AS JSON),
    updated_at = NOW()
WHERE id = 'aaaaaaaa-0004-0000-0000-000000000004' AND is_system = 1
  AND CAST(structured_json AS CHAR) LIKE '%5. Đã xử lý (thuốc, chăm sóc)%';
