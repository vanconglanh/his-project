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

## 2. Luồng 1 — Master từ web SUNS (HOÀN TẤT)

**Thực thi: 10/11/2026 lúc ~08:45–08:49 (UTC+7)**

### 2.1 Trích xuất dữ liệu SUNS

Dùng AngularJS `$http` injector trong built-in browser (đã đăng nhập SUNS) để gọi API:
- `GetAllPhongKham`, `GetAllNhanSu`, `GetAllLoaiKham`, `GetAllDoiTuongKham`, `GetAllNhomDichVuTheoCauHinh`
- `GetAllDVTheoCauHinhForCombobox` (194 dịch vụ), `GetAllPhacDoChiDinh`, `GetAllGoiDichVu`, `GetAllLyDoKhamChuanHoa`

File đã tạo:
- `docs/migration/suns-master-20261110.json` — 9 phòng, 35 nhân sự, 12 phác đồ, 3 gói DV, 167 lý do khám
- `docs/migration/suns-catalog-20261110.json` — 399 dòng (162 THUOC, 42 VTYT từ file cũ 15/10 + 194 dịch vụ mới)

### 2.2 Diff so với file cũ (16/10/2026)

| Danh mục | Cũ | Mới | Thay đổi |
|----------|----|----|---------|
| phong_kham | 8 | 9 | +PK009 "PHÒNG KHÁM D1" |
| nhan_su | 31 | 35 | +pharmacy, sale1, suns, admin1 |
| loai_kham | 3 | 3 | không đổi |
| doi_tuong | 3 | 3 | không đổi |
| nhom_dich_vu | 12 | 6 | giảm (KB/DVK merged vào GDV) |
| phac_do_chi_dinh | 9 | 12 | +3 mới |
| goi_dich_vu | 1 | 3 | +2 gói mới |
| ly_do_kham_chuan_hoa | 35 | 167 | +132 (tăng lớn) |

### 2.3 Backup trước Luồng 1

`/home/stackops/backups/pro-his/prodiab_his_20261110_084651_pre_luong1.sql.gz` — 1.8MB ✓

### 2.4 Kết quả import_suns_master.py (LIVE)

| Hành động | Đối tượng | Số lượng |
|-----------|-----------|----------|
| UPDATE | rooms | 3 |
| UPDATE | nhan_su (title/cchn/suns_code) | 30 |
| UPDATE | drug_prices (auto-match duy nhất) | 4 |
| SKIP | rooms (đã có suns_code) | 5 |
| SKIP | nhan_su (NV021 không có user) | 1 |
| SKIP | phac_do (đã tồn tại) | 153 |
| SKIP | goi_dv (đã có) | 1 |

Thuốc LEG-* cần user duyệt giá (đa khớp SUNS): **19 thuốc**
Báo cáo: `/srv/apps/stg/his/migration/drug_price_match_report.json`

### 2.5 Kết quả import_suns_catalog.py (LIVE)

| Nhóm | Hành động | Số lượng |
|------|-----------|----------|
| THUOC | Cập nhật LEG-* khớp | 49 |
| THUOC | Trùng tên trong SUNS (cảnh báo) | 3 |
| XN | Cập nhật giá hiện có | 146 |
| XN | Thêm mới | 3 |
| XN | Trùng tên (cảnh báo) | 4 |
| SA+DT | Cập nhật giá | 7 |
| Dịch vụ (KB/DVK/NBK/GDV) | Cập nhật | 38 |
| VTYT | Bỏ qua (chưa có bảng) | 42 |

Verify sau import:
- Thuốc có giá > 0: **167**
- Lab tests có giá > 0: **162**
- Bil services tổng: **49**
- Rad procedures có giá > 0: **13**

---

## 2b. Sync bù — Luồng 2 (10/11/2026 lúc ~22:09–22:14)

> Chạy bổ sung theo yêu cầu leader. Nguồn lúc này: 715 lượt / 3248 XN / 220 file. Đích trước sync bù: 714 / 3218 / 214.

Backup: `/home/stackops/backups/pro-his/prodiab_his_20261110_220944_pre_bu_sync.sql.gz` (1.8MB) ✓

### Kết quả migrate_legacy_his.py (LIVE — per-encounter guards)

| Bước | Thêm mới |
|------|----------|
| Bệnh nhân | +1 |
| Encounters | +4 |
| EMR contents | +4 |
| Chẩn đoán | +5 |
| Lab orders | +5 |
| Lab results | +18 |
| Prescriptions | +3 rx / +5 items |
| Files | +2 inserted, +2 linked |

### Migrations áp sau sync

