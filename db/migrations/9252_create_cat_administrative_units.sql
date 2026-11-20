-- 9252: Tao bang danh muc don vi hanh chinh (tinh/quan-huyen/phuong-xa) chuan GSO 3 cap (63 tinh).
-- Reference data dung chung toan he thong (KHONG tenant_id). Idempotent: CREATE TABLE IF NOT EXISTS.
SET NAMES utf8mb4;

CREATE TABLE IF NOT EXISTS diab_his_cat_provinces (
  code            VARCHAR(10)  NOT NULL,
  name            VARCHAR(100) NOT NULL COMMENT 'Ten ngan: Ha Noi',
  name_with_type  VARCHAR(150) NOT NULL COMMENT 'Ten day du: Thanh pho Ha Noi',
  type            VARCHAR(30)  NULL,
  created_at      DATETIME     DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (code)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Danh muc tinh/thanh pho';

CREATE TABLE IF NOT EXISTS diab_his_cat_districts (
  code            VARCHAR(10)  NOT NULL,
  province_code   VARCHAR(10)  NOT NULL,
  name            VARCHAR(100) NOT NULL,
  name_with_type  VARCHAR(150) NOT NULL,
  type            VARCHAR(30)  NULL,
  created_at      DATETIME     DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (code),
  KEY idx_cat_dist_prov (province_code)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Danh muc quan/huyen';

CREATE TABLE IF NOT EXISTS diab_his_cat_wards (
  code            VARCHAR(10)  NOT NULL,
  district_code   VARCHAR(10)  NOT NULL,
  province_code   VARCHAR(10)  NOT NULL,
  name            VARCHAR(100) NOT NULL,
  name_with_type  VARCHAR(150) NOT NULL,
  type            VARCHAR(30)  NULL,
  created_at      DATETIME     DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (code),
  KEY idx_cat_ward_dist (district_code),
  KEY idx_cat_ward_prov (province_code)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Danh muc phuong/xa';
