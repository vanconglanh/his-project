-- 9266: Nhat ky su kien phien lam viec (ly do dang xuat) de thong ke nguyen nhan bi dang xuat.
-- Chi them bang moi, khong sua du lieu cu. Idempotent.
CREATE TABLE IF NOT EXISTS diab_his_sec_session_events (
  id BIGINT AUTO_INCREMENT PRIMARY KEY,
  tenant_id INT NOT NULL,
  user_id CHAR(36) NULL COMMENT 'Nguoi dung (NULL neu khong xac dinh duoc)',
  event_type VARCHAR(30) NOT NULL DEFAULT 'LOGOUT' COMMENT 'LOGOUT',
  reason VARCHAR(30) NOT NULL COMMENT 'IDLE_TIMEOUT | USER_LOGOUT | REFRESH_FAILED | UNAUTHORIZED | OTHER_TAB | SSO | OTHER',
  detail VARCHAR(500) NULL COMMENT 'Chi tiet ky thuat (ma loi, man hinh)',
  page_path VARCHAR(300) NULL,
  user_agent VARCHAR(300) NULL,
  ip_address VARCHAR(64) NULL,
  created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  KEY idx_session_events_tenant_time (tenant_id, created_at),
  KEY idx_session_events_reason (tenant_id, reason, created_at)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Su kien phien lam viec (ly do dang xuat)';
