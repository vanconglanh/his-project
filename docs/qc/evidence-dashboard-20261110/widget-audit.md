# Audit widget Dashboard Tổng quan + /reports — 2026-11-10

Phạm vi: mọi chart/ô số trên màn Tổng quan (`/`, `/dashboard`) và các query doanh thu dùng chung
với `/reports`. Giá trị prod truy vấn ĐỌC trực tiếp trên `pro-his-db` (tenant 1), kỳ mặc định 30 ngày.
Giá trị staging lấy từ ảnh evidence (`stg-db-his`, data demo nhỏ).

Kết luận: **trống/0 do lỗi query/map → đã sửa; trống/0 do dữ liệu thật thiếu → ghi rõ nguồn cần bổ sung.**

| # | Widget | Staging | Prod (query trực tiếp) | 0/trống do | Đã sửa |
|---|--------|---------|------------------------|------------|--------|
| 1 | Doanh thu kỳ | 545.000đ | **184.724.300đ** | — (có data) | Query: `finalized_at`+`paid_amount`+status PAID set (trước `FINALIZED`+`created_at` → sai) |
| 2 | Lượt khám kỳ | 19 | **76** | — | — |
| 3 | Bệnh nhân mới | 22 | **44** | — | — |
| 4 | Bệnh nhân tái khám | 0 | **17** | — (staging data ngắn) | Query mới |
| 5 | Đang chờ / đang khám | 6 / 23 | **0 / 59** | DATA: 59 encounter LEG import kẹt `IN_PROGRESS` (chưa đóng) | Không phải lỗi query. **Cần**: script đóng encounter LEG lịch sử sang `DONE` |
| 6 | Công nợ còn phải thu | 880.000đ | **0đ** | DATA thật: mọi hoá đơn LEG đã `PAID`, `balance=0` | Đúng data |
| 7 | Lịch hẹn hôm nay + đến khám | 0 / "—" | **2 / 0%** | DATA: lịch hẹn chỉ có trạng thái `PENDING`,`NO_SHOW` (chưa dùng check-in) | Query đúng. FE: không chia 0 khi =0 → "Chưa có lịch hẹn". **Cần**: quy trình check-in cập nhật trạng thái `CHECKED_IN/COMPLETED` |
| 8 | Quá hạn tái khám | 16 | **52** | — (có data) | Query mới |
| 9 | HbA1c đạt mục tiêu <7% | 50% (2/4) | **70% (21/30)** | — | Nhận diện mã HbA1c SUNS + lấy giá trị cột `value` (value_numeric NULL) + lọc %; trước = 0 |
| 10 | BN nguy cơ cao | 0 | **0** | DATA thật: `risk_level` toàn `INSUFFICIENT_DATA` | Query đúng. **Cần**: chạy job tính risk (`diab_his_cli_patient_risk_flag`) |
| 11 | BHYT chờ xử lý | 0 | **0** | DATA thật: cả `diab_his_int_bhyt_exports` và `diab_his_bhyt_exports` RỖNG (chưa phát sinh hồ sơ BHYT) | Query đúng. **Cần**: dữ liệu export BHYT khi đi vào vận hành |
| 12 | Xu hướng doanh thu | có data | **có data** (184M phân bổ) | — | Như #1 |
| 13 | Lượt khám 30 ngày (trend) | có data | **76 phân bổ** | — | `COALESCE(started_at,created_at)` |
| 14 | Top bác sĩ (doanh thu) | 2 BS có thanh | **có data** | — | `paid_amount` + status set (trước = 0) |
| 15 | Top thuốc (doanh thu) | 4 thuốc có tên | **có data** | — | Tên `COALESCE(name_vi,name_en,name,generic_name)` + trả `TotalRevenue` |
| 16 | Doanh thu theo nhóm | XN, CĐHA | **Khám 113.9M, Thuốc 47.4M, XN 22.4M, CĐHA 1.1M** | — | Widget mới |
| 17 | Phân bố HbA1c | <6,6-7,8-9,>=9 | **30 BN có phân bố thật** | — | Latest-per-patient, cùng logic mapping |
| 18 | Tỉ lệ biến chứng | "Chưa có dữ liệu" (staging rỗng) | **Thận 1, Tim mạch 1, Mạch ngoại 1 (3 BN)** | staging DATA rỗng; prod có data | FE: loading/403 → "Chưa có dữ liệu" (hết skeleton vĩnh viễn); donut: nhãn giữa vành hết cắt mép |
| 19 | Cohort: Tổng BN ĐTĐ / kiểm soát tốt / Type 2 | 13 / 2 / 13 | **39 / 21 / —** | — | Mở rộng E10–E14+O24; mẫu số "x/y BN có HbA1c" thống nhất |
| 20 | Hoạt động gần đây | 6 dòng thật | **630 encounter nguồn** | — | Endpoint `/dashboard/recent-activity` mới (trước FE không truyền items → luôn rỗng) |
| 21 | Banner cảnh báo (Alerts) | rỗng | rỗng | LỖI/STUB: `GetAlertsAsync` trả list rỗng cố định | **Chưa sửa** (ngoài phạm vi đợt này) — TODO: dựng alert từ low_stock/near_expiry/bhyt/dtqg |

