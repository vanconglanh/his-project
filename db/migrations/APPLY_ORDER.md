# Apply Order — DB Migrations Pro-Diab HIS

---

## TRẠNG THÁI CHAIN (cập nhật 2026-08-31)

> **DỰNG DB SẠCH TỪ SỐ 0: THÀNH CÔNG — 211/211 migration, 0 lỗi.**
> Verify thật bằng container MySQL 8.0.36 mới hoàn toàn (fresh volume): nạp 64 file base dump
> (đã xử lý bẫy `GTID_PURGED`) + apply toàn bộ **211** file `migrations/*.sql` theo thứ tự tên
> → 0 lỗi, 183 bảng. Bằng chứng: `docs/qc/evidence-full-coverage-fixes-20260831/viec3-migration/`
> (`before/summary.log` = 30 FAIL; `leader-independent-verify.log` = **FAIL=0 / 211 file / 183 bảng**).
> => App KHÔNG cần EF `EnsureCreated()` nữa; chain tự dựng đủ schema.
>
> **Ghi chú re-verify độc lập của leader (2026-08-31):** vòng sửa đầu (nhóm a/b bên dưới) chạy
> trên scope **141** file. Khi leader chạy lại verify trên toàn bộ **211** file thật của `develop`
> phát hiện thêm **5 file lỗi** thuộc lớp 91xx (mới, ngoài scope 141) và ĐÃ SỬA:
>
> | File | Lỗi gốc | Cách sửa |
> |---|---|---|
> | `9135_add_diabetes_template_cols` | `CREATE PROCEDURE ... BEGIN...END;` thiếu `DELIMITER` → 1064 | Bọc `DELIMITER $$ ... END$$ DELIMITER ;` |
> | `9136_api_sweep_schema_fixes` | thiếu `DELIMITER` cho inline proc | Bọc `DELIMITER` |
> | `9138_cli_lab_orders_add_deleted_by` | 2 inline proc thiếu `DELIMITER` | Bọc `DELIMITER` cả 2 proc |
> | `9160_notification_channels` | inline proc `_notif_add_col` thiếu `DELIMITER` | Bọc `DELIMITER` |
> | `9171_drop_legacy_lab_rad_orders` | 3730: quên drop `fk_lab_results_order` (chỉ xử lý phía rad) → `DROP TABLE diab_his_lab_orders` bị FK chặn | Thêm block drop + re-point FK phía `diab_his_lab_results` sang `cli_lab_orders`, mirror pattern rad |
>
> **Smoke test cuối trên docker-compose THẬT (2026-09-01):** `down -v` → `up` → migrator container
> thật (`ops/scripts/apply-migrations.sh`) chạy sạch 211 file (0 lỗi, 183 bảng) → rebuild + boot app.
> Login thật OK, `GET /api/fhir/r4/metadata` (no token) = 200 (BUG-001), sweep endpoint chính 0 lỗi 500.
> **Phát hiện thêm 1 drift** (chỉ lộ khi build DB sạch từ migration): `diab_his_pha_prescription_items`
> thiếu 6 cột (do `0035` tạo bảng trước → `CREATE TABLE IF NOT EXISTS` ở `9005` no-op) →
> `GET /prescriptions` 500 "Unknown column 'i.line_total'". **Fix:** thêm `9192_fix_prescription_items_missing_cols.sql`
> (`add_col_if_missing`, idempotent). Fresh build **212/212 file, 0 lỗi**, prescriptions → 200.
> Evidence: `docs/qc/evidence-full-coverage-fixes-20260831/viec3-migration/smoke-test-real-compose-20260901.md`.
>
> **Bổ sung 2026-09-01:** `9195_bank_reconciliation.sql` (F-02 đối soát sao kê NH) — 2 bảng
> `diab_his_bil_bank_statements` + `diab_his_bil_bank_statement_lines`, `CREATE TABLE IF NOT EXISTS`
> (idempotent). Đã apply thủ công vào DB dev đang chạy + verify apply 2 lần liên tiếp 0 lỗi.
>
> ⚠️ **Caveat idempotency (chưa xử lý — ngoài phạm vi "dựng sạch từ 0"):** RE-APPLY toàn bộ chuỗi
> lên một DB ĐÃ migrate xong thì một số migration lớp 00xx lỗi `Table 'pat_pii_data' doesn't exist`
> (bảng legacy đã bị `9000_drop_legacy` xoá ở lượt đầu). Migrator thiết kế chạy **1 lần trên DB sạch**
> (đúng use-case go-live) nên không chặn mục tiêu; muốn re-run an toàn cần guard tồn tại bảng ở nhóm 00xx.

### Bối cảnh nợ kỹ thuật (4 nhóm nguyên nhân gốc)
Chain có 2 thế hệ: **lớp 00xx** (pre-Clean-Slate, thao tác trên bảng short-name của base dump)
và **lớp 90xx** (canonical). `9000_drop_legacy` XÓA mọi bảng không có prefix `diab_his_`
(trừ `hangfire_*`), rồi `9001-9006` tái tạo schema canonical. Vì vậy phần lớn thao tác 00xx
trên bảng short-name bị hủy ở 9000 — chỉ cần KHÔNG lỗi. 30 file lỗi thuộc 4 nhóm:
1. Cột UPPERCASE base dump vs lowercase migration (vd `RESOURCE_TYPE`/`VISIT_ID` vs `resource`/`encounter_id`).
2. `9000_drop_legacy` xóa bảng còn được lớp 00xx tham chiếu; seed 00xx chạy trước khi bảng canonical tồn tại.
3. VIEW trùng tên BASE TABLE (`CREATE OR REPLACE VIEW` trên tên đã là bảng thật → lỗi 1347).
4. Cú pháp `ADD COLUMN/INDEX IF NOT EXISTS`, `CREATE [UNIQUE] INDEX IF NOT EXISTS`,
   `DROP INDEX IF EXISTS` trong ALTER, và stored proc thiếu `DELIMITER` — không hợp lệ trên MySQL 8.

