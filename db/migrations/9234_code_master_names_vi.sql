-- ============================================================
-- Migration: 9234_code_master_names_vi
-- Mo ta: Doi ten 27 nhom ma (diab_his_sys_code_master) seed o 9035 tu tieng Viet
--   khong dau sang tieng Viet co dau (man Quan tri > Danh muc ma). Them "Siro" cho DRUG_FORM.SYRUP.
--   Chi UPDATE khi ten van con la gia tri seed goc -> khong ghi de ten admin da tu sua.
-- Idempotent: YES
-- ============================================================
SET NAMES utf8mb4;

UPDATE diab_his_sys_code_master m
JOIN (
  SELECT 'GENDER' id, 'Gioi tinh' old_name, 'Giới tính' new_name
  UNION ALL SELECT 'BLOOD_TYPE','Nhom mau','Nhóm máu'
  UNION ALL SELECT 'NATIONALITY','Quoc tich','Quốc tịch'
  UNION ALL SELECT 'MARITAL_STATUS','Tinh trang hon nhan','Tình trạng hôn nhân'
  UNION ALL SELECT 'PATIENT_TYPE','Doi tuong benh nhan','Đối tượng bệnh nhân'
  UNION ALL SELECT 'VISIT_TYPE','Loai kham (tiep don)','Loại khám (tiếp đón)'
  UNION ALL SELECT 'RELATIONSHIP','Quan he lien he','Quan hệ liên hệ'
  UNION ALL SELECT 'ENCOUNTER_TYPE','Loai luot kham','Loại lượt khám'
  UNION ALL SELECT 'ENCOUNTER_STATUS','Trang thai luot kham','Trạng thái lượt khám'
  UNION ALL SELECT 'DIABETES_TYPE','Loai dai thao duong','Loại đái tháo đường'
  UNION ALL SELECT 'MODALITY','Phuong thuc CDHA','Phương thức CĐHA'
  UNION ALL SELECT 'CLS_PRIORITY','Do uu tien CLS','Độ ưu tiên CLS'
  UNION ALL SELECT 'LAB_RESULT_FLAG','Co ket qua xet nghiem','Cờ kết quả xét nghiệm'
  UNION ALL SELECT 'DRUG_FORM','Dang bao che','Dạng bào chế'
  UNION ALL SELECT 'SERVICE_CATEGORY','Nhom dich vu','Nhóm dịch vụ'
  UNION ALL SELECT 'VAT_RATE','Thue VAT','Thuế VAT'
  UNION ALL SELECT 'PRESCRIPTION_STATUS','Trang thai don thuoc','Trạng thái đơn thuốc'
  UNION ALL SELECT 'DRUG_STATUS','Trang thai thuoc','Trạng thái thuốc'
  UNION ALL SELECT 'STOCK_ADJUST_REASON','Ly do dieu chinh kho','Lý do điều chỉnh kho'
  UNION ALL SELECT 'BILLING_STATUS','Trang thai hoa don','Trạng thái hoá đơn'
  UNION ALL SELECT 'INSURANCE_TYPE','Loai bao hiem','Loại bảo hiểm'
  UNION ALL SELECT 'EINVOICE_PROVIDER','Nha cung cap HDDT','Nhà cung cấp HĐĐT'
  UNION ALL SELECT 'APPOINTMENT_STATUS','Trang thai lich hen','Trạng thái lịch hẹn'
  UNION ALL SELECT 'APPOINTMENT_SOURCE','Nguon lich hen','Nguồn lịch hẹn'
  UNION ALL SELECT 'USER_STATUS','Trang thai nguoi dung','Trạng thái người dùng'
  UNION ALL SELECT 'TENANT_STATUS','Trang thai phong kham','Trạng thái phòng khám'
  UNION ALL SELECT 'COMMON_STATUS','Trang thai chung','Trạng thái chung'
) v ON v.id = m.id AND m.name = v.old_name
SET m.name = v.new_name;

UPDATE diab_his_sys_code_detail
SET name = 'Siro'
WHERE code_master_id = 'DRUG_FORM' AND code = 'SYRUP' AND name = 'Syrup';
