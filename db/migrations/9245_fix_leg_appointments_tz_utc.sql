-- =============================================================================
-- Migration 9245: Sửa timezone lịch hẹn LEG (HenTaiKham) sang UTC
-- =============================================================================
-- Vấn đề: fix_visit_completeness_20261017.py tạo lịch hẹn từ HenTaiKham JSON
--   trong SUNS (giờ Việt Nam), nhưng KHÔNG convert sang UTC trước khi INSERT.
--   Kết quả: diab_his_sch_appointments.appointment_at lưu giờ VN như thể là UTC
--   → frontend hiển thị lệch +7h (VD: 12:00 VN → lưu 12:00 UTC → hiện 19:00 VN).
-- Fix: trừ 7 giờ cho tất cả lịch hẹn có note LIKE '%HenTaiKham legacy%'
-- Idempotent: guard bằng bảng log diab_his_mig_log (fix_key UNIQUE)
-- =============================================================================

-- Tạo bảng log dùng chung nếu chưa có
CREATE TABLE IF NOT EXISTS diab_his_mig_log (
    fix_key     VARCHAR(100) NOT NULL,
    applied_at  DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    rows_fixed  INT          NOT NULL DEFAULT 0,
    note        TEXT,
    PRIMARY KEY (fix_key)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- Guard: nếu đã chạy thì dừng
DROP PROCEDURE IF EXISTS run_9245_appointments_tz;

DELIMITER //
CREATE PROCEDURE run_9245_appointments_tz()
BEGIN
    DECLARE already_done INT DEFAULT 0;
    DECLARE affected     INT DEFAULT 0;

    SELECT COUNT(*) INTO already_done
    FROM diab_his_mig_log
    WHERE fix_key = '9245_appointments_tz';

    IF already_done = 0 THEN
        UPDATE diab_his_sch_appointments
        SET    appointment_at = DATE_SUB(appointment_at, INTERVAL 7 HOUR),
               updated_at     = NOW()
        WHERE  note LIKE '%HenTaiKham legacy%'
          AND  deleted_at IS NULL;

        SET affected = ROW_COUNT();

        INSERT INTO diab_his_mig_log (fix_key, rows_fixed, note)
        VALUES ('9245_appointments_tz', affected,
                'Tru 7h appointment_at cac lich hen HenTaiKham legacy SUNS (gio VN -> UTC)');

        SELECT CONCAT('9245 OK: ', affected, ' rows updated') AS result;
    ELSE
        SELECT '9245 SKIP: da chay truoc do' AS result;
    END IF;
END //
DELIMITER ;

CALL run_9245_appointments_tz();
DROP PROCEDURE IF EXISTS run_9245_appointments_tz;