### Nhóm (a) — đã SỬA (an toàn, ít rủi ro)
**Helper mới trong `0000_helpers.sql`:** `add_unique_index_if_missing`, `create_alias_view_if_no_table`.

| File | Lỗi gốc | Cách sửa |
|---|---|---|
| `0005_vital_signs_multi_record` | index `encounter_id` không tồn tại (base dùng `VISIT_ID`) | Đổi index sang `VISIT_ID` |
| `0018_seed_master_data` | 1136 column-count (hàng DIEUDUONG thiếu 1 giá trị) | Bổ sung `CAN_IMPERSONATE=0`. **Cascade:** tạo được `dict_drug_units`/`dict_icd10` → sửa luôn 9065/9067 |
| `0028_seed_icd10` | (regression sau khi sửa 0018) thiếu cột `is_billable` | `add_col_if_missing(is_billable)` trước INSERT |
| `0029_create_diabetes_history` | cột `default_values` không tồn tại (bảng tạo bởi 0015 khác schema) | `add_col_if_missing` cho default_values/checklist/is_system |
| `0032_lab_rad_results` | TEXT không được default literal | `DEFAULT ('')` (biểu thức) |
| `0035_create_prescription_extensions` | `CREATE INDEX IF NOT EXISTS` | `add_index_if_missing`; thêm `note` (khớp schema 9005) |
| `0036_drug_master_extensions` | `CREATE UNIQUE INDEX IF NOT EXISTS` | `add_unique_index_if_missing` + `add_index_if_missing` |
| `0045_bhyt_export_extensions` | `ADD COLUMN IF NOT EXISTS` | `add_col_if_missing` + `add_index_if_missing` (bỏ AFTER) |
| `0048_create_appointments_extensions` | 1060 duplicate `source_partner_id` | `add_col_if_missing` + `add_index_if_missing` |
| `0056_audit_log_extensions` | `ADD COLUMN/INDEX IF NOT EXISTS` | helper |
| `0059_fhir_extensions` | `ADD COLUMN/INDEX IF NOT EXISTS` gộp | tách thành helper calls |
| `0062_fix_queue_tickets_patient_id_type` | proc thiếu `DELIMITER` + `DROP INDEX IF EXISTS` trong ALTER | thêm `DELIMITER`; proc drop-if-exists + `add_index_if_missing` |
| `9011_create_missing_tables` | 1347 `CREATE OR REPLACE VIEW` trên tên đã là bảng | `create_alias_view_if_no_table` (guard) |
| `9014_fix_dtqg_apipartners_schema` | inline proc thiếu `DELIMITER` | dùng `add_col_if_missing` |
| `9020_seed_rich_demo` | `user_id` chưa có (thêm ở 9030); `appointment_date/time` không tồn tại | `add_col_if_missing(user_id)`; đổi sang `appointment_at` (gộp ngày+giờ) |

### Nhóm (a-superseded) — VÔ HIỆU HÓA có chủ đích (no-op, đã VERIFY thay thế đầy đủ)
Các file seed thế hệ cũ, target sai bảng/cột và ĐÃ được lớp 90xx seed đầy đủ vào bảng canonical
`diab_his_sec_permissions`. Verify trên DB sạch: **180 permissions + 296 role-permission mappings**,
bao gồm mọi mã quyền các file này định seed (đã kiểm `billing.print`, `cashier.print_receipt`,
`dtqg.submit`, `patient.read`, `prescription.create`, ...). Nội dung cũ được thay bằng `SELECT 'no-op'`.

- Permission seeds: `0021`, `0024`, `0030`, `0034`, `0039`, `0044`, `0047`, `0052`, `0054`, `0057`, `0060`, `0066`
  (nguồn thay thế: `9066_seed_all_gated_permissions`, `9054/9063/9064_seed_*_permissions`).
- `0058_perf_indexes`: index trên bảng short-name legacy (cột không tồn tại) → thay bởi `9016`/`9021` trên bảng canonical.
- `0063_seed_pharmacy_stock`: demo tồn kho vào bảng short-name (bị 9000 xóa) → demo đã seed canonical ở `9020_seed_rich_demo`.

### Nhóm (b) — CÒN LẠI, KHÔNG sửa liều (không phải lỗi chain; là khoảng trống chức năng)
Chain chạy 0 lỗi. Không còn file nào lỗi. Duy nhất 1 điểm cần lưu ý về CHỨC NĂNG (không gây lỗi apply):

- **`fhir_id` trên bảng canonical:** `0059_fhir_extensions` chỉ thêm `fhir_id` cho các bảng short-name
  (`pat_patients`, `cli_visits`, `cli_lab_results`, `pha_prescriptions`) — vốn bị `9000_drop_legacy` xóa,
  nên các bảng canonical `diab_his_*` tương ứng KHÔNG có `fhir_id`. Migration vẫn hợp lệ (0 lỗi).
  **Chưa sửa vì:** cần xác định chắc bảng/khóa canonical cho từng resource FHIR và có thể cần thêm cột
  vào bảng production — thuộc phạm vi thiết kế FHIR mapper, rủi ro nếu đoán. Đề xuất: tạo file `90xx_fhir_ids`
  chạy SAU `9002/9003/9004/9005` để thêm `fhir_id` vào bảng canonical khi triển khai FHIR R4.

---

## Migration SSO (9221) - 2026-10-17

