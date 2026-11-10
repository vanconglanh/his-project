-- ============================================================
-- Migration: 9235_seed_text_vi_dau
-- Mo ta: Viet hoa CO DAU cho cac chuoi seed hien thi tren UI:
--   - diab_his_sec_permissions.description (mo ta quyen, man Quan tri > Phan quyen)
--   - diab_his_sec_roles.description (mo ta vai tro le_tan)
--   - diab_his_sys_settings.description (man Quan tri > Cau hinh)
--   - diab_his_sys_feature_flags.description (man Quan tri > Feature flag)
-- Chi UPDATE khi gia tri van con la seed goc (khong dau) -> khong ghi de gia tri admin da sua.
-- KHONG dung du lieu benh nhan/luot kham. Idempotent: YES.
-- ============================================================
SET NAMES utf8mb4;

-- 1) Permission descriptions (78 quyen) --------------------------------------
UPDATE diab_his_sec_permissions p
JOIN (
  SELECT 'ai.suggest' code, 'Xem goi y dieu tri AI (tham khao)' old_v, 'Xem gợi ý điều trị AI (tham khảo)' new_v
  UNION ALL SELECT 'appointment.read','Xem/in giay hen tai kham','Xem/in giấy hẹn tái khám'
  UNION ALL SELECT 'appointment.write','Tao/sua lich hen kham benh','Tạo/sửa lịch hẹn khám bệnh'
  UNION ALL SELECT 'branch.assign_user','Gan nhan su vao chi nhanh','Gán nhân sự vào chi nhánh'
  UNION ALL SELECT 'branch.create','Tao chi nhanh moi','Tạo chi nhánh mới'
  UNION ALL SELECT 'branch.cross_view','Xem du lieu tat ca chi nhanh cua tenant','Xem dữ liệu tất cả chi nhánh của tenant'
  UNION ALL SELECT 'branch.delete','Vo hieu hoa / xoa chi nhanh','Vô hiệu hoá / xoá chi nhánh'
  UNION ALL SELECT 'branch.group_view','Xem du lieu tat ca chi nhanh trong cung nhom/khu vuc','Xem dữ liệu tất cả chi nhánh trong cùng nhóm/khu vực'
  UNION ALL SELECT 'branch.read','Xem danh sach chi nhanh','Xem danh sách chi nhánh'
  UNION ALL SELECT 'branch.update','Cap nhat thong tin chi nhanh','Cập nhật thông tin chi nhánh'
  UNION ALL SELECT 'cdss.admin','Quan tri rule/cap tuong tac CDSS','Quản trị rule/cặp tương tác CDSS'
  UNION ALL SELECT 'cdss.override','Vuot canh bao CDSS interruptive (co ly do)','Vượt cảnh báo CDSS interruptive (có lý do)'
  UNION ALL SELECT 'cdss.read','Kiem tra canh bao CDSS khi ke don','Kiểm tra cảnh báo CDSS khi kê đơn'
  UNION ALL SELECT 'code.manage','Quan ly (tao/sua/an/xoa) danh muc ma rieng cua tenant','Quản lý (tạo/sửa/ẩn/xoá) danh mục mã riêng của tenant'
  UNION ALL SELECT 'code.read','Xem danh muc ma dung chung (code master/detail)','Xem danh mục mã dùng chung (code master/detail)'
  UNION ALL SELECT 'cross_branch_view','Quyen tong hop mo khoa xem du lieu cross-branch (tuong duong branch.cross_view/branch.group_view) - FR-203','Quyền tổng hợp mở khoá xem dữ liệu cross-branch (tương đương branch.cross_view/branch.group_view) - FR-203'
  UNION ALL SELECT 'diabetes.assess','Danh gia DTD chuyen khoa','Đánh giá ĐTĐ chuyên khoa'
  UNION ALL SELECT 'drug.price_override','Tao/sua/xoa gia override + an/hien thuoc theo chi nhanh/nhom','Tạo/sửa/xoá giá override + ẩn/hiện thuốc theo chi nhánh/nhóm'
  UNION ALL SELECT 'emr_template.read','Xem/su dung mau benh an trong kham','Xem/sử dụng mẫu bệnh án trong khám'
  UNION ALL SELECT 'emr_template.write','Tao/sua/xoa mau benh an','Tạo/sửa/xoá mẫu bệnh án'
  UNION ALL SELECT 'emr.export','Xuat PDF benh an','Xuất PDF bệnh án'
  UNION ALL SELECT 'emr.read','Xem benh an','Xem bệnh án'
  UNION ALL SELECT 'emr.sign','Ky so benh an','Ký số bệnh án'
  UNION ALL SELECT 'emr.unsign','Huy ky benh an','Huỷ ký bệnh án'
  UNION ALL SELECT 'emr.write','Soan benh an','Soạn bệnh án'
  UNION ALL SELECT 'encounter.amend','Tao ban dinh chinh benh an da khoa','Tạo bản đính chính bệnh án đã khoá'
  UNION ALL SELECT 'encounter.amend.read','Xem lich su dinh chinh benh an','Xem lịch sử đính chính bệnh án'
  UNION ALL SELECT 'encounter.close','Dong luot kham','Đóng lượt khám'
  UNION ALL SELECT 'encounter.start','Bat dau kham','Bắt đầu khám'
  UNION ALL SELECT 'icd10.read','Tra cuu ICD-10','Tra cứu ICD-10'
  UNION ALL SELECT 'inter_branch_debt.read','Xem cong no noi bo giua cac chi nhanh (BR-85/BR-87)','Xem công nợ nội bộ giữa các chi nhánh (BR-85/BR-87)'
  UNION ALL SELECT 'inter_branch_debt.settle','Danh dau cong no noi bo la da doi soat/tat toan (SETTLED)','Đánh dấu công nợ nội bộ là đã đối soát/tất toán (SETTLED)'
  UNION ALL SELECT 'internal_referral.read','Xem danh sach chuyen co so noi bo giua cac chi nhanh - BR-29','Xem danh sách chuyển cơ sở nội bộ giữa các chi nhánh - BR-29'
  UNION ALL SELECT 'internal_referral.write','Tao/cap nhat trang thai chuyen co so noi bo giua cac chi nhanh - BR-29','Tạo/cập nhật trạng thái chuyển cơ sở nội bộ giữa các chi nhánh - BR-29'
  UNION ALL SELECT 'lab_order.create','Tao chi dinh XN','Tạo chỉ định XN'
  UNION ALL SELECT 'lab_order.delete','Xoa chi dinh XN','Xoá chỉ định XN'
  UNION ALL SELECT 'lab_order.read','Xem chi dinh XN','Xem chỉ định XN'
  UNION ALL SELECT 'lab_order.update','Cap nhat chi dinh XN','Cập nhật chỉ định XN'
  UNION ALL SELECT 'lab_partner.finance_read','Xem chi phi/doi soat cong no doi tac lab','Xem chi phí/đối soát công nợ đối tác lab'
  UNION ALL SELECT 'lab_partner.finance_write','Tao/sua chi phi, tao va xac nhan/thanh toan ky doi soat doi tac lab','Tạo/sửa chi phí, tạo và xác nhận/thanh toán kỳ đối soát đối tác lab'
  UNION ALL SELECT 'legacy_import.write','Nhap lieu hang loat ho so giay cu dang anh scan (upload ZIP, OCR, match, confirm)','Nhập liệu hàng loạt hồ sơ giấy cũ dạng ảnh scan (upload ZIP, OCR, match, confirm)'
  UNION ALL SELECT 'nursing.read','Xem trang Dieu duong (hang doi tiep don + ghi sinh hieu)','Xem trang Điều dưỡng (hàng đợi tiếp đón + ghi sinh hiệu)'
  UNION ALL SELECT 'package_subscription.cancel','Huy subscription (kem hoan tien theo ty le chua dung)','Huỷ subscription (kèm hoàn tiền theo tỷ lệ chưa dùng)'
  UNION ALL SELECT 'package_subscription.collect','Thu not tien goi dinh muc','Thu nốt tiền gói định mức'
  UNION ALL SELECT 'package_subscription.extend','Gia han goi dich vu da het han (con dinh muc)','Gia hạn gói dịch vụ đã hết hạn (còn định mức)'
  UNION ALL SELECT 'package_subscription.read','Xem subscription/so du dinh muc cua benh nhan','Xem subscription/số dư định mức của bệnh nhân'
  UNION ALL SELECT 'package_subscription.sell','Ban goi dinh muc cho benh nhan','Bán gói định mức cho bệnh nhân'
  UNION ALL SELECT 'package_subscription.update','Gia han / dieu chinh subscription','Gia hạn / điều chỉnh subscription'
  UNION ALL SELECT 'package.create','Tao goi dinh muc moi','Tạo gói định mức mới'
  UNION ALL SELECT 'package.delete','Vo hieu hoa/xoa goi dinh muc','Vô hiệu hoá/xoá gói định mức'
  UNION ALL SELECT 'package.read','Xem danh sach/chi tiet goi dinh muc','Xem danh sách/chi tiết gói định mức'
  UNION ALL SELECT 'package.update','Cap nhat goi dinh muc','Cập nhật gói định mức'
  UNION ALL SELECT 'patient.clinical.write','Cap nhat du lieu lam sang (di ung, tien su benh) - chi danh cho nguoi hanh nghe','Cập nhật dữ liệu lâm sàng (dị ứng, tiền sử bệnh) - chỉ dành cho người hành nghề'
  UNION ALL SELECT 'patient.cross_branch_search','Mo khoa tim kiem benh nhan (theo ten/danh sach) tren toan bo cac chi nhanh - BR-25/BR-33','Mở khoá tìm kiếm bệnh nhân (theo tên/danh sách) trên toàn bộ các chi nhánh - BR-25/BR-33'
  UNION ALL SELECT 'rad_order.create','Tao chi dinh CDHA','Tạo chỉ định CĐHA'
  UNION ALL SELECT 'rad_order.delete','Xoa chi dinh CDHA','Xoá chỉ định CĐHA'
  UNION ALL SELECT 'rad_order.read','Xem chi dinh CDHA','Xem chỉ định CĐHA'
  UNION ALL SELECT 'rad_order.update','Cap nhat chi dinh CDHA','Cập nhật chỉ định CĐHA'
  UNION ALL SELECT 'recall.manage','Xu ly recall (goi/nhac/doi trang thai)','Xử lý recall (gọi/nhắc/đổi trạng thái)'
  UNION ALL SELECT 'recall.read','Xem danh sach recall/nhac tai kham','Xem danh sách recall/nhắc tái khám'
  UNION ALL SELECT 'reception.ticket.reassign','Dieu phoi luot kham (doi bac si / doi phong)','Điều phối lượt khám (đổi bác sĩ / đổi phòng)'
  UNION ALL SELECT 'report.build','Tu tao/sua/xoa bao cao qua Report Builder (khong can code)','Tự tạo/sửa/xoá báo cáo qua Report Builder (không cần code)'
  UNION ALL SELECT 'report.date_range.extended','Xem bao cao/dashboard voi khoang ngay mo rong (khac hom nay), vd theo thang/quy','Xem báo cáo/dashboard với khoảng ngày mở rộng (khác hôm nay), vd theo tháng/quý'
  UNION ALL SELECT 'report.pii_plaintext','Xem PII (CCCD/so BHYT/dia chi) dang plaintext trong bao cao - mac dinh chi super admin','Xem PII (CCCD/số BHYT/địa chỉ) dạng plaintext trong báo cáo - mặc định chỉ super admin'
  UNION ALL SELECT 'risk.read','Xem danh sach phan tang nguy co benh nhan','Xem danh sách phân tầng nguy cơ bệnh nhân'
  UNION ALL SELECT 'service.price_override','Tao/sua/xoa gia override dich vu theo chi nhanh/nhom (BR-70..BR-76)','Tạo/sửa/xoá giá override dịch vụ theo chi nhánh/nhóm (BR-70..BR-76)'
  UNION ALL SELECT 'setting.manage','Quan ly cau hinh he thong (sys_settings) qua UI admin','Quản lý cấu hình hệ thống (sys_settings) qua UI admin'
  UNION ALL SELECT 'stock_transfer.approve','Duyet phieu dieu chuyen kho (>= nguong)','Duyệt phiếu điều chuyển kho (>= ngưỡng)'
  UNION ALL SELECT 'stock_transfer.create','Tao phieu dieu chuyen kho','Tạo phiếu điều chuyển kho'
  UNION ALL SELECT 'stock_transfer.read','Xem phieu dieu chuyen kho','Xem phiếu điều chuyển kho'
  UNION ALL SELECT 'stock_transfer.receive','Nhan hang (chuyen RECEIVED/COMPLETED)','Nhận hàng (chuyển RECEIVED/COMPLETED)'
  UNION ALL SELECT 'stock_transfer.ship','Xuat hang di (chuyen IN_TRANSIT)','Xuất hàng đi (chuyển IN_TRANSIT)'
  UNION ALL SELECT 'telehealth.admin_mapping','Quan tri mapping dich vu/bac si/phong kham telehealth (Docosan)','Quản trị mapping dịch vụ/bác sĩ/phòng khám telehealth (Docosan)'
  UNION ALL SELECT 'telehealth.icd10_manage','Quan tri danh muc ICD-10 duoc phep tu van tu xa','Quản trị danh mục ICD-10 được phép tư vấn từ xa'
  UNION ALL SELECT 'telehealth.icd10_read','Xem danh muc ICD-10 duoc phep tu van tu xa','Xem danh mục ICD-10 được phép tư vấn từ xa'
  UNION ALL SELECT 'vital_sign.delete','Xoa sinh hieu','Xoá sinh hiệu'
  UNION ALL SELECT 'vital_sign.read','Xem sinh hieu','Xem sinh hiệu'
  UNION ALL SELECT 'vital_sign.write','Nhap sinh hieu','Nhập sinh hiệu'
) v ON v.code = p.code AND p.description = v.old_v
SET p.description = v.new_v;