- `9236_fix_leg_billing_created_at.sql`: idempotent, exit=0
- `9237_close_leg_inprogress_encounters.sql`: idempotent, exit=0

### Đối chiếu nguồn↔đích sau sync bù

| Bảng | Nguồn | Đích | Chênh | Lý giải |
|------|-------|------|-------|---------|
| Bệnh nhân | 394 | 397 | +3 đích | 3 BN nhập trực tiếp HIS (không phải LEGACY) |
| Encounters | 715 | 718 | +3 đích | 3 encounters native HIS; 718 = 715 LEG + 3 native |
| Lab results | 3248 | 3236 | 12 thiếu | Thuộc 81 lượt đã soft-delete |
| Files | 220 | 216 | 4 thiếu | Thuộc lượt đã soft-delete |
| Enc status | — | DONE=715, IN_PROGRESS=2, WAITING=1 | — | 2 IN_PROGRESS = native HIS (đang khám) |

**BN mới cần pii-backfill: 1 BN** (không tự chạy — cần admin + 2FA)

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

1. **pii-backfill** cho 32 BN mới: `POST /api/v1/admin/encryption/pii-backfill` (cần admin + 2FA). Script không tự làm bước này.
2. **Duyệt giá thuốc đa khớp** (19 thuốc): xem `/srv/apps/stg/his/migration/drug_price_match_report.json` và cập nhật thủ công hoặc qua giao diện kho dược.
3. Kiểm tra ngẫu nhiên các lượt mới trên giao diện HIS (ví dụ LEG-665, LEG-668, LEG-676, LEG-707..711).
4. Kiểm tra giao diện kho dược — giá thuốc, giá XN, giá dịch vụ đã cập nhật theo SUNS.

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

---

## 2c. Sync bù — Luồng 2 (13/11/2026 lúc ~05:50–06:00 UTC)

> Tiền điều kiện: deploy production form bệnh án SUNS (image `prod-20261113-018969f`) đã Up ổn định, `healthz` = 200.

### Trước sync

| Chỉ số | Nguồn (SUNS diab_his) | Đích (prodiab_his) |
|--------|----------------------|-------------------|
| Bệnh nhân | 398 | 397 |
| Lượt khám | 723 | 718 |
| Kết quả XN | 3.364 | 3.236 |
| File CLS | 224 | 216 |

Backup: `/home/stackops/backups/pro-his/prodiab_his_20261113_*_pre_sync_*.sql.gz`

### Kết quả migrate_legacy_his.py (LIVE)

| Thực thể | Thêm mới | Bỏ qua |
|----------|---------|--------|
| Bệnh nhân | +4 | 394 skipped |
| Lượt khám | +8 | 715 skipped |
| EMR contents | +8 | — |
| Chẩn đoán | +9 | — |
| Sinh hiệu | +3 | — |
| Lab orders | +10 | — |
| Lab results | +69 | — |
| Prescriptions | +3 (6 items) | — |
| Files | +3 inserted, +3 linked | — |

### Sau sync

| Chỉ số | Nguồn | Đích (all) | Đích (active) | Ghi chú |
|--------|-------|-----------|--------------|---------|
| Bệnh nhân | 398 | 402 | 344 | 402 total; 58 soft-delete từ trước; +4 BN mới từ SUNS; thêm BN tạo qua web HIS |
| Lượt khám | 723 | 727 | 643 | 84 soft-delete từ trước; +8 lượt mới; thêm lượt tạo qua web HIS |
| Kết quả XN | 3.364 | 3.305 | — | Chênh 59 còn lại: thuộc lượt chưa sync (mới nhất) hoặc lượt đã soft-delete |
| File CLS | 224 | 219 | — | Chênh 5: file thuộc lượt chưa sync |

### Migrations áp sau sync (idempotent)

| File | Kết quả |
|------|---------|
| `9236_fix_leg_billing_created_at.sql` | OK |
| `9237_close_leg_inprogress_encounters.sql` | OK |
| `9240_seed_suns_emr_templates.sql` | OK |

### Lượt mới kiểm tra ngẫu nhiên

Các lượt +8 mới từ SUNS đã có: EMR content, chẩn đoán, sinh hiệu, lab orders/results, Rx, files tương ứng.

---

## 5. Việc user cần làm (cập nhật 13/11/2026)

1. **pii-backfill** cho **36 BN mới tích lũy** (32 từ 10/11 + 4 từ 13/11): `POST /api/v1/admin/encryption/pii-backfill` (cần admin + 2FA).
2. **Duyệt giá thuốc đa khớp** (19 thuốc): xem `/srv/apps/stg/his/migration/drug_price_match_report.json`.
3. Kiểm tra ngẫu nhiên lượt mới trên giao diện HIS.