- `9221_create_sec_user_external_logins.sql`: bảng `diab_his_sec_user_external_logins` + cột `sso_sid`, `sso_sub` (NULL) + index trên `diab_his_sec_sessions`. Áp SAU `0000_helpers.sql` và `9220`. Idempotent; chỉ thêm, không xóa/đổi dữ liệu session. Deploy backend với `Sso__Enabled=false` trước, bật sau khi test giữ phiên (GS1-GS7). Không rollback migration (xem mục 12.5 thiết kế SSO).

---

## Migration fix thông báo (9222) - 2026-10-20

- `9222_fix_nti_notifications_id_charid.sql`: sửa shape legacy của `diab_his_nti_notifications` (`id INT`→`CHAR(36)`, bỏ AUTO_INCREMENT; `recipient_user_id` NOT NULL→NULL; `type` VARCHAR(100); `title` VARCHAR(300)). Gốc lỗi: migration 9030 bị skip (guard `has_user_id` sai sau khi 9072 thêm cột `user_id`) nên `id` vẫn INT → code INSERT GUID 36 ký tự báo "Data truncated for column 'id'" → job nhắc bệnh nhân (recall/med/queue) FAILED. Idempotent (kiểm `information_schema` trước mỗi ALTER). Prod bảng rỗng; staging ~5 row legacy giữ nguyên (id INT → chuỗi). Backup DB trước khi áp.

---

## Prerequisites

- MySQL 8.0+ với charset mặc định `utf8mb4`, collation `utf8mb4_0900_ai_ci`
- Database `diab_his` đã tồn tại và dump production đã được import
- User có quyền: `CREATE`, `ALTER`, `INSERT`, `SELECT` trên database

Kiểm tra version:
```sql
SELECT VERSION();
SHOW VARIABLES LIKE 'character_set_database';
SHOW VARIABLES LIKE 'collation_database';
```

---

## Apply tất cả migrations theo thứ tự

```bash
# Chạy từ root của project
for f in db/migrations/*.sql; do
  echo "Applying: $f"
  mysql -u root -p diab_his < "$f" || { echo "FAILED: $f"; break; }
  echo "OK: $f"
done
```

Windows PowerShell:
```powershell
Get-ChildItem "db\migrations\*.sql" | Sort-Object Name | ForEach-Object {
    Write-Host "Applying: $($_.Name)"
    mysql -u root -p diab_his < $_.FullName
    if ($LASTEXITCODE -ne 0) {
        Write-Error "FAILED: $($_.Name)"
        break
    }
    Write-Host "OK: $($_.Name)"
}
```

---

## Apply từng file riêng lẻ

```bash
mysql -u root -p diab_his < db/migrations/0000_helpers.sql
mysql -u root -p diab_his < db/migrations/0001_create_tenants.sql
mysql -u root -p diab_his < db/migrations/0002_add_tenant_id_columns.sql
mysql -u root -p diab_his < db/migrations/0003_add_audit_columns.sql
mysql -u root -p diab_his < db/migrations/0004_add_patient_extensions.sql
mysql -u root -p diab_his < db/migrations/0005_vital_signs_multi_record.sql
mysql -u root -p diab_his < db/migrations/0006_create_cls_uploads.sql
mysql -u root -p diab_his < db/migrations/0007_create_external_lab_integration.sql
mysql -u root -p diab_his < db/migrations/0008_create_api_partners.sql
mysql -u root -p diab_his < db/migrations/0009_create_push_notifications.sql
mysql -u root -p diab_his < db/migrations/0010_seed_nurse_role.sql
mysql -u root -p diab_his < db/migrations/0011_create_dtqg.sql
mysql -u root -p diab_his < db/migrations/0012_create_bhyt_export.sql
mysql -u root -p diab_his < db/migrations/0013_pharmacy_lot_expiry.sql
mysql -u root -p diab_his < db/migrations/0014_payment_qr_card.sql
mysql -u root -p diab_his < db/migrations/0015_emr_diabetes_template.sql
mysql -u root -p diab_his < db/migrations/0016_create_appointments.sql
mysql -u root -p diab_his < db/migrations/0017_create_patient_portal.sql
mysql -u root -p diab_his < db/migrations/0018_seed_master_data.sql
mysql -u root -p diab_his < db/migrations/0019_create_indexes.sql
```

**Quan trọng:** Luôn apply `0000_helpers.sql` trước tiên — các file tiếp theo phụ thuộc vào stored proc `add_col_if_missing` và `add_index_if_missing`.

---

## Smoke Tests

### 1. Kiểm tra bảng mới đã được tạo
```sql
SHOW TABLES LIKE 'diab_his_%';
```

Kết quả mong đợi (14 bảng mới):
```
diab_his_sys_tenants
diab_his_fil_cls_uploads
diab_his_int_lab_partners
diab_his_int_lab_orders_outbound
diab_his_int_lab_results_inbound
diab_his_api_partners
diab_his_api_partner_scopes
diab_his_api_request_logs
diab_his_nti_notifications
diab_his_nti_user_preferences
diab_his_nti_web_push_subscriptions
diab_his_int_dtqg_credentials
diab_his_int_dtqg_submissions
diab_his_int_bhyt_exports
diab_his_int_bhyt_export_items
diab_his_pha_stock_movements
diab_his_bil_qr_codes
diab_his_cli_diabetes_assessments
diab_his_cli_diabetes_templates
diab_his_sch_appointments
diab_his_pat_portal_accounts
diab_his_pat_portal_tokens
diab_his_dict_drug_units
diab_his_dict_icd10
diab_his_dict_doc_types
```

### 2. Kiểm tra cột tenant_id đã được thêm
```sql
SELECT TABLE_NAME, COLUMN_NAME
FROM information_schema.COLUMNS
WHERE TABLE_SCHEMA = 'diab_his'
  AND COLUMN_NAME  = 'tenant_id'
ORDER BY TABLE_NAME;
```

