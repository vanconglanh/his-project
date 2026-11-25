-- 9261: man Benh an theo Figma (25/11/2026).
--  1) Mau he thong "Benh an ngoai tru (TT32)": Chan doan ban dau khong con bat buoc khi ky
--     (bat buoc: Qua trinh benh ly + Chan doan chinh kem ICD, backend kiem).
--  2) Danh muc "Goi y nhanh" theo tung o (nhom HINT_<KHOA>), quan ly o Quan tri > Danh muc ma.
-- Khong dong den benh an da luu. Idempotent.
SET NAMES utf8mb4;

UPDATE diab_his_cli_emr_templates
SET structured_json = JSON_SET(structured_json,
        REPLACE(JSON_UNQUOTE(JSON_SEARCH(structured_json, 'one', 'chan_doan_ban_dau', NULL, '$[*].key')), '.key', '.required'),
        CAST('false' AS JSON)),
    updated_at = NOW()
WHERE id = 'aaaaaaaa-0004-0000-0000-000000000004' AND is_system = 1
  AND JSON_SEARCH(structured_json, 'one', 'chan_doan_ban_dau', NULL, '$[*].key') IS NOT NULL;

INSERT INTO diab_his_sys_code_master (id, name, sort_order, is_active, is_system)
SELECT x.id, x.name, x.so, 1, 1
FROM (SELECT 'HINT_LY_DO_KHAM' id, 'Gợi ý nhanh: Lý do đến khám' name, 300 so
      UNION ALL SELECT 'HINT_QUA_TRINH_BENH_LY', 'Gợi ý nhanh: Quá trình bệnh lý', 301
      UNION ALL SELECT 'HINT_TIEN_SU_BAN_THAN', 'Gợi ý nhanh: Tiền sử bản thân', 302
      UNION ALL SELECT 'HINT_TIEN_SU_GIA_DINH', 'Gợi ý nhanh: Tiền sử gia đình', 303
      UNION ALL SELECT 'HINT_KHAM_TOAN_THAN', 'Gợi ý nhanh: Toàn thân', 304
      UNION ALL SELECT 'HINT_KHAM_CAC_BO_PHAN', 'Gợi ý nhanh: Các bộ phận', 305
      UNION ALL SELECT 'HINT_DA_XU_LY', 'Gợi ý nhanh: Chăm sóc, xử trí khác', 306
      UNION ALL SELECT 'HINT_PHUONG_PHAP_DIEU_TRI', 'Gợi ý nhanh: Phương pháp điều trị', 307
      UNION ALL SELECT 'HINT_TINH_TRANG_RA_VIEN', 'Gợi ý nhanh: Tình trạng người bệnh ra viện', 308
      UNION ALL SELECT 'HINT_HUONG_DIEU_TRI_TIEP_THEO', 'Gợi ý nhanh: Hướng điều trị tiếp theo', 309) x
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sys_code_master m WHERE m.id = x.id);

