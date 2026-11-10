# Báo cáo đồng bộ SUNS → HIS production — 10/11/2026

> Thực thi: 10/11/2026 lúc ~08:08–08:12 (UTC+7). Phương án A (gia tăng + cập nhật).
> Người thực hiện: Claude (Migration Agent), duyệt bởi user.

---

## 1. Backup

| File | Kích thước | Verify |
|------|-----------|--------|
| `/home/stackops/backups/pro-his/prodiab_his_20261110_080822_pre_sync_20261110.sql.gz` | 1.6MB | gzip OK |

---

## 2. Luồng 1 — Master từ web SUNS

**Trạng thái: CHƯA THỰC HIỆN — SUNS chưa đăng nhập.**

Khi mở https://diabclinic.suns.com.vn trên Chrome, trang hiển thị form đăng nhập (chưa có session). Theo kế hoạch: làm Luồng 2 trước, báo lại để user đăng nhập.

**Việc user cần làm:**
1. Đăng nhập vào https://diabclinic.suns.com.vn trên Chrome.
2. Thông báo để agent chạy lại trích xuất suns-master/suns-catalog và import_suns_master.py + import_suns_catalog.py.

---

## 3. Luồng 2 — Lượt khám từ diab_his

### 3.1 Số lượng trước và sau

| Bảng | Nguồn (diab_his) | Đích trước | Đích sau | Thêm mới | Ghi chú |
|------|-----------------|-----------|----------|----------|---------|
| BN (LEG active) | 393 (STATUS=1) | 306 | 338 | +32 | 55 BN dedup đợt 16/10 không phục hồi |
| Lượt khám (LEG active) | 711 (STATUS=1) | 571 | 630 | +59 | 81 lượt soft-delete giữ nguyên |
| Chẩn đoán | — | ~869 | 1.094 | +225 | Tách từ EMR, 180 R69 giữ |
| Sinh hiệu | — | ~172 | 189 | +17 | Derived từ EMR content |
| Lab results (active) | — | 2.201 | 2.201 | 0 | Lượt mới chưa có lab thực từ SUNS |
| Hóa đơn lịch sử | — | 631 | 690 | +59 | 1 billing/lượt mới |
| Lịch hẹn | — | 80 | 91 | +11 | Tái khám có ngày |

### 3.2 Cập nhật bệnh nhân cũ

16/17 BN có thay đổi sau 2026-10-16 đã được UPDATE (full_name, phone, email, gender, date_of_birth, occupation, ethnicity, blood_type, nationality, marital_status).
1 BN bỏ qua: `DIAB2512110006` (đã dedup, deleted_at IS NOT NULL).

### 3.3 Fix bác sĩ

- `fix_doctor_from_suns_20261017.sql`: 207 lượt được map bác sĩ.
- `fix_doctor_from_suns_sokhambenh_20261017.sql`: 206 bản ghi sổ khám bệnh được cập nhật.

### 3.4 EMR section SUNS

393 lượt được cập nhật section "Dữ liệu gốc SUNS" trong EMR.

---

## 4. Hạn chế cần lưu ý

### Lab orders/results, Prescriptions, Files cho 59 lượt mới

`migrate_legacy_his.py` hiện dùng guard "tenant đã có dữ liệu → bỏ qua" cho bước 4–8 (vitals thực, lab orders/results, thuốc, files). Do tenant 1 đã có dữ liệu từ đợt 16/10, 59 lượt mới **không có** các dữ liệu này từ SUNS.

`fix_visit_completeness_20261017.py` đã bù phần sinh hiệu derived (+17) và metadata files (181 migrated), nhưng không có lab/rx thực từ DB.

**Hướng xử lý dài hạn:** Sửa migrate_legacy_his.py bước 4–8 để check per-encounter (`WHERE enc_id = ?`) thay vì per-tenant, rồi chạy lại cho các encounter chưa có data. Đề xuất làm trước ngày cutover.

---

## 5. Việc user cần làm

1. **Đăng nhập SUNS** (https://diabclinic.suns.com.vn) → thông báo để agent chạy Luồng 1 (master data).
2. **pii-backfill** cho 32 BN mới: `POST /api/v1/admin/encryption/pii-backfill` (cần admin + 2FA). Script không tự làm bước này vì cần xác thực admin.
3. Kiểm tra ngẫu nhiên 5 lượt mới trên giao diện HIS (LEG-707 đến LEG-711).

---

## 6. Verify

- Backend errors trong 10 phút sau sync: **0**
- 5 lượt mới ngẫu nhiên: LEG-707 đến LEG-711, tên có dấu, SĐT hợp lệ.
- 5 BN cập nhật: updated_at = 2026-11-10, dữ liệu có dấu.
- Chênh lệch nguồn/đích giải thích được (55 dedup, 81 lượt soft-delete).

---

## 7. Rollback

Restore: `zcat /home/stackops/backups/pro-his/prodiab_his_20261110_080822_pre_sync_20261110.sql.gz | docker exec -i pro-his-db bash -c "MYSQL_PWD=<pass> mysql -uroot prodiab_his"`
