# Báo cáo đồng bộ SUNS → HIS production — 10/11/2026

> Thực thi: 10/11/2026 lúc ~08:08–08:17 (UTC+7). Phương án A (gia tăng + cập nhật).
> Người thực hiện: Claude (Migration Agent), duyệt bởi user.

---

## 1. Backup

| File | Kích thước | Verify |
|------|-----------|--------|
| `/home/stackops/backups/pro-his/prodiab_his_20261110_080822_pre_sync_20261110.sql.gz` | 1.6MB | gzip OK |
| `/home/stackops/backups/pro-his/prodiab_his_20261110_081651_pre_fullsync.sql.gz` | 1.7MB | gzip OK |

Backup thứ 2 chụp sau lần sync đầu (trước full sync per-encounter).

---

## 2. Luồng 1 — Master từ web SUNS

**Trạng thái: CHƯA THỰC HIỆN — SUNS chưa đăng nhập.**

Khi mở https://diabclinic.suns.com.vn trên Chrome, trang hiển thị form đăng nhập (chưa có session). Theo kế hoạch: làm Luồng 2 trước, báo lại để user đăng nhập.

**Việc user cần làm:**
1. Đăng nhập vào https://diabclinic.suns.com.vn trên Chrome.
2. Thông báo để agent chạy lại trích xuất suns-master/suns-catalog và import_suns_master.py + import_suns_catalog.py.

---

## 3. Luồng 2 — Lượt khám từ diab_his (HOÀN TẤT)

### 3.1 Số lượng nguồn vs đích (sau toàn bộ Luồng 2)

| Bảng | Nguồn (diab_his) | Đích cuối | Thêm mới | Ghi chú |
|------|-----------------|-----------|----------|---------|
| BN (LEG active) | 393 | 338 | +32 | 55 BN dedup đợt 16/10 không phục hồi |
| Lượt khám (LEG active) | 711 | 630 | +59 | 81 lượt soft-delete giữ nguyên |
| Sinh hiệu | 231 | 191 | +2 thực + 17 derived | 231 nguồn, 191 đích (40 chênh: vitals derived đã có từ trước) |
| Lab orders | 591 | 546 | +85 | 356 enc đã có orders → skip; 85 mới cho 59 lượt mới |
| Lab results (active) | 3.201 | 2.793 | +592 | 97 enc đã có → skip; 592 cho lượt mới |
| Chẩn đoán | — | 1.094 | +225 | Tách từ EMR, 180 R69 giữ |
| Prescriptions | — | 174 | +47 | 127 enc đã có → skip; 47 mới |
| Prescription items | — | 466 | +182 | — |
| Hóa đơn lịch sử | — | 690 | +59 | 1 billing/lượt mới |
| Lịch hẹn | — | 91 | +11 | Tái khám có ngày |
| Files metadata | 214 | 214 | +33 | 100 enc đã có → skip; 33 mới + 33 links |
| EMR section SUNS | — | 393 updated | — | — |

### 3.2 Lý giải chênh lệch nguồn↔đích

- **BN active 338 vs 393**: 55 BN đã dedup/soft-delete đợt 16/10, không phục hồi đúng thiết kế.
- **Lượt active 630 vs 711**: 81 lượt soft-delete, giữ nguyên.
- **Lab results 2.793 vs 3.201**: 408 chênh — một phần thuộc lượt đã soft-delete (81), một phần kết quả XN không có order mapping (nguồn HIS cũ thiếu khóa ngoại).
- **Lab orders 546 vs 591**: 45 chênh — tương tự, một số lượt không còn active.
- **Vitals 191 vs 231**: 40 chênh — nguồn `cli_vital_signs` có 231 bản ghi, một số thuộc lượt đã soft-delete.

### 3.3 Cập nhật bệnh nhân cũ

16/17 BN cũ có thay đổi sau 2026-10-16 được UPDATE (full_name, phone, email, gender, date_of_birth, occupation, ethnicity, blood_type, nationality, marital_status).
1 BN bỏ qua: `DIAB2512110006` (đã dedup, deleted_at IS NOT NULL).

### 3.4 Fix bác sĩ + EMR

- `fix_doctor_from_suns_20261017.sql`: 207 lượt được map bác sĩ.
- `fix_doctor_from_suns_sokhambenh_20261017.sql`: 206 bản ghi sổ khám bệnh cập nhật.
- EMR section SUNS: 393 lượt updated.

---

## 4. Thay đổi scripts

### migrate_legacy_his.py — guards per-encounter (2026-11-10)

Thay thế guard "per-tenant" (nếu tenant đã có dữ liệu → bỏ qua toàn bộ) ở bước 4–8 bằng **guard per-encounter**:

- Bước 4 (Vitals): build `already_enc` từ `diab_his_enc_vital_signs`, skip encounter đã có vitals.
- Bước 5 (Lab orders): build `already_enc_orders`, skip encounter đã có orders.
- Bước 6 (Lab results): build `already_enc_results`, skip encounter đã có results; đồng thời chỉ insert result nếu có order mới (order_map).
- Bước 7 (Medications): build `already_enc_rx` từ `diab_his_pha_prescriptions`, skip encounter đã có prescription.
- Bước 8 (Files): build `already_enc_files` từ `diab_his_fil_cls_uploads`, skip encounter đã có file links.

Script idempotent: chạy lại an toàn, không tạo trùng bản ghi.

---

## 5. Việc user cần làm

1. **Đăng nhập SUNS** (https://diabclinic.suns.com.vn trên Chrome) → thông báo để agent chạy Luồng 1 (master data: phòng, nhân sự, dịch vụ, thuốc, gói DV).
2. **pii-backfill** cho 32 BN mới: `POST /api/v1/admin/encryption/pii-backfill` (cần admin + 2FA). Script không tự làm bước này.
3. Kiểm tra ngẫu nhiên các lượt mới trên giao diện HIS (ví dụ LEG-665, LEG-668, LEG-676, LEG-707..711).

---

## 6. Verify

- Backend errors trong 10 phút sau full sync: **0**
- 3 lượt mới xác minh ngẫu nhiên: LEG-665 (1 lab, 2 rx items), LEG-668 (1 lab, 0 rx), LEG-676 (1 lab, 2 rx items).
- 5 BN cập nhật: updated_at = 2026-11-10, dữ liệu có dấu.
- Chênh lệch nguồn/đích giải thích được.

---

## 7. Rollback

Restore backup thứ 2 (trạng thái sau sync đầu, trước full sync per-encounter):
```
zcat /home/stackops/backups/pro-his/prodiab_his_20261110_081651_pre_fullsync.sql.gz \
  | docker exec -i pro-his-db bash -c "MYSQL_PWD=<pass> mysql -uroot prodiab_his"
```

Restore về trước toàn bộ:
```
zcat /home/stackops/backups/pro-his/prodiab_his_20261110_080822_pre_sync_20261110.sql.gz \
  | docker exec -i pro-his-db bash -c "MYSQL_PWD=<pass> mysql -uroot prodiab_his"
```
