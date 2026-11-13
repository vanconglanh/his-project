-- ============================================================
-- Migration: 9240_seed_suns_emr_templates
-- Tac gia: Team Leader - 2026-11-13
-- Muc dich: Mang FORM NHAP BENH AN tu SUNS (diabclinic.suns.com.vn) sang Pro-Diab HIS.
--   SUNS tab "BENH AN" = sinh hieu (da co o header HIS) + chan doan ICD (da co)
--   + editor rich-text theo "Mau benh an" (TT32 + Beo phi). Phan khac biet can mang
--   sang la cac MAU benh an co cau truc. HIS da co co che:
--     diab_his_cli_emr_templates.structured_json (mang EmrFormField[]) ->
--     FE DynamicFormRenderer tu render form -> KHONG can sua code BE/FE.
--
--   Tao 2 mau he thong (tenant_id = NULL => hien voi MOI tenant: tenant 1 + tenant
--   test staging), tuong duong form SUNS:
--     1) aaaaaaaa-0003... Benh an Beo phi - Chuyen hoa (SUNS)  [ENDOCRINOLOGY, is_default]
--        Nguon: /App/MauBenhAn/Pages/MauBenhAnBeoPhi.html
--     2) aaaaaaaa-0004... Benh an ngoai tru (TT32)             [GENERAL]
--        Nguon: /App/MauBenhAn/Pages/TT32_BenhAnNgoaiTru.html
--
--   content_json = Tiptap doc toi thieu (phan ghi chu tu do, dung cho EmrVersion
--   diff + hash chu ky). Toan bo truong co cau truc nam o structured_json.
--
-- Phu thuoc: chay SAU 9181 (them cot structured_json, is_default, legacy_source,
--   legacy_source_id) va 9190. Xem APPLY_ORDER.md.
-- Idempotent: YES (INSERT IGNORE theo id co dinh - PK).
-- Backward compatible: 100% - chi them row, khong doi ban ghi benh an hien co.
-- ============================================================
SET NAMES utf8mb4;

-- ---------------------------------------------------------------------------
-- (1) BENH AN BEO PHI - CHUYEN HOA (SUNS) -> speciality ENDOCRINOLOGY, is_default
-- ---------------------------------------------------------------------------
INSERT IGNORE INTO diab_his_cli_emr_templates
    (id, tenant_id, name, content_json, structured_json, speciality,
     is_system, is_default, legacy_source, legacy_source_id, created_at, updated_at)