### 3. Kiểm tra stored procedures
```sql
SHOW PROCEDURE STATUS WHERE Db = 'diab_his';
-- Mong đợi: add_col_if_missing, add_index_if_missing
```

### 4. Kiểm tra seed data
```sql
-- Roles
SELECT CODE, NAME FROM sec_roles WHERE CODE IN ('ADMIN','BACSI','LETAN','DUOCSI','KETOAN','KYTHUATVIEN','DIEUDUONG');

-- ICD-10 ĐTĐ
SELECT code, name_vi FROM diab_his_dict_icd10 WHERE code LIKE 'E1%' ORDER BY code;

-- Đơn vị thuốc
SELECT code, name FROM diab_his_dict_drug_units ORDER BY code;
```

### 5. Kiểm tra cột audit đã được thêm
```sql
SELECT TABLE_NAME, COLUMN_NAME
FROM information_schema.COLUMNS
WHERE TABLE_SCHEMA = 'diab_his'
  AND COLUMN_NAME IN ('deleted_at', 'updated_by')
ORDER BY TABLE_NAME, COLUMN_NAME;
```

---

## Rollback

Không có auto-rollback. Để rollback thủ công:

```sql
-- Xóa bảng mới (nếu cần rollback 0001-0019)
DROP TABLE IF EXISTS diab_his_sys_tenants;
DROP TABLE IF EXISTS diab_his_fil_cls_uploads;
DROP TABLE IF EXISTS diab_his_int_lab_partners;
DROP TABLE IF EXISTS diab_his_int_lab_orders_outbound;
DROP TABLE IF EXISTS diab_his_int_lab_results_inbound;
DROP TABLE IF EXISTS diab_his_api_partners;
DROP TABLE IF EXISTS diab_his_api_partner_scopes;
DROP TABLE IF EXISTS diab_his_api_request_logs;
DROP TABLE IF EXISTS diab_his_nti_notifications;
DROP TABLE IF EXISTS diab_his_nti_user_preferences;
DROP TABLE IF EXISTS diab_his_nti_web_push_subscriptions;
DROP TABLE IF EXISTS diab_his_int_dtqg_credentials;
DROP TABLE IF EXISTS diab_his_int_dtqg_submissions;
DROP TABLE IF EXISTS diab_his_int_bhyt_exports;
DROP TABLE IF EXISTS diab_his_int_bhyt_export_items;
DROP TABLE IF EXISTS diab_his_pha_stock_movements;
DROP TABLE IF EXISTS diab_his_bil_qr_codes;
DROP TABLE IF EXISTS diab_his_cli_diabetes_assessments;
DROP TABLE IF EXISTS diab_his_cli_diabetes_templates;
DROP TABLE IF EXISTS diab_his_sch_appointments;
DROP TABLE IF EXISTS diab_his_pat_portal_accounts;
DROP TABLE IF EXISTS diab_his_pat_portal_tokens;
DROP TABLE IF EXISTS diab_his_dict_drug_units;
DROP TABLE IF EXISTS diab_his_dict_icd10;
DROP TABLE IF EXISTS diab_his_dict_doc_types;

-- Xóa stored procedures
DROP PROCEDURE IF EXISTS add_col_if_missing;
DROP PROCEDURE IF EXISTS add_index_if_missing;
```

Các cột đã ADD vào bảng cũ (tenant_id, updated_by, deleted_at, v.v.) cần DROP thủ công theo từng bảng nếu muốn rollback hoàn toàn.

## Migration Lễ tân (9223, 9224) - 2026-10-21

- `9223_bm91_add_customer_source.sql`: thêm `customer_source VARCHAR(20)`, `customer_source_detail VARCHAR(255)` (NULL) vào `pat_patients` (BM-91 nguồn khách). Idempotent.
- `9224_bm94_seed_exam_services.sql`: thêm `pat_patients.exam_service_id CHAR(36) NULL` + seed dịch vụ `KBTH` (Khám thường 350.000đ), `KBCG` (Khám chuyên gia 700.000đ) category EXAM cho mọi tenant (không đụng KB001-003). Idempotent. Áp SAU 9223.

## Migration Voucher (9225, 9226) - 2026-10-21

- `9225_bm95_voucher.sql`: tạo `diab_his_bil_vouchers` (UNIQUE tenant_id+code) và `diab_his_bil_voucher_usages` (BM-95). Idempotent.
- `9226_bm95_voucher_permissions.sql`: seed quyền `voucher.read/write/delete`, gán admin (cả 3) và Kế toán (`voucher.read`). Áp SAU 9225.

## Migration BM-101 (9229, 9230) - 2026-10-21

- `9229_bm101_add_waist_to_vital_signs.sql`: thêm `diab_his_enc_vital_signs.waist_cm DECIMAL(5,1) NULL` (vòng eo). Idempotent.
- `9230_bm101_grant_vital_sign_write_letan.sql`: cấp quyền `vital_sign.write` cho role `le_tan` (INSERT IGNORE). Idempotent.

## Migration BM-101 regression (9231) - 2026-10-22

- `9231_bm101_grant_vital_sign_read_letan.sql`: cấp quyền `vital_sign.read` cho role `le_tan` (INSERT IGNORE) để màn tiếp đón xem được "Lịch sử đo" (endpoint history yêu cầu vital_sign.read, trước đó staging le_tan thiếu -> 403). Idempotent. Lễ tân cần đăng nhập lại.

## Migration BM-101 WI-7 (9232) - 2026-10-22

- `9232_bm101_grant_clinical_write_letan_inbody.sql`: cấp `patient.clinical.write` cho `le_tan` để upload Inbody ở tiếp đón (smart-upload + confirm inbody yêu cầu quyền này; file.upload BM-105 không đủ). LƯU Ý: quyền này cũng gate thêm/xoá dị ứng bệnh nhân — cần BA/security review. Idempotent, le_tan đăng nhập lại.

