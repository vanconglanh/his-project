# Mang form nhập bệnh án SUNS sang Pro-Diab HIS — Đặc tả & Bản đồ trường

> Nguồn: khảo sát (chỉ đọc) hệ SUNS `https://diabclinic.suns.com.vn`, màn **Khám chữa bệnh → Phiếu khám** (`#/NG/BV_PhieuKham`), tab **BỆNH ÁN**.
> Ngày khảo sát: 2026-11-13. Không tạo/sửa/xóa dữ liệu trên SUNS.

## 1. Kiến trúc form bệnh án của SUNS

Màn "Phiếu khám" của bác sĩ gồm 3 phần:

1. **Header sinh hiệu + chẩn đoán** (structured, luôn hiển thị):
   - Sinh hiệu: `M` (mạch), `T` (nhiệt độ), `H/A` (huyết áp), `NT` (nhịp thở), `CC` (chiều cao), `CN` (cân nặng), `VN` (vòng ngực/eo), `BMI`, `SPO2`.
   - Ghi chú: `Ghi chú theo bệnh nhân`, `Ghi chú từ quầy tiếp nhận`, `Lý do khám`, `Diễn biến`.
   - Chẩn đoán ICD-10: `CĐ sơ bộ`, `CĐ chính`, `Bệnh phụ`.
2. **Tab BỆNH ÁN**: dropdown **"Mẫu bệnh án"** + editor rich-text (CKEditor). Chọn mẫu sẽ nạp một **form có cấu trúc** (các textarea/checkbox theo bố cục Thông tư 32 hoặc mẫu riêng phòng khám).
3. **Các tab khác**: Chỉ định CLS, Chỉ định vật tư, Kết quả CLS & nhật ký, Xử trí thuốc, Hẹn TK & nghỉ hưởng, Chi phí, Theo dõi điều trị, Tập tin.

Các **mẫu bệnh án** (file HTML `/App/MauBenhAn/Pages/*.html`) phát hiện được:

| Mã mẫu SUNS | Tên | Ghi chú |
|---|---|---|
| `TT32_BenhAnNgoaiTru` | Bệnh án ngoại trú (Thông tư 32) | Mẫu chuẩn chung |
| `TT32_BenhAnNgoaiTruRHM` | Bệnh án ngoại trú Răng Hàm Mặt | Chuyên khoa RHM |
| `TT32_BenhAnNgoaiTruYHCT` | Bệnh án ngoại trú Y học cổ truyền | Rất dài (tứ chẩn, biện chứng luận trị) |
| `MauBenhAnBeoPhi` | **Mẫu bệnh án Béo phì / Chuyển hóa** | **Mẫu riêng của phòng khám DiaB** — quan trọng nhất cho khám ĐTĐ/béo phì |

## 2. Cơ chế tương đương bên HIS (đã có sẵn — không cần sửa code)

HIS đã có đúng cơ chế "mẫu bệnh án có cấu trúc":

- Bảng `diab_his_cli_emr_templates`: `content_json` (Tiptap doc, cho ghi chú tự do + diff + hash chữ ký) **và** `structured_json` (mảng `EmrFormField[]` — định nghĩa form). `tenant_id = NULL` = mẫu hệ thống (mọi tenant thấy). `speciality`, `is_default`, `is_system`.
- FE: khi bác sĩ chọn mẫu ở tab Bệnh án (`EmrTabPanel` + `EmrTemplateSelector`), nếu mẫu có `structured_json` thì `components/emr/DynamicFormRenderer.tsx` tự render form (field gom theo `group`). Giá trị nhập lưu vào `diab_his_enc_emr_contents.structured_values_json`.
- `EmrFormField`: `key, label, type(text|number|textarea|select|checkbox|checklist|date|radio), unit, required, group, colSpan, options, min/max/plausibleHint`.

→ Mang form SUNS = **định nghĩa `structured_json` tương ứng** rồi seed qua migration. **Không cần viết code BE/FE.**

## 3. Bản đồ trường: SUNS → HIS

### 3.1 Header (SUNS) — HIS đã có, KHÔNG đưa vào mẫu để tránh trùng

| Trường SUNS | Trạng thái HIS |
|---|---|
| Sinh hiệu M/T/H/A/NT/CC/CN/BMI/SPO2 | ĐÃ CÓ (khối sinh hiệu/vitals của encounter) |
| Lý do khám | ĐÃ CÓ (trường lý do khám encounter) |
| CĐ sơ bộ / CĐ chính / Bệnh phụ (ICD-10) | ĐÃ CÓ (chẩn đoán ICD-10 của encounter) |
| Ghi chú theo bệnh nhân / từ quầy tiếp nhận | ĐÃ CÓ (ghi chú encounter) |

→ Mẫu bệnh án HIS **chỉ bổ sung phần hỏi bệnh / tiền sử / khám lâm sàng / tổng kết** mà header chưa có.

### 3.2 Mẫu "Bệnh án Béo phì - Chuyển hóa (SUNS)" → HIS template `aaaaaaaa-0003...` (ENDOCRINOLOGY, mặc định)

34 trường / 13 nhóm. Ánh xạ nguyên trạng từ `MauBenhAnBeoPhi.html`:

| Nhóm (group) HIS | Trường SUNS gốc | type HIS |
|---|---|---|
| Tiền sử cân nặng | Cân nặng thấp/cao nhất từng có, Bắt đầu tăng cân khi, Từng điều trị giảm cân (Không/Có), PP đã áp dụng, Thay đổi cân nặng, PP đang áp dụng, Khó khăn khi giảm cân | text/radio/textarea |
| Triệu chứng cơ năng | Triệu chứng dạ dày, RL tiền đình, RL giấc ngủ, Đau đầu | checklist |
| Tiền sử dị ứng | Dị ứng (Thuốc/Thức ăn/Dịch truyền/Khác), Phản vệ độ | checklist/text |
| Thói quen - Tiền sử khác | Rượu, Ngoại khoa, Biện pháp tránh thai | checklist/text |
| Tiền sử bệnh lý - Tim mạch | THA, Bệnh mạch vành, Đau thắt ngực, RL nhịp, Khác | checklist |
| Tiền sử bệnh lý - Hô hấp | COPD, Hen, HC ngưng thở khi ngủ, Khác | checklist |
| Tiền sử bệnh lý - Tiêu hóa | GERDS, Sỏi mật, Viêm tụy, NAFLD, IBS/IBD | checklist |
| Tiền sử bệnh lý - Nội tiết, chuyển hóa | ĐTĐ, Tuyến giáp, PCOS, RL lipid máu, Khác | checklist |
| Tiền sử bệnh lý - Cơ xương khớp | Viêm/đau, Thoái hóa khớp, Thoát vị ĐĐ, Lupus, Khác | checklist |
| Tiền sử bệnh lý - Khác | Khối u, RL đông máu, Tăng men gan, Suy thận, Tâm lý; Thuốc đang sử dụng | checklist/textarea |
| Tiền sử gia đình | Bệnh lý gia đình; Người thân mắc (Cha mẹ/Anh chị em/Con) | textarea/checklist |
| Khám lâm sàng | Đau gai đen (Không/Có), Dạng người (Quả lê/Quả táo), khám theo cơ quan: Đầu-mặt-cổ, Tuần hoàn, Hô hấp, Tiêu hóa, Thận-tiết niệu-sinh dục, Thần kinh, Cơ-xương-khớp, Nội tiết/dinh dưỡng | radio/text |
| Mục tiêu & Kế hoạch | Mục tiêu khách hàng (bắt buộc), Kế hoạch của bác sĩ (bắt buộc) | textarea |

### 3.3 Mẫu "Bệnh án ngoại trú (TT32)" → HIS template `aaaaaaaa-0004...` (GENERAL)

15 trường / 5 nhóm, từ `TT32_BenhAnNgoaiTru.html`:

| Nhóm HIS | Trường SUNS |
|---|---|
| Hỏi bệnh | Quá trình bệnh lý (bắt buộc) |
| Tiền sử bệnh | Bản thân, Gia đình |
| Khám bệnh | Toàn thân, Các bộ phận, Tóm tắt KQ CLS, Chẩn đoán ban đầu (bắt buộc), Đã xử lý |
| Tổng kết bệnh án | Quá trình bệnh lý & diễn biến lâm sàng, Tóm tắt KQ XN CLS có giá trị chẩn đoán |
| Chẩn đoán ra viện | Bệnh chính, Bệnh kèm theo, Phương pháp điều trị, Tình trạng người bệnh ra viện, Hướng điều trị tiếp theo |

### 3.4 Chưa mang sang đợt này (ghi nhận)

- `TT32_BenhAnNgoaiTruRHM` (Răng Hàm Mặt) và `TT32_BenhAnNgoaiTruYHCT` (Y học cổ truyền): phòng khám DiaB là đa khoa/ĐTĐ, hai mẫu chuyên khoa này **chưa cần**; cấu trúc đã khảo sát, có thể seed thêm tương tự khi cần.
- SUNS gốc dùng checkbox đơn lẻ (vd `TungDieuTri_Khong`/`TungDieuTri_Co`); HIS gom lại thành `radio`/`checklist` cho đúng ngữ nghĩa và gọn hơn — tương đương về dữ liệu.

## 4. Đề xuất (không bắt buộc đợt này)

- Dữ liệu import SUNS cũ giữ ở `diab_his_enc_emr_contents.structured_values_json` (JSON thô hệ cũ) + `content_json` (Tiptap doc "Dữ liệu gốc SUNS"). Để map các giá trị STRUCTURED_DATA cũ vào đúng `key` của mẫu mới cần một bước transform riêng (đối chiếu tên trường hệ cũ ↔ `key` mẫu mới). Khuyến nghị làm thành migration data riêng khi có nhu cầu hiển thị lại form cũ theo mẫu mới.
- Có thể bổ sung auto-select mẫu `is_default` theo `speciality` của lượt khám ở `EmrTemplateSelector` (hiện bác sĩ vẫn chọn tay).

## 5. Triển khai

- Migration: `db/migrations/9240_seed_suns_emr_templates.sql` (idempotent `INSERT IGNORE`, id cố định).
- Không đổi code BE/FE. FE tự render qua `DynamicFormRenderer`.