VALUES
(
    'aaaaaaaa-0003-0000-0000-000000000003',
    NULL,
    'Bệnh án Béo phì - Chuyển hóa (SUNS)',
    '{"type":"doc","content":[{"type":"heading","attrs":{"level":2},"content":[{"type":"text","text":"Ghi chú thêm của bác sĩ"}]},{"type":"paragraph"}]}',
    CAST('[
      {"key":"can_nang_min","label":"Cân nặng thấp nhất từng có","type":"text","unit":"kg","group":"Tiền sử cân nặng"},
      {"key":"can_nang_max","label":"Cân nặng cao nhất từng có","type":"text","unit":"kg","group":"Tiền sử cân nặng"},
      {"key":"bat_dau_tang_can_khi","label":"Bắt đầu tăng cân khi","type":"text","group":"Tiền sử cân nặng","colSpan":2},
      {"key":"tung_dieu_tri_giam_can","label":"Từng điều trị giảm cân","type":"radio","options":["Không","Có"],"group":"Tiền sử cân nặng"},
      {"key":"pp_da_ap_dung","label":"Phương pháp đã áp dụng","type":"textarea","group":"Tiền sử cân nặng","colSpan":2},
      {"key":"thay_doi_can_nang","label":"Thay đổi cân nặng","type":"textarea","group":"Tiền sử cân nặng","colSpan":2},
      {"key":"pp_dang_ap_dung","label":"Phương pháp giảm cân đang áp dụng (thuốc, ăn uống, vận động, ...)","type":"textarea","group":"Tiền sử cân nặng","colSpan":2},
      {"key":"kho_khan_giam_can","label":"Khó khăn khi giảm cân","type":"textarea","group":"Tiền sử cân nặng","colSpan":2},
      {"key":"trieu_chung_co_nang","label":"Triệu chứng cơ năng","type":"checklist","options":["Triệu chứng dạ dày","Rối loạn tiền đình","Rối loạn giấc ngủ","Đau đầu"],"group":"Triệu chứng cơ năng"},
      {"key":"di_ung","label":"Dị ứng","type":"checklist","options":["Thuốc","Thức ăn","Dịch truyền","Khác"],"group":"Tiền sử dị ứng"},
      {"key":"phan_ve_do","label":"Phản vệ độ","type":"text","group":"Tiền sử dị ứng"},
      {"key":"thoi_quen","label":"Thói quen / tiền sử","type":"checklist","options":["Rượu","Ngoại khoa"],"group":"Thói quen - Tiền sử khác"},
      {"key":"bien_phap_tranh_thai","label":"Biện pháp tránh thai (nếu có)","type":"text","group":"Thói quen - Tiền sử khác","colSpan":2},
      {"key":"benh_tim_mach","label":"Tim mạch","type":"checklist","options":["Tăng huyết áp","Bệnh mạch vành","Đau thắt ngực","Rối loạn nhịp","Khác"],"group":"Tiền sử bệnh lý - Tim mạch"},
      {"key":"benh_ho_hap","label":"Hô hấp","type":"checklist","options":["COPD","Hen","HC ngưng thở khi ngủ","Khác"],"group":"Tiền sử bệnh lý - Hô hấp"},
      {"key":"benh_tieu_hoa","label":"Tiêu hóa","type":"checklist","options":["GERDS","Sỏi mật","Viêm tụy","NAFLD","IBS/IBD"],"group":"Tiền sử bệnh lý - Tiêu hóa"},
      {"key":"benh_noi_tiet","label":"Nội tiết - Chuyển hóa","type":"checklist","options":["Đái tháo đường","Tuyến giáp","PCOS","Rối loạn lipid máu","Khác"],"group":"Tiền sử bệnh lý - Nội tiết, chuyển hóa"},
      {"key":"benh_co_xuong_khop","label":"Cơ - Xương - Khớp","type":"checklist","options":["Viêm/đau","Thoái hóa khớp","Thoát vị đĩa đệm","Lupus","Khác"],"group":"Tiền sử bệnh lý - Cơ xương khớp"},
      {"key":"benh_khac","label":"Bệnh lý khác","type":"checklist","options":["Khối u","Rối loạn đông máu","Tăng men gan","Suy thận","Tâm lý"],"group":"Tiền sử bệnh lý - Khác"},
      {"key":"thuoc_dang_su_dung","label":"Thuốc đang sử dụng","type":"textarea","group":"Tiền sử bệnh lý - Khác","colSpan":2},
      {"key":"tien_su_gia_dinh_benh_ly","label":"Bệnh lý gia đình","type":"textarea","group":"Tiền sử gia đình","colSpan":2},
      {"key":"gia_dinh_mac","label":"Người thân mắc","type":"checklist","options":["Cha, mẹ","Anh, chị em ruột","Con"],"group":"Tiền sử gia đình"},
      {"key":"dau_gai_den","label":"Đau gai đen","type":"radio","options":["Không","Có"],"group":"Khám lâm sàng"},
      {"key":"dang_nguoi","label":"Dạng người","type":"radio","options":["Quả lê","Quả táo"],"group":"Khám lâm sàng"},
      {"key":"kham_dau_mat_co","label":"Đầu - Mặt - Cổ","type":"text","group":"Khám lâm sàng","colSpan":2},
      {"key":"kham_tuan_hoan","label":"Tuần hoàn","type":"text","group":"Khám lâm sàng","colSpan":2},
      {"key":"kham_ho_hap","label":"Hô hấp","type":"text","group":"Khám lâm sàng","colSpan":2},
      {"key":"kham_tieu_hoa","label":"Tiêu hóa","type":"text","group":"Khám lâm sàng","colSpan":2},
      {"key":"kham_than_tiet_nieu","label":"Thận - Tiết niệu - Sinh dục","type":"text","group":"Khám lâm sàng","colSpan":2},
      {"key":"kham_than_kinh","label":"Thần kinh","type":"text","group":"Khám lâm sàng","colSpan":2},
      {"key":"kham_co_xuong_khop","label":"Cơ - Xương - Khớp","type":"text","group":"Khám lâm sàng","colSpan":2},
      {"key":"kham_noi_tiet","label":"Nội tiết, dinh dưỡng & khác","type":"text","group":"Khám lâm sàng","colSpan":2},
      {"key":"muc_tieu_khach_hang","label":"Mục tiêu khách hàng","type":"textarea","group":"Mục tiêu & Kế hoạch","required":true,"colSpan":2},
      {"key":"ke_hoach_bac_si","label":"Kế hoạch của bác sĩ","type":"textarea","group":"Mục tiêu & Kế hoạch","required":true,"colSpan":2}
    ]' AS JSON),
    'ENDOCRINOLOGY',
    1,
    1,
    'suns_mau_benh_an',
    'MauBenhAnBeoPhi',
    NOW(),
    NOW()
);