-- 2) Role description (le_tan) ------------------------------------------------
UPDATE diab_his_sec_roles
SET description = 'Theo dõi hàng đợi tiếp đón, đưa bệnh nhân vào khám, ghi sinh hiệu, hỗ trợ CLS'
WHERE id = '00000000-0000-0000-0000-000000000007'
  AND description = 'Theo doi hang doi tiep don, dua benh nhan vao kham, ghi sinh hieu, ho tro CLS';

-- 3) System settings descriptions --------------------------------------------
UPDATE diab_his_sys_settings
SET description = 'Tỷ lệ cọc tối thiểu (%) khi bán gói định mức trả trước'
WHERE setting_key = 'pkg.min_deposit_percent'
  AND description = 'Ty le coc toi thieu (%) khi ban goi dinh muc tra truoc';

UPDATE diab_his_sys_settings
SET description = 'Số ngày trước khi hết hạn gói để gửi cảnh báo nhắc nhở'
WHERE setting_key = 'pkg.expiry_remind_days'
  AND description = 'So ngay truoc khi het han goi de gui canh bao nhac nho';

UPDATE diab_his_sys_settings
SET description = 'Số ngày quá hạn công nợ (tính từ ngày mua) để cảnh báo'
WHERE setting_key = 'pkg.overdue_alert_days'
  AND description = 'So ngay qua han cong no (tinh tu ngay mua) de canh bao';