## Migration BM-110 (9233) - 2026-10-22

- `9233_bm110_grn_po_nullable.sql`: `diab_his_pha_grn.purchase_order_id` cho phép NULL để tạo phiếu nhập kho không cần đơn đặt hàng (endpoint `POST /api/v1/pharmacy/grn`). Idempotent.

## Migration nhóm mã có dấu (9234) - 2026-11-10

- `9234_code_master_names_vi.sql`: đổi tên 27 nhóm mã (Quản trị > Danh mục mã) sang tiếng Việt có dấu; `DRUG_FORM.SYRUP` "Syrup" -> "Siro". Chỉ UPDATE khi tên còn là giá trị seed gốc. Idempotent.

## Migration seed text co dau (9235) - 2026-11-10

- `9235_seed_text_vi_dau.sql`: viet hoa CO DAU cho chuoi seed hien thi UI: `diab_his_sec_permissions.description` (78 quyen), `diab_his_sec_roles.description` (le_tan), `diab_his_sys_settings.description` (4), `diab_his_sys_feature_flags.description` (6). Chi UPDATE khi gia tri con la seed goc khong dau. KHONG dung du lieu benh nhan/luot kham. Idempotent. Da ap staging 2026-11-10 (78->0).

## Migration sua moc thoi gian hoa don LEG (9236) - 2026-11-10

- `9236_fix_leg_billing_created_at.sql`: dat `created_at = finalized_at` cho hoa don legacy (`bill_no LIKE 'LEG%'`) import tu SUNS co lech ngay — truoc day `created_at` = thoi diem sync nen gom doanh thu lich su vao "hom nay" tren dashboard. Backup sang `diab_his_bil_billing_leg_createdat_bak_9236` truoc khi update. Idempotent. CHI dung hoa don LEG.

## Migration dong luot LEG ket IN_PROGRESS (9237) - 2026-11-10

- `9237_close_leg_inprogress_encounters.sql`: 59 luot LEG (`encounter_no LIKE 'LEG-%'`) con ket `IN_PROGRESS` -> `DONE` + `finished_at`=ngay kham; backup `diab_his_enc_encounters_leg_status_bak_9237`. CHI luot LEG, khong dung native. Idempotent. Billing LEG deu PAID (khong ket). Da ap staging (0 LEG, no-op) + production (59 dong) 2026-11-10.

## Migration quyền tài chính dashboard (9239) - 2026-11-13

- `9239_dashboard_finance_permission.sql`: tạo quyền `dashboard.finance` (không cấp cho role nào → chỉ admin thấy doanh thu trên màn Tổng quan). Idempotent.

## Mau benh an SUNS (9240) - 2026-11-13

- `9240_seed_suns_emr_templates.sql`: mang FORM NHAP BENH AN tu SUNS sang HIS qua co che structured_json co san. Seed 2 mau he thong (tenant_id=NULL -> moi tenant):
  - `aaaaaaaa-0003...` "Benh an Beo phi - Chuyen hoa (SUNS)" [ENDOCRINOLOGY, is_default=1] - 34 truong, 13 nhom (nguon MauBenhAnBeoPhi.html).
  - `aaaaaaaa-0004...` "Benh an ngoai tru (TT32)" [GENERAL, is_default=0] - 15 truong, 5 nhom (nguon TT32_BenhAnNgoaiTru.html).
  Chi them row vao diab_his_cli_emr_templates, KHONG sua code BE/FE (FE DynamicFormRenderer tu render). Phu thuoc 9181 (cot structured_json/is_default). Idempotent INSERT IGNORE theo id co dinh.

## Migration gỡ quyền báo cáo của bác sĩ (9241) - 2026-11-13

- `9241_revoke_report_from_bac_si.sql`: gỡ `report.read`, `report.build`, `report.date_range.extended` khỏi role `bac_si` (bác sĩ không xem báo cáo tài chính / tự tạo báo cáo). Cập nhật mô tả `dashboard.finance`. Idempotent. Bác sĩ đăng nhập lại để JWT cập nhật.

## Migration tạm ẩn dashboard với bác sĩ (9242) - 2026-11-13

- `9242_revoke_dashboard_from_bac_si.sql`: TẠM THỜI gỡ `dashboard.read` khỏi role `bac_si`. Cấp lại qua Quản trị > Phân quyền. Idempotent.

## Chinh group mau Beo phi SUNS (9243) - 2026-11-13

- `9243_emr_suns_beophi_regroup.sql`: gom mau "Benh an Beo phi - Chuyen hoa (SUNS)" (9240) tu 13 -> 8 group (gop 5 nhom benh ly vao 1 card "Tien su benh ly"), bo nhan trung tieu de, de layout card/accordion dep hon. UPDATE structured_json, KHONG doi key field. (Doi so tu 9241 -> 9243 de tranh trung voi migration phan quyen 9241/9242 cua coordinator.) Idempotent.

## Fix leech mui gio UTC+7 cho ban ghi LEG (9244) - 2026-11-13

- `9244_fix_leg_timezone_utc.sql`: sua lech mui gio UTC+7 cho tat ca ban ghi LEG (lay tu SUNS VN gio ghi nguyen vao DB UTC).
  - `diab_his_enc_encounters.started_at` + `finished_at`: tru 7 gio (ADMISSION_DATE/DISCHARGE_DATE la gio VN).
  - `diab_his_bil_billing.finalized_at` + `created_at`: tru 7 gio (copy tu ADMISSION_DATE gio VN qua 9236).
  - `diab_his_pha_prescriptions.created_at`: tru 7 gio (PRESCRIPTION_DATE gio VN tu cli_medications SUNS).
  - Idempotent qua bang log `diab_his_leg_tz_fix_log` (PRIMARY KEY fix_key). Cac cot lab_results/vital_signs/files KHONG sua (da la UTC trong SUNS).
  - Ket qua ap: enc=6 finished_at rows, billing=690, prescriptions=200.