-- ---------------------------------------------------------------------------
-- (2) BENH AN NGOAI TRU (TT32) -> speciality GENERAL (khong dat default de khong
--     de len mau tong quat aaaaaaaa-0001 hien co)
-- ---------------------------------------------------------------------------
INSERT IGNORE INTO diab_his_cli_emr_templates
    (id, tenant_id, name, content_json, structured_json, speciality,
     is_system, is_default, legacy_source, legacy_source_id, created_at, updated_at)
VALUES
(
    'aaaaaaaa-0004-0000-0000-000000000004',
    NULL,
    'Bệnh án ngoại trú (TT32)',
    '{"type":"doc","content":[{"type":"heading","attrs":{"level":2},"content":[{"type":"text","text":"Ghi chú thêm của bác sĩ"}]},{"type":"paragraph"}]}',
    CAST('[
      {"key":"qua_trinh_benh_ly","label":"Quá trình bệnh lý","type":"textarea","group":"Hỏi bệnh","required":true,"colSpan":2},
      {"key":"tien_su_ban_than","label":"Bản thân","type":"textarea","group":"Tiền sử bệnh","colSpan":2},
      {"key":"tien_su_gia_dinh","label":"Gia đình","type":"textarea","group":"Tiền sử bệnh","colSpan":2},
      {"key":"kham_toan_than","label":"1. Toàn thân","type":"textarea","group":"Khám bệnh","colSpan":2},
      {"key":"kham_cac_bo_phan","label":"2. Các bộ phận","type":"textarea","group":"Khám bệnh","colSpan":2},
      {"key":"tom_tat_kqcls","label":"3. Tóm tắt kết quả cận lâm sàng","type":"textarea","group":"Khám bệnh","colSpan":2},
      {"key":"chan_doan_ban_dau","label":"4. Chẩn đoán ban đầu","type":"textarea","group":"Khám bệnh","required":true,"colSpan":2},
      {"key":"da_xu_ly","label":"5. Đã xử lý (thuốc, chăm sóc)","type":"textarea","group":"Khám bệnh","colSpan":2},
      {"key":"qt_benh_ly_dien_bien","label":"1. Quá trình bệnh lý và diễn biến lâm sàng","type":"textarea","group":"Tổng kết bệnh án","colSpan":2},
      {"key":"tom_tat_kqxn_cls","label":"2. Tóm tắt kết quả XN cận lâm sàng có giá trị chẩn đoán","type":"textarea","group":"Tổng kết bệnh án","colSpan":2},
      {"key":"benh_chinh","label":"Bệnh chính","type":"textarea","group":"Chẩn đoán ra viện","colSpan":2},
      {"key":"benh_kem_theo","label":"Bệnh kèm theo (nếu có)","type":"textarea","group":"Chẩn đoán ra viện","colSpan":2},
      {"key":"phuong_phap_dieu_tri","label":"4. Phương pháp điều trị","type":"textarea","group":"Chẩn đoán ra viện","colSpan":2},
      {"key":"tinh_trang_ra_vien","label":"5. Tình trạng người bệnh ra viện","type":"textarea","group":"Chẩn đoán ra viện","colSpan":2},
      {"key":"huong_dieu_tri_tiep_theo","label":"6. Hướng điều trị và các chế độ tiếp theo","type":"textarea","group":"Chẩn đoán ra viện","colSpan":2}
    ]' AS JSON),
    'GENERAL',
    1,
    0,
    'suns_mau_benh_an',
    'TT32_BenhAnNgoaiTru',
    NOW(),
    NOW()
);
