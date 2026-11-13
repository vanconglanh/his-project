-- 9244_fix_leg_timezone_utc.sql
-- Sửa lệch múi giờ UTC+7 → UTC cho tất cả bản ghi LEG (lấy từ SUNS)
-- SUNS lưu ADMISSION_DATE/PRESCRIPTION_DATE bằng giờ Việt Nam (UTC+7),
-- nhưng HIS cần UTC. Script trừ 7 giờ cho các cột nghiệp vụ bị lệch.
-- Các cột CREATED_AT/UPDATED_AT từ SUNS đã là UTC → KHÔNG sửa.
--
-- Idempotent: mỗi bảng được đánh dấu trong diab_his_leg_tz_fix_log.
-- Chạy lại sẽ bỏ qua các bảng đã sửa.

-- Bảng log idempotent
CREATE TABLE IF NOT EXISTS diab_his_leg_tz_fix_log (
  fix_key     VARCHAR(100) NOT NULL,
  applied_at  DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
  rows_updated INT          NOT NULL DEFAULT 0,
  note        VARCHAR(500),
  PRIMARY KEY (fix_key)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- ======================================================
-- 1. diab_his_enc_encounters: started_at, finished_at
-- ======================================================
DROP PROCEDURE IF EXISTS leg_tz_fix_encounters;
DELIMITER $$
CREATE PROCEDURE leg_tz_fix_encounters()
BEGIN
  DECLARE already INT DEFAULT 0;
  SELECT COUNT(*) INTO already FROM diab_his_leg_tz_fix_log WHERE fix_key = 'enc_started_finished_at';
  IF already = 0 THEN
    -- started_at: trừ 7 giờ (ADMISSION_DATE từ SUNS VN)
    UPDATE diab_his_enc_encounters
    SET started_at = DATE_SUB(started_at, INTERVAL 7 HOUR)
    WHERE encounter_no LIKE 'LEG-%'
      AND started_at IS NOT NULL
      AND started_at > '2000-01-01 00:00:00';

    -- finished_at: trừ 7 giờ (DISCHARGE_DATE từ SUNS VN), bỏ qua giá trị 0001-01-01
    UPDATE diab_his_enc_encounters
    SET finished_at = DATE_SUB(finished_at, INTERVAL 7 HOUR)
    WHERE encounter_no LIKE 'LEG-%'
      AND finished_at IS NOT NULL
      AND finished_at > '2000-01-01 00:00:00';

    INSERT INTO diab_his_leg_tz_fix_log (fix_key, rows_updated, note)
    VALUES ('enc_started_finished_at', ROW_COUNT(),
            'started_at + finished_at LEG encounters tru 7 gio');
  END IF;
END$$
DELIMITER ;
CALL leg_tz_fix_encounters();
DROP PROCEDURE IF EXISTS leg_tz_fix_encounters;

-- ======================================================
-- 2. diab_his_bil_billing: finalized_at, created_at
--    (9236 đã copy finalized_at vào created_at → cả 2 cùng bị lệch)
-- ======================================================
DROP PROCEDURE IF EXISTS leg_tz_fix_billing;
DELIMITER $$
CREATE PROCEDURE leg_tz_fix_billing()
BEGIN
  DECLARE already INT DEFAULT 0;
  SELECT COUNT(*) INTO already FROM diab_his_leg_tz_fix_log WHERE fix_key = 'bil_finalized_created_at';
  IF already = 0 THEN
    UPDATE diab_his_bil_billing b
      INNER JOIN diab_his_enc_encounters e ON e.id = b.encounter_id
    SET b.finalized_at = DATE_SUB(b.finalized_at, INTERVAL 7 HOUR),
        b.created_at   = DATE_SUB(b.created_at,   INTERVAL 7 HOUR)
    WHERE e.encounter_no LIKE 'LEG-%'
      AND b.finalized_at IS NOT NULL
      AND b.finalized_at > '2000-01-01 00:00:00';

    INSERT INTO diab_his_leg_tz_fix_log (fix_key, rows_updated, note)
    VALUES ('bil_finalized_created_at', ROW_COUNT(),
            'billing finalized_at + created_at LEG tru 7 gio');
  END IF;
END$$
DELIMITER ;
CALL leg_tz_fix_billing();
DROP PROCEDURE IF EXISTS leg_tz_fix_billing;

-- ======================================================
-- 3. diab_his_pha_prescriptions: created_at
--    (= PRESCRIPTION_DATE từ cli_medications SUNS VN)
-- ======================================================
DROP PROCEDURE IF EXISTS leg_tz_fix_prescriptions;
DELIMITER $$
CREATE PROCEDURE leg_tz_fix_prescriptions()
BEGIN
  DECLARE already INT DEFAULT 0;
  SELECT COUNT(*) INTO already FROM diab_his_leg_tz_fix_log WHERE fix_key = 'pha_prescriptions_created_at';
  IF already = 0 THEN
    UPDATE diab_his_pha_prescriptions p
      INNER JOIN diab_his_enc_encounters e ON e.id = p.encounter_id
    SET p.created_at = DATE_SUB(p.created_at, INTERVAL 7 HOUR)
    WHERE e.encounter_no LIKE 'LEG-%'
      AND p.created_at IS NOT NULL
      AND p.created_at > '2000-01-01 00:00:00';

    INSERT INTO diab_his_leg_tz_fix_log (fix_key, rows_updated, note)
    VALUES ('pha_prescriptions_created_at', ROW_COUNT(),
            'prescriptions created_at LEG tru 7 gio');
  END IF;
END$$
DELIMITER ;
CALL leg_tz_fix_prescriptions();
DROP PROCEDURE IF EXISTS leg_tz_fix_prescriptions;

-- Xác nhận kết quả
SELECT fix_key, rows_updated, applied_at FROM diab_his_leg_tz_fix_log ORDER BY applied_at;