## Fix doctor_id cho 31 luot LEG tu EMR JSON (9246) - 2026-11-13

- `9246_fix_doctor_emr_json_20261113.sql`: gan doctor_id cho 31 luot LEG con NULL bang cach doc truong `structured_values_json.ToaThuoc[0].BacSiChiDinh` tu `diab_his_enc_emr_contents`.
  - Nguon: HIS EMR (duoc migrate tu SUNS STRUCTURED_DATA.ToaThuoc[0].BacSiChiDinh).
  - Pham vi: LEG-655, 656, 657, 658, 661, 665, 666, 667, 671, 672, 676, 682, 683, 684, 686, 688, 693, 696, 697, 699, 702, 705, 707, 708, 710, 712, 713, 714, 716, 718, 723 (31 luot).
  - Mapping: BUI THI HUYNH ANH->anh.bui@diab.vn, Truong Lan Dai->dai.truong@diab.com.vn, Nguyen Kim Chi->chi.nguyen@diab.vn, Tran Vu Lan Huong->huong.tran@diab.com.vn, Dinh Nguyen Phuong Khanh->khanh.dinh@diab.vn, Ly Dai Luong->bsluong@diab.com.vn.
  - Idempotent: WHERE doctor_id IS NULL. Cap nhat ca prescriptions cung luot.
  - Ket qua ap: 31 encounters + prescription doctor_id da cap nhat. Con lai 187 luot khong co du lieu bac si trong bat ky nguon nao (SUNS DB, HIS EMR, SUNS web BC 404).

## Fix leech mui gio UTC+7 cho lich hen LEG (9245) - 2026-11-13

- `9245_fix_leg_appointments_tz_utc.sql`: sua lech mui gio UTC+7 cho `diab_his_sch_appointments.appointment_at` cac lich hen tu HenTaiKham legacy SUNS.
  - Nguyen nhan: fix_visit_completeness_20261017.py step 4 dung strptime() giu nguyen gio VN (12:00, 10:00, 09:00...) khi INSERT → HIS luu nhu UTC → frontend hien sai +7h (12:00 VN → hien 19:00 VN).
  - Fix: tru 7 gio cho tat ca WHERE note LIKE '%HenTaiKham legacy%' AND deleted_at IS NULL.
  - Ket qua ap: 91 rows updated.
  - Idempotent qua bang log `diab_his_mig_log` (fix_key='9245_appointments_tz').
  - Dong thoi sua fix_visit_completeness_20261017.py de future run da convert VN->UTC.

## Phi kham - dong hoa don phi kham (9247) - 2026-11-13

- `9247_exam_fee_billing_line.sql`: quy tac nghiep vu PHI KHAM - moi luot kham luon co 1 dong phi kham tren hoa don.
  - `diab_his_enc_encounters.exam_service_id CHAR(36) NULL`: snapshot dich vu kham cua LUOT (copy tu patient.exam_service_id luc check-in). Fallback tinh dong phi kham: encounter -> patient -> KBTH.
  - `diab_his_bil_billing_items.is_exam_fee TINYINT(1) NOT NULL DEFAULT 0`: danh dau dong phi kham (cam xoa, luon hien thi).
  - `diab_his_bil_billing_items.adjust_reason VARCHAR(500) NULL`: ly do thu ngan dieu chinh dong phi kham (kem audit log).
  - Idempotent (procedure check information_schema). KHONG tao dong phi kham cho luot LEG import (chi them cot).

## Grant reception.stats.read cho Dieu duong (9248) - 2026-11-20

- `9248_grant_reception_stats_dieu_duong.sql`: nurse mo trang /reception bi 403 do GET /reception/stats yeu cau quyen 'reception.stats.read' ma role dieu_duong chua co (bac si/ktv da co tu 9213). Grant them cho dieu_duong. Idempotent (IF NOT EXISTS).

## Sua chinh ta label "Dau gai den" -> "Dau gai den" (9249) - 2026-11-20

- `9249_fix_label_dau_gai_den.sql`: HIS-010 - label field dau_gai_den trong mau benh an beo phi SUNS ghi sai "Dau gai den" (con dau), sua thanh "Dau gai den" (dau hieu da gai den / acanthosis nigricans). REPLACE tren structured_json, khong doi key. Idempotent (LIKE guard). Chay sau 9240, 9243.

## Seed phong kham D1 (9250) - 2026-11-20

- `9250_seed_room_d1.sql`: HIS-001 - bo sung phong 'D1' (EXAM) vao diab_his_sys_rooms cho moi tenant dang co phong nhung chua co D1; branch_id copy tu phong hien co cua tenant. Idempotent (NOT EXISTS + UNIQUE uq_rooms_code_tenant).

## Noi rong cot dia chi benh nhan (9251) - 2026-11-20

- `9251_widen_patient_address_codes.sql`: province/district/ward_code VARCHAR(10) -> VARCHAR(100); fix tao benh nhan bao "Loi he thong" khi go ten tinh/quet CCCD (Data too long).

## Danh muc don vi hanh chinh tinh/quan/phuong (9252, 9253) - 2026-11-20

- `9252_create_cat_administrative_units.sql`: tao 3 bang danh muc reference (KHONG tenant_id): `diab_his_cat_provinces`, `diab_his_cat_districts`, `diab_his_cat_wards`. Chuan GSO 3 cap (province_code 2 so, district_code 3 so, ward_code 5 so) khop cot address cua benh nhan. Idempotent (CREATE TABLE IF NOT EXISTS).
- `9253_seed_cat_administrative_units.sql`: seed 63 tinh / 705 quan-huyen / 10599 phuong-xa (tieng Viet co dau, nguon madnh/hanhchinhvn theo GSO). Idempotent (INSERT ... ON DUPLICATE KEY UPDATE). CHAY VOI `mysql --default-character-set=utf8mb4`. Chay sau 9252.
- Muc dich: thay 3 o nhap tay "Ma tinh/quan/phuong" bang combobox cascading chon tu danh muc (luu MA, hien TEN); backend validate do dai + ma ton tai trong danh muc -> tra 400 thay vi 500.