INSERT INTO diab_his_sys_code_detail (code_master_id, code, name, sort_order, is_active, is_system, is_hidden)
SELECT x.gid, x.code, x.name, x.so, 1, 1, 0
FROM (SELECT 'HINT_LY_DO_KHAM' gid, 'H01' code, 'Khám định kỳ' name, 1 so
      UNION ALL SELECT 'HINT_LY_DO_KHAM', 'H02', 'Tái khám theo hẹn', 2
      UNION ALL SELECT 'HINT_LY_DO_KHAM', 'H03', 'Đau nhức', 3
      UNION ALL SELECT 'HINT_LY_DO_KHAM', 'H04', 'Sốt', 4
      UNION ALL SELECT 'HINT_QUA_TRINH_BENH_LY', 'H01', 'Không mất ý thức', 1
      UNION ALL SELECT 'HINT_QUA_TRINH_BENH_LY', 'H02', 'Không nôn', 2
      UNION ALL SELECT 'HINT_QUA_TRINH_BENH_LY', 'H03', 'Không sốt', 3
      UNION ALL SELECT 'HINT_QUA_TRINH_BENH_LY', 'H04', 'Chưa dùng thuốc trước khi đến', 4
      UNION ALL SELECT 'HINT_TIEN_SU_BAN_THAN', 'H01', 'Chưa ghi nhận dị ứng thuốc', 1
      UNION ALL SELECT 'HINT_TIEN_SU_BAN_THAN', 'H02', 'Chưa ghi nhận bệnh mạn tính', 2
      UNION ALL SELECT 'HINT_TIEN_SU_GIA_DINH', 'H01', 'Chưa ghi nhận bệnh di truyền', 1
      UNION ALL SELECT 'HINT_TIEN_SU_GIA_DINH', 'H02', 'Gia đình có người đái tháo đường', 2
      UNION ALL SELECT 'HINT_TIEN_SU_GIA_DINH', 'H03', 'Gia đình có người tăng huyết áp', 3
      UNION ALL SELECT 'HINT_KHAM_TOAN_THAN', 'H01', 'Tỉnh, tiếp xúc tốt', 1
      UNION ALL SELECT 'HINT_KHAM_TOAN_THAN', 'H02', 'Da niêm mạc hồng', 2
      UNION ALL SELECT 'HINT_KHAM_TOAN_THAN', 'H03', 'Không phù', 3
      UNION ALL SELECT 'HINT_KHAM_TOAN_THAN', 'H04', 'Không sốt', 4
      UNION ALL SELECT 'HINT_KHAM_CAC_BO_PHAN', 'H01', 'Tim đều, phổi thông khí rõ', 1
      UNION ALL SELECT 'HINT_KHAM_CAC_BO_PHAN', 'H02', 'Bụng mềm, gan lách không to', 2
      UNION ALL SELECT 'HINT_KHAM_CAC_BO_PHAN', 'H03', 'Chưa ghi nhận bất thường', 3
      UNION ALL SELECT 'HINT_DA_XU_LY', 'H01', 'Cố định, chườm lạnh', 1
      UNION ALL SELECT 'HINT_DA_XU_LY', 'H02', 'Tư vấn dấu hiệu cần tái khám', 2
      UNION ALL SELECT 'HINT_DA_XU_LY', 'H03', 'Hẹn tái khám', 3
      UNION ALL SELECT 'HINT_PHUONG_PHAP_DIEU_TRI', 'H01', 'Điều chỉnh lối sống', 1
      UNION ALL SELECT 'HINT_PHUONG_PHAP_DIEU_TRI', 'H02', 'Tiếp tục thuốc đang dùng', 2
      UNION ALL SELECT 'HINT_PHUONG_PHAP_DIEU_TRI', 'H03', 'Cố định, chườm lạnh', 3
      UNION ALL SELECT 'HINT_TINH_TRANG_RA_VIEN', 'H01', 'Ổn định, tỉnh táo', 1
      UNION ALL SELECT 'HINT_TINH_TRANG_RA_VIEN', 'H02', 'Không có dấu hiệu cần cấp cứu', 2
      UNION ALL SELECT 'HINT_TINH_TRANG_RA_VIEN', 'H03', 'Giảm đau, ăn uống bình thường', 3
      UNION ALL SELECT 'HINT_HUONG_DIEU_TRI_TIEP_THEO', 'H01', 'Tái khám sau 1 tuần', 1
      UNION ALL SELECT 'HINT_HUONG_DIEU_TRI_TIEP_THEO', 'H02', 'Tái khám sớm nếu đau tăng', 2
      UNION ALL SELECT 'HINT_HUONG_DIEU_TRI_TIEP_THEO', 'H03', 'Theo dõi tại nhà', 3) x
WHERE NOT EXISTS (SELECT 1 FROM diab_his_sys_code_detail c
                  WHERE c.code_master_id = x.gid AND c.code = x.code AND c.tenant_id IS NULL);
