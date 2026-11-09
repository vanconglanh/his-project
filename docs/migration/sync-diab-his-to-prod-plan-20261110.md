# Kế hoạch đồng bộ đầy đủ diab_his (SUNS) → HIS production — 10/11/2026

> Trạng thái: **KẾ HOẠCH, CHƯA CHẠY.** Chờ duyệt trước khi thực thi.
> Nguồn: `diab_his` (container `pro-db-my8`), chỉ đọc. Đích: `prodiab_his` (container `pro-his-db`), tenant 1. Cùng server VNG.

## 0. Hai luồng dữ liệu

| Luồng | Nguồn | Cách lấy lần trước | Script nạp vào HIS |
|---|---|---|---|
| **1. Master / danh mục** (phòng, nhân sự, phác đồ, gói DV, dịch vụ + giá, thuốc) | Web SUNS https://diabclinic.suns.com.vn | Trích xuất từ giao diện SUNS (user đăng nhập) → `suns-master-20261016.json`, `suns-catalog-20261015.json` | `import_suns_master.py`, `import_suns_catalog.py` (idempotent, ON DUPLICATE KEY UPDATE / INSERT IGNORE) |
| **2. Lượt khám** (bệnh nhân, lượt, sinh hiệu, XN, thuốc, chẩn đoán…) | API SUNS → DB `diab_his` (đồng bộ tự động, đang chạy) | `migrate_legacy_his.py` + `fix_visit_completeness_20261017.py` + `fix_doctor_*` | như cột bên trái — chi tiết mục 1–4 |

### Luồng 1 — Master từ web SUNS
1. User đăng nhập SUNS trên Chrome (agent không nhập mật khẩu).
2. Agent trích lại các danh mục giống lần 15–16/10 → `suns-master-<ngày>.json`, `suns-catalog-<ngày>.json`.
3. So sánh với file JSON cũ → báo cáo: thêm mới / đổi giá / đổi tên / ngưng dùng.
4. Chạy `--dry-run` hai script import trên production → duyệt số liệu.
5. Backup DB → chạy thật. Danh mục ngưng dùng bên SUNS: đánh dấu inactive, **không xoá** (lượt khám cũ còn tham chiếu).
6. Làm **trước** luồng 2, để lượt khám mới map được dịch vụ/thuốc/bác sĩ mới.

## 1. Hiện trạng luồng 2 (kiểm tra chỉ đọc ngày 10/11/2026)

| Hạng mục | Nguồn diab_his | Đích production (LEG-*) | Chênh lệch ước tính |
|---|---|---|---|
| Bệnh nhân | 393 (mới nhất 09/11) | 361 (import 16/10) | ~32 mới |
| Lượt khám | 711 (mới nhất 09/11) | 652 | ~59 mới |
| Sinh hiệu | 231 | (theo lượt) | phần của lượt mới |
| Kết quả XN | 3.201 | ~2.255 active | phần của lượt mới |
| Thuốc | 665 | (theo lượt) | phần của lượt mới |

- SUNS → diab_his **vẫn đang đồng bộ** (data mới tới 09/11).
- Production **chưa có dữ liệu nhập trực tiếp** (0 bệnh nhân, 0 lượt khám không phải LEG-*), nên chưa có rủi ro trùng với dữ liệu phòng khám tự nhập.
- Lần import cuối: 16/10 (migrate), 17/10 (bổ sung chẩn đoán, hóa đơn, lịch hẹn, file, EMR section SUNS, sửa bác sĩ).

## 2. Phạm vi "full"

1. **Thêm mới:** bệnh nhân, lượt khám và toàn bộ dữ liệu đi kèm phát sinh sau 16/10.
2. **Cập nhật bản ghi cũ đã sửa bên SUNS** sau 16/10 (đổi SĐT, địa chỉ, chẩn đoán, kết quả XN bổ sung muộn…). Script hiện tại chỉ `INSERT IGNORE` nên **không** cập nhật phần này — cần bổ sung.
3. **Bổ sung đồng bộ cho lượt mới** các bước đã làm tay đợt 17/10: chẩn đoán ICD, hóa đơn lịch sử, lịch hẹn tái khám, tệp đính kèm, section "Dữ liệu gốc SUNS" trong EMR, map bác sĩ.
4. **Không đồng bộ:** user/role, tồn kho dược, cấu hình tenant (giữ như production hiện tại). Nhân sự mới bên SUNS: chỉ cập nhật chức danh/CCHN cho user đã có; user mới phải tạo tay trên HIS rồi chạy lại luồng 1.

## 3. Phương án