## Giam gia theo dong / nhom danh muc tren hoa don (9254) - 2026-11-21

- `9254_billing_item_discount_amount.sql`: them cot `discount_amount` DECIMAL(18,2) DEFAULT 0 vao `diab_his_bil_billing_items` (giam theo so tien tren dong; giam % van dung `discount_percent`, ly do dung `adjust_reason`). Idempotent (procedure kiem tra information_schema). PHAI chay TRUOC khi deploy backend co map cot nay.
- `9255_billing_discount_permission.sql`: quyen moi `billing.discount` (giam gia / mien phi theo dong + nhom tren hoa don), gan admin, ke_toan (thu ngan), DIAB_CO va role thu_ngan/cashier neu co; KHONG gan le_tan. Idempotent. Chay sau 9254, truoc khi deploy backend enforce quyen nay.

## Vai tro Thu ngan rieng (9256) - 2026-11-21

- `9256_seed_role_thu_ngan.sql`: tao role he thong `thu_ngan` (Thu ngân, id ...0009) va gan quyen thu ngan (hoa don xem/lap/chot/in/giam-mien, thu tien, QR, phieu thu, mo/dong ca, cong no, HDDT xem/xuat, thu dot CLS/goi, xem toi thieu). KHONG billing.update/void/apply_bhyt, refund, report.*, dashboard.*. Ke toan giu nguyen. Idempotent. Chay sau 9255. Tai khoan test: `db/seeds/diab_test_tenant.sql` (thungan.test@diabtest.local).

## Ban in Benh an ngoai tru BV-01 dot 1 (9257) - 2026-11-23

- `9257_branch_logo_url.sql`: them cot `logo_url VARCHAR(500) NULL` cho `diab_his_sys_branches` (header ban in lay logo theo chi nhanh, trong thi dung logo tenant). Idempotent. Chay truoc khi deploy backend (EF map cot nay).

## BV-01 tron goi (9258) - 2026-11-24

- `9258_bv01_year_only_dob_customer_source.sql`: them `diab_his_pat_patients.dob_year_only` (chi biet nam sinh) va danh muc `CUSTOMER_SOURCE` (extra.referral_group Y_TE/TU_DEN). Chi them, idempotent. Chay TRUOC khi deploy backend (EF map cot moi).

## Mau Benh an ngoai tru mac dinh (9259) - 2026-11-24

- `9259_tt32_outpatient_default.sql`: mau TT32 du o ban in BV-01, la mau mac dinh; bo co mac dinh cua mau Beo phi. Khong sua benh an. Idempotent.

## Nhan "Da xu tri" (9260) - 2026-11-25

- `9260_tt32_label_da_xu_tri.sql`: doi nhan muc 5 cua mau TT32. Khong sua benh an. Idempotent.

## Man Benh an theo Figma (9261) - 2026-11-25

- `9261_emr_quick_hints.sql`: Chan doan ban dau cua mau TT32 khong con bat buoc; danh muc Goi y nhanh (nhom HINT_*). Khong sua benh an. Idempotent.

## Module Kho theo Figma, dot 1 (9267-9268) - 2026-11-27

- `9267_kho_item_master.sql`: Danh muc hang hoa (loai hang, quy cach + he so, 2 gia ban, ton toi thieu, Tinh kho/Dich vu, thong tin TPCN), bo dem ma TH/TP/VT, danh muc DRUG_UNIT/PACK_UNIT, cot kho tong + bang gan nhan su kho, quyen `warehouse.config`. Idempotent.
- `9268_kho_item_code_renumber.sql`: 3 ma Asta sang TPCN; doi toan bo ma hang cu sang TH/TP/VT + so (ma cu luu `legacy_code`, XML BHYT van xuat ma cu). Idempotent. Backup bang diab_his_pha_drugs truoc khi chay.

## Module Kho theo Figma, dot 2A (9270-9271) - 2026-12-03

- `9270_kho_stock_warehouse_scope.sql`: them `diab_his_pha_stock.warehouse_id` + index, backfill tu bien dong som nhat cua lo / kho chi nhanh / kho tong. Dung cho Ton kho theo kho, Bao cao kho, Tong quan kho. Idempotent.
- `9271_kho_view_all_permission.sql`: quyen `warehouse.view_all` (xem moi kho) cho admin, ke_toan, quan_ly_kho. Idempotent.

## Module Kho theo Figma, dot 3: duyet + PO + GRN (9275-9277) - 2026-12-03

- `9275_kho_approval_engine.sql`: bang engine duyet chung `diab_his_pha_approval_requests` + nhat ky `diab_his_pha_approval_logs`, bo dem so phieu `diab_his_pha_doc_counters`, cot `diab_his_pha_stock.warehouse_id` (ton theo kho + lo; dong cu NULL = kho cua chi nhanh). Chi them, idempotent.
- `9276_kho_po_grn.sql`: PO status ENUM -> VARCHAR (them PENDING), cot hop dong/nguoi lap/duyet/da gui NCC, dong PO luu quy cach (+ drug_id INT -> CHAR(36) neu con INT); GRN them so phieu, trang thai (GRN cu = APPROVED), kho, hoa don, ly do ngoai PO, nguoi lap/duyet, da in; bang dong `diab_his_pha_grn_items`. Idempotent. Chay TRUOC khi deploy backend dot 3 (tu ban nay tao GRN chi luu Du thao, ton tang khi duyet).
- `9277_kho_approval_permissions.sql`: quyen `warehouse.approve` (admin, ke_toan), `warehouse.approve_override` (admin), dam bao `warehouse.read/write` (admin, duoc_si; ke_toan read). Idempotent. Chay sau 9276.

