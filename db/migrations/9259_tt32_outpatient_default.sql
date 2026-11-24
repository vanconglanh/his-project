-- 9259: nang cap mau he thong "Benh an ngoai tru (TT32)" du cac o cua ban in BV-01, dat lam mau mac dinh.
-- Chi doi 2 mau he thong (0003 bo co mac dinh, 0004 nang cap); KHONG dong den benh an da luu. Idempotent.
SET NAMES utf8mb4;

UPDATE diab_his_cli_emr_templates SET is_default = 0, updated_at = NOW()
WHERE id = 'aaaaaaaa-0003-0000-0000-000000000003' AND is_system = 1 AND is_default = 1;

UPDATE diab_his_cli_emr_templates
SET is_default = 1, updated_at = NOW(), structured_json = CAST('[
  {"key": "chan_doan_noi_gioi_thieu", "label": "Chẩn đoán nơi giới thiệu", "type": "text", "group": "II. Lý do đến khám", "colSpan": 2},
  {"key": "qua_trinh_benh_ly", "label": "Quá trình bệnh lý", "type": "textarea", "group": "III. Hỏi bệnh", "colSpan": 2, "required": true},
  {"key": "tien_su_ban_than", "label": "Tiền sử bản thân", "type": "textarea", "group": "III. Hỏi bệnh", "colSpan": 2},
  {"key": "tien_su_gia_dinh", "label": "Tiền sử gia đình", "type": "textarea", "group": "III. Hỏi bệnh", "colSpan": 2},
  {"key": "kham_toan_than", "label": "1. Toàn thân", "type": "textarea", "group": "IV. Khám bệnh", "colSpan": 2},
  {"key": "kham_cac_bo_phan", "label": "2. Các bộ phận", "type": "textarea", "group": "IV. Khám bệnh", "colSpan": 2},
  {"key": "tom_tat_kqcls", "label": "3. Tóm tắt kết quả cận lâm sàng", "type": "textarea", "group": "IV. Khám bệnh", "colSpan": 2},
  {"key": "chan_doan_ban_dau", "label": "4. Chẩn đoán ban đầu (kèm mã ICD trong ngoặc)", "type": "textarea", "group": "IV. Khám bệnh", "colSpan": 2, "required": true},
  {"key": "da_xu_ly", "label": "5. Đã xử lý (thuốc, chăm sóc)", "type": "textarea", "group": "IV. Khám bệnh", "colSpan": 2},
  {"key": "chan_doan_ra_vien_phu", "label": "Chẩn đoán phụ khi ra viện (kèm mã ICD trong ngoặc)", "type": "textarea", "group": "Chẩn đoán ra viện", "colSpan": 2},
  {"key": "dieu_tri_tu_ngay", "label": "Điều trị ngoại trú từ ngày", "type": "date", "group": "Chẩn đoán ra viện"},
  {"key": "dieu_tri_den_ngay", "label": "Đến ngày", "type": "date", "group": "Chẩn đoán ra viện"},
  {"key": "qt_benh_ly_dien_bien", "label": "1. Quá trình bệnh lý và diễn biến lâm sàng", "type": "textarea", "group": "Tổng kết bệnh án", "colSpan": 2},
  {"key": "tom_tat_kqxn_cls", "label": "2. Tóm tắt kết quả XN cận lâm sàng có giá trị chẩn đoán", "type": "textarea", "group": "Tổng kết bệnh án", "colSpan": 2},
  {"key": "phuong_phap_dieu_tri", "label": "4. Phương pháp điều trị", "type": "textarea", "group": "Tổng kết bệnh án", "colSpan": 2},
  {"key": "tinh_trang_ra_vien", "label": "5. Tình trạng người bệnh ra viện", "type": "textarea", "group": "Tổng kết bệnh án", "colSpan": 2},
  {"key": "huong_dieu_tri_tiep_theo", "label": "6. Hướng điều trị và các chế độ tiếp theo", "type": "textarea", "group": "Tổng kết bệnh án", "colSpan": 2},
  {"key": "so_to_xquang", "label": "X-quang", "type": "number", "group": "Hồ sơ, phim, ảnh (số tờ)", "min": 0, "max": 9999},
  {"key": "so_to_ct", "label": "CT Scanner", "type": "number", "group": "Hồ sơ, phim, ảnh (số tờ)", "min": 0, "max": 9999},
  {"key": "so_to_sieu_am", "label": "Siêu âm", "type": "number", "group": "Hồ sơ, phim, ảnh (số tờ)", "min": 0, "max": 9999},
  {"key": "so_to_xet_nghiem", "label": "Xét nghiệm", "type": "number", "group": "Hồ sơ, phim, ảnh (số tờ)", "min": 0, "max": 9999},
  {"key": "so_to_khac", "label": "Khác", "type": "number", "group": "Hồ sơ, phim, ảnh (số tờ)", "min": 0, "max": 9999},
  {"key": "so_to_khac_ten", "label": "Khác (ghi rõ)", "type": "text", "group": "Hồ sơ, phim, ảnh (số tờ)"},
  {"key": "so_to_toan_bo", "label": "Toàn bộ hồ sơ", "type": "number", "group": "Hồ sơ, phim, ảnh (số tờ)", "min": 0, "max": 9999}
]' AS JSON)
WHERE id = 'aaaaaaaa-0004-0000-0000-000000000004' AND is_system = 1;