| | A. Gia tăng + cập nhật (đề xuất) | B. Xoá LEG-* rồi import lại từ đầu |
|---|---|---|
| Cách làm | Thêm bản ghi mới; so khớp theo mã nguồn (MRN, `LEG-<id>`) để cập nhật bản ghi đã đổi | Soft-delete/xoá toàn bộ LEG-*, chạy lại toàn bộ chuỗi script 16–17/10 |
| Ưu | Giữ nguyên UUID, link, file đã có; các sửa tay 16–17/10 không mất | Dữ liệu sạch, khớp 100% nguồn |
| Nhược | Phải viết thêm phần cập nhật | Phải chạy lại mọi bản sửa tay (dedup, ICD, bác sĩ), UUID đổi, rủi ro cao hơn |
| Rủi ro | Thấp | Trung bình |

Đề xuất **A**. Chỉ cân nhắc B nếu kiểm tra ở bước 4.1 thấy lệch nhiều bản ghi cũ.

## 4. Các bước thực hiện (phương án A)

### 4.1 Chuẩn bị (không ghi DB)
1. Copy script mới nhất lên server: `migrate_legacy_his.py`, `fix_visit_completeness_20261017.py`, `fix_doctor_from_suns*.sql`, `sync_incremental.sh`.
2. Chạy `DRY_RUN=1 ./sync_incremental.sh` → số bản ghi sẽ thêm.
3. Viết script so khớp chỉ đọc: liệt kê bản ghi cũ (bệnh nhân, lượt, XN) có `UPDATED_AT > 2026-10-16` ở nguồn và trường nào khác đích.
4. Kiểm tra bệnh nhân đã dedup/soft-delete đợt 16/10 **không bị import lại** (script check theo mã, kể cả bản ghi `deleted_at` khác NULL).

### 4.2 Bổ sung script
1. `migrate_legacy_his.py`: thêm chế độ `--update-changed` (UPDATE theo khoá nguồn, chỉ các cột lấy từ SUNS; không ghi đè cột HIS tự sinh).
2. Gói các bước 17/10 thành bước chạy được cho lượt mới (lọc theo lượt chưa có hóa đơn/lịch hẹn/section SUNS), idempotent.
3. Chạy thử toàn bộ chuỗi trên **staging** với bản copy DB production (DB riêng, không public) → so số liệu.

### 4.3 Chạy production (khung giờ ngoài giờ khám, ~30–45 phút)
1. Backup `mysqldump` đầy đủ `prodiab_his` → `/home/stackops/backups/pro-his/`, kiểm `gzip -t`.
2. Chạy theo thứ tự: thêm mới → cập nhật thay đổi → chẩn đoán → bác sĩ → hóa đơn → lịch hẹn → file → EMR section SUNS.
3. Mã hóa PII (SĐT/CMND) + blind index cho bệnh nhân mới: chạy `POST /api/v1/admin/encryption/pii-backfill` (admin + 2FA, user tự thao tác).
4. Không restart backend nếu không cần; nếu có thì restart `pro-his-nginx` sau đó.

### 4.4 Kiểm tra sau đồng bộ
1. Đối chiếu số lượng nguồn ↔ đích từng bảng (bảng như mục 1, chênh lệch = 0 hoặc giải thích được).
2. Chọn ngẫu nhiên 5 lượt mới + 5 bệnh nhân cũ có sửa: so từng trường với SUNS.
3. Tìm bệnh nhân mới theo SĐT trên giao diện (kiểm blind index).
4. Log backend không lỗi mới.
5. Ghi báo cáo `docs/migration/sync-report-<ngày>.md`.

### 4.5 Rollback
Restore dump ở 4.3.1 (production chưa có dữ liệu nhập trực tiếp nên restore không mất gì; nếu phòng khám đã dùng thì phải chặn nhập liệu trong khung giờ chạy).

## 5. Về lâu dài

Khi phòng khám chuyển sang nhập trực tiếp trên HIS mới, phải chọn **một ngày cắt (cutover)**:
- Trước ngày cắt: đồng bộ định kỳ (vd hằng đêm) bằng chuỗi script trên.
- Sau ngày cắt: **dừng đồng bộ**, SUNS chỉ để tra cứu. Đồng bộ hai chiều không nằm trong kế hoạch này.
- Nếu cần chạy song song một thời gian: bệnh nhân tạo mới trên HIS phải kiểm trùng SĐT + họ tên + năm sinh với bệnh nhân LEG trước khi tạo.

## 6. Cần chốt

1. Chọn phương án A hay B.
2. Khung giờ chạy production.
3. Có cần đồng bộ định kỳ đến ngày cutover không, và ngày cutover dự kiến.
4. Bệnh nhân bị sửa ở cả hai nơi (nếu có): ưu tiên dữ liệu SUNS hay HIS.