UPDATE diab_his_sys_settings
SET description = 'Số ngày gia hạn gói đã hết hạn còn định mức (H-14/FR-1211). 0 = tắt tính năng.'
WHERE setting_key = 'package_expiry_extension_days'
  AND description = 'So ngay gia han goi da het han con dinh muc (H-14/FR-1211). 0 = tat tinh nang.';

-- 4) Feature flag descriptions (match theo gia tri cu) ------------------------
UPDATE diab_his_sys_feature_flags SET description = 'AI gợi ý chẩn đoán (Azure OpenAI GPT-4o)'
  WHERE description = 'AI goi y chan doan (Azure OpenAI GPT-4o)';
UPDATE diab_his_sys_feature_flags SET description = 'Tự động gửi hồ sơ BHYT sau khi đóng ca'
  WHERE description = 'Tu dong gui ho so BHYT sau khi dong ca';
UPDATE diab_his_sys_feature_flags SET description = 'Phát hành hoá đơn điện tử sau khi thu tiền'
  WHERE description = 'Phat hanh hoa don dien tu sau khi thu tien';
UPDATE diab_his_sys_feature_flags SET description = 'BM-103: bỏ bắt buộc ký số khi đóng lượt khám trên staging (chưa có thiết bị ký số)'
  WHERE description = 'BM-103: bo bat buoc ky so khi dong luot kham tren staging (chua co thiet bi ky so)';
UPDATE diab_his_sys_feature_flags SET description = 'Đồng bộ dị ứng vào FHIR AllergyIntolerance'
  WHERE description = 'Dong bo di ung vao FHIR AllergyIntolerance';
UPDATE diab_his_sys_feature_flags SET description = 'Cho phép export FHIR Bundle cho encounter'
  WHERE description = 'Cho phep export FHIR Bundle cho encounter';
