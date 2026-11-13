-- ============================================================
-- Migration: 9243_emr_suns_beophi_regroup
-- Tac gia: Team Leader - 2026-11-13
-- Muc dich: Chinh lai cach chia GROUP cua mau "Benh an Beo phi - Chuyen hoa (SUNS)"
--   (seed o 9240) de layout dep hon khi render card/accordion:
--   - Gom 5 group benh ly (Tim mach/Ho hap/Tieu hoa/Noi tiet/Co xuong khop) + Khac
--     vao 1 card "Tien su benh ly" (luoi nhieu cot).
--   - Bo nhan truong trung voi tieu de card (checklist don -> label rong).
--   - 13 group -> 8 card. Khong doi key (du lieu da nhap van khop).
-- Phu thuoc: chay SAU 9240. Idempotent: YES (UPDATE theo id co dinh, chi mau he thong).
-- Backward compatible: khong doi key field -> structured_values_json cu van map dung.
-- ============================================================
SET NAMES utf8mb4;

UPDATE diab_his_cli_emr_templates
SET structured_json = CAST('[
  {"key":"can_nang_min","label":"Cân nặng thấp nhất từng có","type":"text","unit":"kg","group":"Tiền sử cân nặng","colSpan":1},
  {"key":"can_nang_max","label":"Cân nặng cao nhất từng có","type":"text","unit":"kg","group":"Tiền sử cân nặng","colSpan":1},
  {"key":"bat_dau_tang_can_khi","label":"Bắt đầu tăng cân khi","type":"text","group":"Tiền sử cân nặng","colSpan":2},
  {"key":"tung_dieu_tri_giam_can","label":"Từng điều trị giảm cân","type":"radio","options":["Không","Có"],"group":"Tiền sử cân nặng","colSpan":1},
  {"key":"pp_da_ap_dung","label":"Phương pháp đã áp dụng","type":"textarea","group":"Tiền sử cân nặng","colSpan":2},
  {"key":"thay_doi_can_nang","label":"Thay đổi cân nặng","type":"textarea","group":"Tiền sử cân nặng","colSpan":2},
  {"key":"pp_dang_ap_dung","label":"Phương pháp giảm cân đang áp dụng (thuốc, ăn uống, vận động, ...)","type":"textarea","group":"Tiền sử cân nặng","colSpan":2},
  {"key":"kho_khan_giam_can","label":"Khó khăn khi giảm cân","type":"textarea","group":"Tiền sử cân nặng","colSpan":2},
  {"key":"trieu_chung_co_nang","label":"","type":"checklist","options":["Triệu chứng dạ dày","Rối loạn tiền đình","Rối loạn giấc ngủ","Đau đầu"],"group":"Triệu chứng cơ năng","colSpan":2},
  {"key":"di_ung","label":"","type":"checklist","options":["Thuốc","Thức ăn","Dịch truyền","Khác"],"group":"Dị ứng","colSpan":2},
  {"key":"phan_ve_do","label":"Phản vệ độ","type":"text","group":"Dị ứng","colSpan":1},
  {"key":"thoi_quen","label":"","type":"checklist","options":["Rượu","Ngoại khoa"],"group":"Thói quen","colSpan":2},
  {"key":"bien_phap_tranh_thai","label":"Biện pháp tránh thai (nếu có)","type":"text","group":"Thói quen","colSpan":2},
  {"key":"benh_tim_mach","label":"Tim mạch","type":"checklist","options":["Tăng huyết áp","Bệnh mạch vành","Đau thắt ngực","Rối loạn nhịp","Khác"],"group":"Tiền sử bệnh lý","colSpan":1},
  {"key":"benh_ho_hap","label":"Hô hấp","type":"checklist","options":["COPD","Hen","HC ngưng thở khi ngủ","Khác"],"group":"Tiền sử bệnh lý","colSpan":1},
  {"key":"benh_tieu_hoa","label":"Tiêu hóa","type":"checklist","options":["GERDS","Sỏi mật","Viêm tụy","NAFLD","IBS/IBD"],"group":"Tiền sử bệnh lý","colSpan":1},
  {"key":"benh_noi_tiet","label":"Nội tiết - Chuyển hóa","type":"checklist","options":["Đái tháo đường","Tuyến giáp","PCOS","Rối loạn lipid máu","Khác"],"group":"Tiền sử bệnh lý","colSpan":1},
  {"key":"benh_co_xuong_khop","label":"Cơ - Xương - Khớp","type":"checklist","options":["Viêm/đau","Thoái hóa khớp","Thoát vị đĩa đệm","Lupus","Khác"],"group":"Tiền sử bệnh lý","colSpan":1},
  {"key":"benh_khac","label":"Khác","type":"checklist","options":["Khối u","Rối loạn đông máu","Tăng men gan","Suy thận","Tâm lý"],"group":"Tiền sử bệnh lý","colSpan":1},
  {"key":"thuoc_dang_su_dung","label":"Thuốc đang sử dụng","type":"textarea","group":"Tiền sử bệnh lý","colSpan":2},
  {"key":"tien_su_gia_dinh_benh_ly","label":"Bệnh lý gia đình","type":"textarea","group":"Tiền sử gia đình","colSpan":2},
  {"key":"gia_dinh_mac","label":"Người thân mắc","type":"checklist","options":["Cha, mẹ","Anh, chị em ruột","Con"],"group":"Tiền sử gia đình","colSpan":2},
  {"key":"dau_gai_den","label":"Đau gai đen","type":"radio","options":["Không","Có"],"group":"Khám lâm sàng","colSpan":1},
  {"key":"dang_nguoi","label":"Dạng người","type":"radio","options":["Quả lê","Quả táo"],"group":"Khám lâm sàng","colSpan":1},
  {"key":"kham_dau_mat_co","label":"Đầu - Mặt - Cổ","type":"text","group":"Khám lâm sàng","colSpan":1},
  {"key":"kham_tuan_hoan","label":"Tuần hoàn","type":"text","group":"Khám lâm sàng","colSpan":1},
  {"key":"kham_ho_hap","label":"Hô hấp","type":"text","group":"Khám lâm sàng","colSpan":1},
  {"key":"kham_tieu_hoa","label":"Tiêu hóa","type":"text","group":"Khám lâm sàng","colSpan":1},
  {"key":"kham_than_tiet_nieu","label":"Thận - Tiết niệu - Sinh dục","type":"text","group":"Khám lâm sàng","colSpan":1},
  {"key":"kham_than_kinh","label":"Thần kinh","type":"text","group":"Khám lâm sàng","colSpan":1},
  {"key":"kham_co_xuong_khop","label":"Cơ - Xương - Khớp","type":"text","group":"Khám lâm sàng","colSpan":1},
  {"key":"kham_noi_tiet","label":"Nội tiết, dinh dưỡng & khác","type":"text","group":"Khám lâm sàng","colSpan":1},
  {"key":"muc_tieu_khach_hang","label":"Mục tiêu khách hàng","type":"textarea","group":"Mục tiêu & Kế hoạch","required":true,"colSpan":2},
  {"key":"ke_hoach_bac_si","label":"Kế hoạch của bác sĩ","type":"textarea","group":"Mục tiêu & Kế hoạch","required":true,"colSpan":2}
]' AS JSON),
    updated_at = NOW()
WHERE id = 'aaaaaaaa-0003-0000-0000-000000000003'
  AND is_system = 1;