## Query /reports dùng chung đã sửa (cùng gốc lỗi `status='FINALIZED'` + `created_at`)
- `GetRevenueReportAsync` (Báo cáo doanh thu) → `finalized_at`+`paid_amount`+status set.
- `GetRevenueByServiceAsync` (Doanh thu theo dịch vụ, 2 query) → như trên.
- `GetReportPdfHandler` Financial PDF → như trên.
- `GetDoctorKpiAsync`, `GetTopDrugsAsync` → đã sửa ở đợt trước (paid_amount / tên thuốc).

## Dữ liệu thật thiếu (không phải lỗi dashboard) — nguồn cần bổ sung
- **Đang khám 59 (prod)**: encounter LEG import kẹt `IN_PROGRESS` → cần chuẩn hoá trạng thái lịch sử sang `DONE`.
- **BN nguy cơ cao = 0**: `risk_level` toàn `INSUFFICIENT_DATA` → cần chạy job tính điểm nguy cơ.
- **BHYT chờ = 0**: chưa phát sinh hồ sơ export BHYT.
- **Lịch hẹn đến khám 0%**: lịch hẹn chưa dùng trạng thái check-in (`CHECKED_IN/COMPLETED`).
- **Banner cảnh báo**: `GetAlertsAsync` còn là stub.

## Kiểm theo vai (staging, panel test login) — load đủ, không skeleton mãi, không ô trắng 403, lưới tự dồn

Quy ước: ✔ hiện đúng · ✖ ẩn theo quyền (đúng). Ảnh: `role-1-admin` … `role-7-ktv`.
Widget tài chính gate theo `report.read`: Doanh thu kỳ, Công nợ, Xu hướng DT, Top bác sĩ, Top thuốc, Doanh thu theo nhóm.

| Widget | Admin | Bác sĩ | Lễ tân | Dược sĩ | Kế toán | KTV |
|--------|:---:|:---:|:---:|:---:|:---:|:---:|
| report.read | ✔ | ✔ | ✔ | ✖ | ✔ | ✖ |
| Doanh thu kỳ | ✔ | ✔ | ✔ | ✖ | ✔ | ✖ |
| Lượt khám kỳ / BN mới / BN tái khám | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| Đang chờ/đang khám | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| Công nợ còn phải thu | ✔ | ✔ | ✔ | ✖ | ✔ | ✖ |
| Lịch hẹn hôm nay (0 → "Chưa có lịch hẹn") | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| Quá hạn tái khám / HbA1c / BHYT chờ | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| Xu hướng doanh thu | ✔ | ✔ | ✔ | ✖ | ✔ | ✖ |
| Lượt khám 30 ngày (chart) | ✔ | ✔ | ✔ | ✔ (full width) | ✔ | ✔ (full width) |
| Top bác sĩ / Top thuốc / Doanh thu theo nhóm | ✔ | ✔ | ✔ | ✖ | ✔ | ✖ |
| Phân bố HbA1c | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| Tỉ lệ biến chứng (staging rỗng → "Chưa có dữ liệu", KHÔNG skeleton) | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |
| Hoạt động gần đây | ✔ | ✔ | ✔ | ✔ | ✔ | ✔ |

Kết quả: cả 6 vai dashboard **load đủ, không skeleton vĩnh viễn, không ô trắng do 403, lưới tự dồn lấp đầy** (card ẩn → card còn lại giãn; chart đứng một mình → full width). Vai **Điều dưỡng KHÔNG có trong panel test login** (panel chỉ seed: Quản trị viên, Bác sĩ, Bác sĩ 2, Lễ tân, Dược sĩ, Kế toán, Kỹ thuật viên) → chưa chụp được; cần tài khoản điều dưỡng thật hoặc bổ sung nút test để kiểm.

## Cập nhật 2026-11-10 (bổ sung vai Điều dưỡng + fix dữ liệu)
- Đã thêm nút **"Điều dưỡng"** vào panel test login + seed `dieuduong.test@diabtest.local` (tenant 2, role `dieu_duong`). Ảnh `role-6-dieuduong.jpg`: dashboard **load đủ, tài chính ẩn (không report.read), lưới tự dồn, không skeleton** — giống nhóm phi tài chính (Dược sĩ/KTV). **Đủ 7 vai** đã kiểm.
- Vai Điều dưỡng trong bảng vai×widget: cột giống **Dược sĩ/KTV** (ẩn mọi widget tài chính, hiện mọi widget vận hành/lâm sàng).
- **Fix #5 "đang khám 59" (prod)**: migration 9237 đóng 59 lượt LEG kẹt IN_PROGRESS → DONE (backup 59 dòng). "Đang chờ/đang khám" prod nay = 0/0.