## Module Kho theo Figma, dot 4: chuyen kho + yeu cau xin hang (9278) - 2026-12-03

- `9278_kho_transfer_request.sql`: phieu chuyen kho them kho di/kho den (`from_warehouse_id`, `to_warehouse_id`), yeu cau goc, ghi chu nhan, ly do lech tung dong; `from_branch_id/to_branch_id` cho phep NULL (kho tong). Bang `diab_his_pha_stock_requests` + `_items`. Quyen `stock_request.read/create/process` (admin full; duoc_si read/create), ke_toan them `stock_transfer.read/approve`. Idempotent. Chay sau 9277, truoc khi deploy backend dot 4.

## Module Kho theo Figma, dot 5: kiem ke + dieu chinh ton (9279) - 2026-12-03

- `9279_kho_stocktake_adjustment.sql`: phien kiem ke them kho (`warehouse_id`), so phieu dieu chinh, nguoi lap/gui duyet/duyet, ly do tu choi; status VARCHAR(20) (DRAFT/PENDING_APPROVAL/APPROVED/CANCELLED, phien cu COMPLETED giu nguyen); dong kiem ke: `counted_qty` cho phep NULL, them ly do lech, HSD, gia von. Quyen `stocktake.read/write` (admin, duoc_si; ke_toan read). Duyet bang `warehouse.approve`. Idempotent. Chay sau 9278.

## Module Kho theo Figma, dot 6 - Ke don / Hoa don / Phat thuoc (9285) - 2026-12-03

- `9285_kho_dispense_invoice_charge.sql`: `dispense_items.stock_id` (hoan tra cong dung lo), `prescription_items.charge_status/no_charge_reason/no_charge_by/no_charge_at` (Khong thu theo dong/nhom), `prescriptions.rx_kind` (THUOC/TPCN). Khong sua du lieu cu. Idempotent.

## Thu ngan dot E - hoa don gop 4 nhom + ban le tru kho (9295) - 2026-12-03

- `9295_retail_stock_moves.sql`: bang `diab_his_bil_retail_stock_moves` ghi lo da tru cho hoa don ban le (K-407) de cong lai dung lo khi huy/hoan va chong tru hai lan. Chi them bang, idempotent. Chay sau 9285, truoc khi deploy backend dot E.

## Phan cap He thong -> Phap nhan -> Chi nhanh -> Kho (9300-9302) - 2026-12-04

- `9300_legal_entities.sql`: dung lai `diab_his_sys_clinics` lam PHAP NHAN: them `legal_name`, `tax_code`, `is_primary`, `invoice_email`; moi tenant chua co phap nhan -> tao phap nhan chinh `PN01` tu thong tin tenant; gan `clinic_id` = phap nhan chinh cho chi nhanh dang trong. Idempotent.
- `9301_warehouse_legal_entity.sql`: `pha_warehouses.legal_entity_id`; backfill kho chi nhanh theo phap nhan cua chi nhanh, kho tong -> phap nhan chinh. Chay sau 9300, truoc khi deploy backend (rang buoc 1 kho tong/phap nhan).
- `9302_seed_roles_quan_ly_kho_nhan_su_chi_nhanh.sql`: vai tro he thong `quan_ly_kho` (Quản lý kho) va `nhan_su_chi_nhanh` (Nhân sự chi nhánh) + gan quyen. Idempotent.

## Quan tri phan cap phap nhan / chi nhanh theo Figma (9303) - 2026-12-05

- `9303_branch_hierarchy_admin.sql`: phap nhan them `print_name`, `license_no`, `dtqg_link_code`, `default_debt_days`, `default_petty_cash`; chi nhanh them `short_name`, `invoice_prefix`, `debt_days`, `petty_cash_limit`; bang moi `diab_his_sec_user_branch_roles` (ma tran nguoi dung x chi nhanh x vai tro, backfill tu user_branches x user_roles), `diab_his_sys_admin_change_logs` (nhat ky thay doi, chi ghi them), `diab_his_sec_patient_access_logs`. Chay sau 9302, truoc khi deploy backend. Idempotent.
- `9304_fix_user_branch_roles_backfill.sql`: (review r1 M5) vai tro cap phap nhan (`admin`, `ke_toan`, `quan_ly_he_thong`) chuyen thanh 1 dong `branch_id NULL`, ngung cac dong suy dien theo chi nhanh. Khong dong cham `user_roles`. (review r1 B1) them cot `granted_at` cho job `StaffRoleEffectiveSyncJob` (cap vai tro khi toi ngay bat dau, thu hoi khi het han). Chay sau 9303, truoc khi deploy backend. Idempotent.
- `9305_user_branch_roles_opened_branch.sql`: (35_review_r1 M1) them cot `opened_branch_at` cho `diab_his_sec_user_branch_roles` — chi go `user_branches` khi chinh dong gan da mo quyen vao chi nhanh; du lieu cu de NULL (giu quyen). Chay sau 9304, truoc khi deploy backend. Idempotent.
- `9306_user_branch_roles_source.sql`: (35_review_r1 doc lap M1) them cot `source` (`MATRIX` | `BACKFILL`) cho `diab_his_sec_user_branch_roles`; dong backfill 9303/9304 (`created_by` NULL) danh dau `BACKFILL`. Middleware chi gioi han vai tro theo chi nhanh khi vai tro do chinh ma tran cap. Chay sau 9305, TRUOC khi deploy backend (middleware doc cot nay). Idempotent.
