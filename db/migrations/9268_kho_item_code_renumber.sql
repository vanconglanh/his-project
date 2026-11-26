-- 9268: module Kho theo Figma, K-102/K-104 + Lark HIS-044 (Cam chot 27/11/2026: "doi luon").
--  1) Ba ma Asta (AstaMega, AstaPelli, Astaviton) chuyen tu Ke don sang TPCN, cho ban le.
--  2) Doi toan bo ma hang cu sang dinh dang tu sinh TH/TP/VT + so thu tu (theo thu tu ma cu tang dan).
--     Ma cu giu o cot legacy_code; XML BHYT van xuat ma cu cho hang co legacy_code.
--  3) Dong bo bo dem diab_his_pha_item_code_counters.
-- Idempotent: hang da dung dinh dang TH/TP/VT + so thi khong doi lai.
SET NAMES utf8mb4;

DROP PROCEDURE IF EXISTS add_col_if_missing;
DELIMITER $$
CREATE PROCEDURE add_col_if_missing(IN p_table VARCHAR(64), IN p_col VARCHAR(64), IN p_def VARCHAR(500))
BEGIN
  IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
                 WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = p_table AND COLUMN_NAME = p_col) THEN
    SET @s = CONCAT('ALTER TABLE `', p_table, '` ADD COLUMN `', p_col, '` ', p_def);
    PREPARE st FROM @s; EXECUTE st; DEALLOCATE PREPARE st;
  END IF;
END$$
DELIMITER ;
CALL add_col_if_missing('diab_his_pha_drugs', 'legacy_code', 'VARCHAR(50) NULL');
DROP PROCEDURE IF EXISTS add_col_if_missing;

UPDATE diab_his_pha_drugs
SET item_type = 'TPCN', requires_prescription = 0, requires_rx = 0, allow_retail = 1
WHERE item_type = 'THUOC' AND deleted_at IS NULL
  AND (name LIKE 'AstaMega%' OR name LIKE 'AstaPelli%' OR name LIKE 'Astaviton%');

DROP TEMPORARY TABLE IF EXISTS _tmp_9268;
CREATE TEMPORARY TABLE _tmp_9268 AS
SELECT d.id, d.tenant_id,
       CASE d.item_type WHEN 'TPCN' THEN 'TP' WHEN 'VATTU' THEN 'VT' ELSE 'TH' END AS prefix,
       ROW_NUMBER() OVER (PARTITION BY d.tenant_id, d.item_type ORDER BY d.code, d.id) AS rn
FROM diab_his_pha_drugs d
WHERE NOT (d.code REGEXP CONCAT('^', CASE d.item_type WHEN 'TPCN' THEN 'TP' WHEN 'VATTU' THEN 'VT' ELSE 'TH' END, '[0-9]+$'));

-- So bat dau = so lon nhat dang co cua tien to (neu chay lai sau khi da tao hang moi).
DROP TEMPORARY TABLE IF EXISTS _tmp_9268_base;
CREATE TEMPORARY TABLE _tmp_9268_base AS
SELECT t.tenant_id, t.prefix,
       COALESCE((SELECT MAX(CAST(SUBSTRING(x.code, 3) AS UNSIGNED)) FROM diab_his_pha_drugs x
                 WHERE x.tenant_id = t.tenant_id AND x.code REGEXP CONCAT('^', t.prefix, '[0-9]+$')), 0) AS base_no
FROM (SELECT DISTINCT tenant_id, prefix FROM _tmp_9268) t;

UPDATE diab_his_pha_drugs d
JOIN _tmp_9268 t ON t.id = d.id
JOIN _tmp_9268_base b ON b.tenant_id = t.tenant_id AND b.prefix = t.prefix
SET d.legacy_code = COALESCE(d.legacy_code, d.code),
    d.code = CONCAT(t.prefix, LPAD(b.base_no + t.rn, 3, '0')),
    d.updated_at = NOW();

INSERT INTO diab_his_pha_item_code_counters (tenant_id, prefix, last_no)
SELECT tenant_id, LEFT(code, 2), MAX(CAST(SUBSTRING(code, 3) AS UNSIGNED))
FROM diab_his_pha_drugs
WHERE code REGEXP '^(TH|TP|VT)[0-9]+$'
GROUP BY tenant_id, LEFT(code, 2)
ON DUPLICATE KEY UPDATE last_no = GREATEST(last_no, VALUES(last_no));

DROP TEMPORARY TABLE IF EXISTS _tmp_9268;
DROP TEMPORARY TABLE IF EXISTS _tmp_9268_base;
