-- =============================================================================
-- 9248_grant_reception_stats_dieu_duong.sql
-- Nguon: Feedback HIS (l01 moi) - "Dieu duong vao trang Tiep don bi 403".
-- Bug that: trang /reception khi mount goi GET /api/v1/reception/stats (4 the thong
-- ke), endpoint yeu cau quyen 'reception.stats.read'. Vai tro dieu_duong CHUA tung
-- duoc grant quyen nay (9206 chi co reception.read; 9209 them reception.queue.manage)
-- => nurse mo trang Tiep don bi 403. Bac si/KTV da co quyen nay tu 9213.
-- Nghiep vu: dieu duong theo doi hang doi tiep don thi xem duoc 4 the thong ke la hop ly.
-- Idempotent: YES (IF NOT EXISTS truoc khi INSERT).
-- =============================================================================
SET NAMES utf8mb4;

DROP PROCEDURE IF EXISTS _grant_perm_9248;
DELIMITER $$
CREATE PROCEDURE _grant_perm_9248(IN p_role_code VARCHAR(50), IN p_perm_code VARCHAR(100))
BEGIN
    DECLARE v_role_id CHAR(36);
    DECLARE v_perm_id CHAR(36);
    SELECT id INTO v_role_id FROM diab_his_sec_roles WHERE code = p_role_code AND tenant_id IS NULL LIMIT 1;
    SELECT id INTO v_perm_id FROM diab_his_sec_permissions WHERE code = p_perm_code LIMIT 1;
    IF v_role_id IS NOT NULL AND v_perm_id IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM diab_his_sec_role_permissions
                        WHERE role_id = v_role_id AND permission_id = v_perm_id) THEN
        INSERT INTO diab_his_sec_role_permissions (role_id, permission_id) VALUES (v_role_id, v_perm_id);
    END IF;
END$$
DELIMITER ;

CALL _grant_perm_9248('dieu_duong', 'reception.stats.read');

DROP PROCEDURE IF EXISTS _grant_perm_9248;

-- Rollback:
--   DELETE rp FROM diab_his_sec_role_permissions rp
--     JOIN diab_his_sec_roles r ON r.id = rp.role_id
--     JOIN diab_his_sec_permissions p ON p.id = rp.permission_id
--    WHERE r.code = 'dieu_duong' AND p.code = 'reception.stats.read';
