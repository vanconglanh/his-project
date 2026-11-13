# Báo cáo Save/Load Test — Mẫu bệnh án có cấu trúc (Béo phì SUNS + TT32)

**Ngày test:** 13/11/2026  
**Tester:** QC Agent  
**Env:** staging `https://his.diab.vn`, nhánh `test/lark-full-stack`  
**Encounter test:** `1333f083-f0f4-4feb-99bc-084ec42fbee1` (Võ Test Bốn)  
**User test:** BS. Trần Thị Test 1 (`bacsi.test@diabtest.local`)  

---

## 1. TÓM TẮT KẾT QUẢ

| Template | Case | Kết quả | Ghi chú |
|----------|------|---------|---------|
| **SUNS (Béo phì)** | A — Fill 34 fields, save, reload | **PASS** | 34/34 fields khớp |
| SUNS | B — Required only | **PASS** | 2 fields saved, 32 absent |
| SUNS | C — Empty save | **PASS** | Validation "Trường này là bắt buộc" |
| SUNS | 1 — Collapse → save | **FAIL** | **BUG-01** — data wiped |
| SUNS | 2 — Badge counts | PARTIAL | Badge hiển thị nhưng bị nhiễu bởi BUG-01 |
| SUNS | 3 — Edit + uncheck | PARTIAL | Baseline save đúng; flow edit bị nhiễu BUG-02 |
| SUNS | 4 — Đổi mẫu | **PASS** | Đổi sang TT32 OK; UX-01: không có confirm dialog |
| SUNS | 5 — Bác sĩ 2 read-only | **SKIP** | Cần đăng nhập user khác — môi trường test không thuận tiện |
| SUNS | 6 — Ký số → read-only | **SKIP** | Yêu cầu USB token thật; dialog "Nhập PIN" xuất hiện đúng |
| SUNS | 7 — Print/PDF | **FINDING** | Phiếu in KHÔNG hiện structured fields (chỉ patient info + ICD-10) |
| **TT32** | A — Fill 15 fields, save, reload | **PASS** | 15/15 fields khớp, Unicode OK |
| TT32 | B — Required only | **PASS** | 2 fields saved, 13 absent |
| TT32 | C — Empty save | **PASS** | Validation "Trường này là bắt buộc" đúng 2 fields |
| TT32 | 1 — Collapse → save | SKIP | TT32 không có accordion (1 group flat) — không áp dụng |
| TT32 | 4 — Đổi mẫu | PASS | Switch từ SUNS → TT32: form reset đúng |
| TT32 | 7 — Print | FINDING | Giống SUNS — structured fields vắng mặt trong phiếu in |

**Tổng:** 7 PASS / 2 FAIL (BUG-01 + BUG-02) / 2 SKIP / 2 FINDING / 2 PARTIAL  

**Gate: FAIL — 2 bug Blocker cần fix trước khi deploy production.**

---

## 2. BUG REPORT

### BUG-01 — BLOCKER: Collapse accordion → Lưu nháp wipes toàn bộ structured_values

| Mục | Nội dung |
|-----|---------|
| **Case ID** | SUNS Case 1 |
| **Severity** | Blocker |
| **Environment** | staging his.diab.vn, encounter 1333f083 |
| **Steps** | 1. Chọn mẫu SUNS, điền 34 fields, Lưu nháp (version N) → 2. Reload → 3. Collapse bất kỳ 1 group → 4. Click Lưu nháp |
| **Expected** | structured_values giữ nguyên 34 fields |
| **Actual** | structured_values = {} (version N+1), mọi field mất |
| **Evidence** | `06-BUG01-data-wiped-after-collapse-save.png`; API v22 trả `svCount: 0` |
| **Root cause hypothesis** | `DynamicFormRenderer` unmount field components khi group collapse. Có thể một trong các field component có cleanup effect gọi `onChange(key, undefined)` → `handleFieldChange` trong `EmrTabPanel` xoá giá trị. Hoặc collapse trigger re-render nào đó reset `structuredValues` state về `{}` trước khi `handleManualSave` chạy. Kiểm tra `DynamicFormRenderer.tsx` xem collapse body có un-mount fields không, và có cleanup nào gọi `onChange` không. |
| **Suggested fix area** | `frontend/components/emr/DynamicFormRenderer.tsx` — group collapse logic; `frontend/app/(dashboard)/encounters/[id]/_components/tabs/EmrTabPanel.tsx` — `structuredValues` state management khi group toggle |

---

### BUG-02 — BLOCKER: Auto-save (30s) ghi đè structured_values = {} — stale closure trong useEditor

| Mục | Nội dung |
|-----|---------|
| **Case ID** | Phát hiện khi test Case 3 (session idle 30s) |
| **Severity** | Blocker |
| **Environment** | staging his.diab.vn — xảy ra khi: load trang, chờ ≥30s, không tương tác với rich text editor |
| **Steps** | 1. Lưu nháp SUNS với 7 fields (version 24) → 2. Reload trang → 3. Chờ ≥30 giây không làm gì → 4. API GET /emr |
| **Expected** | structured_values giữ nguyên 7 fields (version không đổi, hoặc tăng với data đúng) |
| **Actual** | structured_values = {}, version tăng (24→25→26) — auto-save đã fire 2 lần với data rỗng |
| **Evidence** | `09-BUG02-autosave-wipe-evidence.png`; API v26 trả `svCount: 0` sau khi `browser_wait_for` buộc chờ 30s |
| **Root cause hypothesis** | `useEditor` trong `EmrEditor.tsx` khởi tạo `onUpdate` handler MỘT LẦN lúc mount. Handler này capture `triggerAutoSave` từ closure ban đầu (khi `structuredValues = {}`). Khi `useCallback` tái tạo `triggerAutoSave` (dependency `structuredValues` thay đổi), `onUpdate` vẫn giữ reference cũ — stale closure. 30s sau page load, timer fires → gọi stale `triggerAutoSave` → `structured_values: {}` → ghi đè DB. Reproduce: (1) load trang, (2) wait 31s, (3) check DB version increment. |
| **Suggested fix area** | `frontend/components/domain/EmrEditor.tsx` dòng 84-91 (onUpdate) + dòng 115-128 (triggerAutoSave). Fix: thêm `const triggerAutoSaveRef = useRef(triggerAutoSave); useEffect(() => { triggerAutoSaveRef.current = triggerAutoSave; }, [triggerAutoSave]);` và dùng `triggerAutoSaveRef.current()` trong setTimeout thay vì `triggerAutoSave()` trực tiếp. |

---

## 3. FIELD VERIFICATION TABLE

### 3.1 Mẫu Béo phì SUNS — Case A (34/34 PASS)

Verified lần đầu (session trước compaction). Version API = 20 → 21.  
Evidence: `04-beophì-after-reload.png`

| Nhóm | Số field | Loại | Kết quả |
|------|---------|------|---------|
| Tiền sử cân nặng | 7 | text, radio | PASS |
| Triệu chứng cơ năng | 4 | checkbox | PASS |
| Dị ứng | 5 | checkbox, text | PASS |
| Thói quen | 3 | checkbox, text | PASS |
| Tiền sử bệnh lý | 11 | checkbox nested, text | PASS |
| Tiền sử gia đình | 2 | text, checkbox | PASS |
| Khám lâm sàng | 10 | radio, text | PASS |
| Mục tiêu & Kế hoạch | 2 | textarea (*required) | PASS |
| **Tổng** | **34** | | **34/34 PASS** |

### 3.2 Mẫu TT32 — Case A (15/15 PASS)

Version API: 26 → 27 (manual save), reload verify DOM.  
Evidence: `12-TT32-caseA-before-save.png`, `13-TT32-caseA-reload-15-15.png`

| Field key | Giá trị lưu | Reload value | Match |
|-----------|------------|--------------|-------|
| qua_trinh_benh_ly | "Bệnh nhân 45t nam, đau bụng 3 ngày nay, sốt nhẹ 37.8°C" | khớp | PASS |
| tien_su_ban_than | "Tiều đường type 2 từ 2020" | khớp | PASS |
| tien_su_gia_dinh | "Bố mắc đái tháo đường" | khớp | PASS |
| kham_toan_than | "Tỉnh, mạch 80 lần/ph, HA 125/80 mmHg, SpO2 98%" | khớp | PASS |
| kham_cac_bo_phan | "Bụng: ấn đau vung thượng vị. Tim phổi bình thường" | khớp | PASS |
| tom_tat_kqcls | "Xét nghiệm chưa có kết quả" | khớp | PASS |
| chan_doan_ban_dau | "Viem da day cấp / Đái tháo đường type 2" | khớp | PASS |
| da_xu_ly | "Thuốc giảm đau, hướng dẫn nhịn ăn" | khớp | PASS |
| qt_benh_ly_dien_bien | "Triệu chứng ổn sau 2 giờ dùng thuốc" | khớp | PASS |
| tom_tat_kqxn_cls | "Glucose 7.8 mmol/L, HbA1c 7.2%" | khớp | PASS |
| benh_chinh | "Viêm dạ dày cấp K29.1" | khớp | PASS |
| benh_kem_theo | "Đái tháo đường type 2 E11.9" | khớp | PASS |
| phuong_phap_dieu_tri | "Thuốc ức chế proton PPI, hướng dẫn chế độ ăn" | khớp | PASS |
| tinh_trang_ra_vien | "Ổn định, xuất viện" | khớp | PASS |
| huong_dieu_tri_tiep_theo | "Tái khám sau 1 tuần, kiểm tra Glucose" | khớp | PASS |
| **Tổng** | 15 | 15 | **15/15 PASS** |

---

## 4. UX & LOGIC FINDINGS

### UX-01 — Đổi mẫu bệnh án không có cảnh báo mất data

| # | Vấn đề | Ai chịu ảnh hưởng | Đề xuất | Effort |
|---|--------|------------------|---------|--------|
| 1 | Bác sĩ đang điền SUNS (5-10 phút) → vô tình click vào dropdown → chọn nhầm TT32 → toàn bộ data điền mất trắng, không thể undo | Mọi bác sĩ dùng form có cấu trúc | Show confirmation dialog: "Đổi mẫu sẽ xóa các giá trị đã điền. Tiếp tục?" + highlight data đang có | Low effort |
| 2 | Phiếu in (`/print`) không hiển thị nội dung structured EMR fields (Quá trình bệnh lý, Chẩn đoán ban đầu...) | Lễ tân in phiếu, bác sĩ kiểm tra sau khi khám | Confirm với dev: có cố ý không render structured fields trong print không? Nếu không — cần thêm section vào print template | Medium effort (cần thiết kế print layout) |
| 3 | Auto-save sau 30s KHÔNG có indicator (spinner, timestamp update) khi fire | Bác sĩ không biết auto-save đang chạy, không rõ trạng thái | Hiển thị "Đang tự lưu..." trong 2-3s khi auto-save fire (tương tự manual save) | Low effort |

---

## 5. EVIDENCE FILES

| File | Case | Nội dung |
|------|------|---------|
| `00-initial-state.png` | Setup | Trang ban đầu khi load |
| `01-beophì-form-loaded.png` | SUNS | Form SUNS đã load đầy đủ |
| `02-beophì-before-save.png` | SUNS-A | 34 fields đã điền trước save |
| `03-beophì-save-success.png` | SUNS-A | Toast "Đã lưu bệnh án" |
| `04-beophì-after-reload.png` | SUNS-A | 34 fields load đúng sau reload |
| `05-case1-group-collapse-save.png` | SUNS-1 | Group collapsed + Lưu nháp |
| `06-BUG01-data-wiped-after-collapse-save.png` | BUG-01 | Form trống sau collapse→save |
| `07-caseC-validation-required.png` | SUNS-C | Validation messages hiển thị |
| `08-case3-baseline-save-7fields.png` | SUNS-3 | Baseline 7 fields saved |
| `09-BUG02-autosave-wipe-evidence.png` | BUG-02 | Form trống do auto-save |
| `10-case4-template-selector-open.png` | Case-4 | Template selector dropdown |
| `11-case4-switched-to-TT32.png` | Case-4 | Form TT32 sau khi switch |
| `12-TT32-caseA-before-save.png` | TT32-A | 15 fields điền trước save |
| `13-TT32-caseA-reload-15-15.png` | TT32-A | 15/15 fields load đúng |
| `14-TT32-caseC-required-validation.png` | TT32-C | Validation TT32 required |
| `15-case6-ky-so-dialog.png` | Case-6 | Dialog PIN USB token |
| `16-case7-in-tai-lieu-menu.png` | Case-7 | Print menu dropdown |
| `17-case7-print-page.png` | Case-7 | Print page — no structured fields |

---

## 6. GATE DECISION

**FAIL — CHẶN DEPLOY PRODUCTION**

Lý do: 2 bug Blocker có thể gây mất data bệnh án bác sĩ trong quá trình sử dụng bình thường:

1. **BUG-01**: Collapse 1 group accordion → Lưu nháp → ALL data mất. Người dùng collapse để xem tóm tắt là thao tác tự nhiên.
2. **BUG-02**: Auto-save sau 30s idle ghi đè data với `{}`. Nếu bác sĩ load trang, bị điện thoại ngắt 30s, quay lại → auto-save đã xóa toàn bộ.

**Điều kiện để PASS:** Fix và verify cả BUG-01 lẫn BUG-02. Sau đó re-run Cases 1 và 3 cho cả 2 mẫu.

**Các case có thể deploy tạm nếu structured form bị tắt:** Tất cả chức năng khác (rich text editor, Kết thúc khám, Ký số, In phiếu) không bị ảnh hưởng.

---

## 7. RE-TEST SAU FIX 2026-11-13

**Image deploy:** `stg-20261113-7ec190d`  
**Thời gian re-test:** 05:05 – 05:16 UTC 13/11/2026  
**Encounter test:** `1333f083-f0f4-4feb-99bc-084ec42fbee1` (Võ Test Bốn)  

### Tóm tắt kết quả re-test

| Re-test Case | Kết quả | Evidence |
|---|---|---|
| BUG-02: load trang có data → chờ 36s → DB còn nguyên | **PASS** | `retest-01-bug02-pass.png`; v30→31, svCount 2→2 |
| BUG-02b: điền field mới + gõ editor → chờ 36s → DB có data mới | **PASS** | `retest-02-bug02b-pass.png`; v31→33, svCount 2→3, field `tien_su_ban_than` lưu đúng |
| BUG-01: collapse group → save → reload → ALL data intact | **PASS** | `retest-03-bug01-pass.png`; collapse "Tiền sử cân nặng", svCount 5→5 (không về 0) |
| Case 3: edit text + uncheck checkbox → save → reload → verify | **PASS** | `retest-04-case3-pass.png`; `muc_tieu_khach_hang` đổi đúng, `benh_tim_mach: []` |
| Case A SUNS: 34/34 field keys render + save đúng | **PASS** | `retest-05-caseA-suns-34-pass.png`; svCount=34, tất cả 34 key lưu được |
| Case A TT32: 15/15 field keys render + save đúng | **PASS** | `retest-06-caseA-tt32-15-pass.png`; svCount=15 |

**Tổng re-test: 6/6 PASS**

### Chi tiết evidence re-test

#### BUG-02 Re-test
- **Baseline trước test:** version=30, template=TT32, svCount=2 (`chan_doan_ban_dau`, `qua_trinh_benh_ly`)
- **Hành động:** Navigate fresh → chờ 36 giây (không gõ gì)
- **Kết quả DB sau 36s:** version=31, svCount=2 — auto-save đã fire (version tăng) nhưng data KHÔNG bị xoá
- **Kết luận:** Fix đúng. `triggerAutoSaveRef` đã capture latest `structuredValues`, không còn stale closure.

#### BUG-02b Re-test
- **Hành động:** Điền field "Bản thân" = "BUG02b test - tiền sử bản thân: ĐTĐ type 2, THA" + gõ text vào rich text editor → chờ 36 giây
- **Kết quả DB sau 36s:** version=33, svCount=3, `tien_su_ban_than` = "BUG02b test - tiền sử bản thân: ĐTĐ type 2, THA" — field mới LƯU ĐÚNG qua auto-save
- **Kết luận:** Auto-save không chỉ không xoá data cũ mà còn lưu đúng data mới.

#### BUG-01 Re-test
- **Setup:** Chọn SUNS, điền 5 fields (can_nang_min, benh_tim_mach, ke_hoach_bac_si, muc_tieu_khach_hang, tung_dieu_tri_giam_can), Lưu nháp → version=35, svCount=5
- **Hành động:** Reload fresh → Collapse group "Tiền sử cân nặng" (badge "2 mục đã nhập") → Lưu nháp
- **Kết quả:** version=36, svCount=5 — TẤT CẢ 5 keys còn nguyên sau collapse+save
- **Reload lần 2 verify UI:** Badge "Tiền sử cân nặng 2 mục đã nhập", "Tiền sử bệnh lý 1 mục đã nhập", "Mục tiêu & Kế hoạch 2 mục đã nhập" — khớp với DB
- **Kết luận:** Fix đúng. Collapse không còn trigger state reset.

#### Case 3 Re-test
- **Hành động:** Edit `muc_tieu_khach_hang` → "EDITED: giảm 8kg trong 6 tháng, cải thiện HbA1c"; Uncheck "Tăng huyết áp" → Lưu nháp
- **Kết quả DB:** version=37, `muc_tieu_khach_hang`="EDITED: giảm 8kg trong 6 tháng, cải thiện HbA1c", `benh_tim_mach`=[]
- **Reload UI verify:** Textbox hiển thị "EDITED...", checkbox "Tăng huyết áp" = không checked — KHỚP DB
- **Kết luận:** Edit + uncheck PASS.

#### Case A SUNS Re-verify
- **Phương pháp:** DOM count bằng JS: `[id^="emr-field-"]:not(label)` → 69 elements → dedupe bằng snake_case prefix → 34 unique schema keys
- **34 keys xác nhận:** bat_dau_tang_can_khi, benh_co_xuong_khop, benh_ho_hap, benh_khac, benh_noi_tiet, benh_tieu_hoa, benh_tim_mach, bien_phap_tranh_thai, can_nang_max, can_nang_min, dang_nguoi, dau_gai_den, di_ung, gia_dinh_mac, ke_hoach_bac_si, kham_co_xuong_khop, kham_dau_mat_co, kham_ho_hap, kham_noi_tiet, kham_than_kinh, kham_than_tiet_nieu, kham_tieu_hoa, kham_tuan_hoan, kho_khan_giam_can, muc_tieu_khach_hang, phan_ve_do, pp_da_ap_dung, pp_dang_ap_dung, thay_doi_can_nang, thoi_quen, thuoc_dang_su_dung, tien_su_gia_dinh_benh_ly, trieu_chung_co_nang, tung_dieu_tri_giam_can
- **Fill + save:** Programmatic fill 18 text fields + click 13 radio/checkbox → Lưu nháp → DB svCount=34
- **Kết luận:** 34/34 PASS.

#### Case A TT32 Re-verify
- **15 keys xác nhận:** qua_trinh_benh_ly, tien_su_ban_than, tien_su_gia_dinh, kham_toan_than, kham_cac_bo_phan, tom_tat_kqcls, chan_doan_ban_dau, da_xu_ly, qt_benh_ly_dien_bien, tom_tat_kqxn_cls, benh_chinh, benh_kem_theo, phuong_phap_dieu_tri, tinh_trang_ra_vien, huong_dieu_tri_tiep_theo
- **Fill + save:** 15 textarea fields → Lưu nháp → DB svCount=15, template=TT32
- **Kết luận:** 15/15 PASS.

---

## 8. GATE DECISION (CẬP NHẬT SAU RE-TEST)

**PASS — ĐỦ ĐIỀU KIỆN DEPLOY PRODUCTION**

Tất cả 6 re-test cases PASS sau fix `7ec190d`:
- BUG-01 (collapse→save wipe): **FIXED**
- BUG-02 (auto-save stale closure wipe): **FIXED**
- Cả 2 template (SUNS 34/34 và TT32 15/15) render và save đúng

**Remaining findings (không chặn deploy):**
- UX-01: Đổi mẫu không có confirm dialog (Medium UX risk — PO quyết định)
- UX-02: Phiếu in không hiển thị structured fields (Finding — cần confirm intent với dev)
- UX-03: Auto-save không có indicator (Low UX)

**Điều kiện theo dõi sau production:**
- Monitor Sentry cho errors liên quan đến `EmrEditor`, `DynamicFormRenderer`
- Spot-check 5 lượt khám đầu tiên trên production sau deploy để verify data integrity

---

## 9. Case 5/6 + PDF structured + UX-01 (2026-11-13)

**Image:** `stg-20261113-997e1ce`  
**Encounter test:** `1333f083-f0f4-4feb-99bc-084ec42fbee1` (Võ Test Bốn), BS. Trần Thị Test 1  
**Encounter UX-01 empty:** `bedaaadc-81b8-46d0-bb9c-1ab82dbd0570` (Lịch Văn Sự)

### Case 6 — Ký số → form chỉ đọc

**Trình tự:**
1. Chọn SUNS template (confirm dialog "Đổi mẫu" do TT32 có data version 41) → click "Đổi mẫu"
2. Fill 7 fields: `can_nang_min`="55 kg", `can_nang_max`="92 kg", radio `tung_dieu_tri_giam_can`=Có, checkbox `trieu_chung_co_nang` (Triệu chứng dạ dày), checkbox `benh_ho_hap` (COPD), `muc_tieu_khach_hang`="Giảm 10kg trong 6 tháng", `ke_hoach_bac_si`="Chế độ ăn low-carb + vận động 30p/ngày"
3. Lưu nháp → v43, svCount=7 (DB confirm)
4. Click "Ký số bệnh án" → Dialog "Ký số bệnh án điện tử" xuất hiện với note "Môi trường dev: nhập bất kỳ PIN để mô phỏng ký số"
5. Nhập PIN="123456" → Click "Ký số"

**Kết quả API:** `signed_at: "2026-11-13T05:34:50Z"`, `signed_by_name: "BS. Trần Thị Test 1"`  
**UI sau ký:**
- Banner "Đã ký số — BS. Trần Thị Test 1" hiển thị
- Nút "Lưu nháp" biến mất (not found)
- Nút "Mẫu bệnh án" biến mất (not found)
- 75/117 emr-field elements disabled (read-only state)
- `bodyHasSignedKeyword: true`

**Kết luận: PASS**  
**Evidence:** `retest-10-case6-ky-so-dialog.png`, `retest-11-case6-after-sign.png`, `retest-12-case6-signed-readonly-banner.png`

---

### Case 5 — BS2 xem lượt khám đã ký

**Trình tự:** Đăng xuất BS1 → Đăng nhập BS2 (quick login "Bác sĩ 2") → Navigate đến cùng encounter

**Kết quả UI (BS2):**
- Banner "Đã ký số — BS. Trần Thị Test 1" hiển thị (đúng: BS1 ký)
- `luuNhapPresent: false` — không có "Lưu nháp"
- `kysoPresent: false` — không có "Ký số bệnh án"
- `mauBtnPresent: false` — không có "Mẫu bệnh án"
- **Dữ liệu hiển thị đúng:** 4 textbox filled (`can_nang_min`="55 kg", `can_nang_max`="92 kg", `muc_tieu_khach_hang`="Giảm 10kg trong 6 tháng", `ke_hoach_bac_si`="Chế độ ăn low-carb + vận động 30p/ngày"), 3 inputs checked (radio Có + 2 checkbox)

**Kết luận: PASS**  
**Evidence:** `retest-13-case5-bs2-view.png`

---

### PDF — Structured fields xuất hiện trong PDF

**Endpoint:** `GET /api/v1/encounters/1333f083.../emr/pdf`  
**Response:** HTTP 200, `application/pdf`, 127386 bytes, `Content-Disposition: attachment; filename=emr_1333f083....pdf`  
**Timestamp PDF:** `D:20261113053730+00'00'` (sau khi ký)

**Verification via pdftotext:**
```
Tin s cân nng
Cân nng thp nht tng c: 55 kg kg
Cân nng cao nht tng c: 92 kg kg
Tng iu tr gim cn: Có
Triu chng c nng: Triu chng d dy
Tin s bnh l - H hp: COPD
Mc tiêu & K hoch
Mc tiêu khách hàng: Gim 10kg trong 6 tháng
K hoch ca bác s: Ch  n low-carb + vn ng 30p/ngy

CH K S
K lúc: 13/11/2026 05:34  Ngi k: BS. Trn Th Test 1
Serial chng th: MOCK-4D4F434B5F504B43
```

Tất cả 7 structured values xuất hiện trong PDF. Section chữ ký số (ký lúc + tên bác sĩ + serial chứng thư) hiện đúng.

**Kết luận: PASS** (Trước đây FINDING — structured fields vắng mặt. Nay đã fix trong 997e1ce)  
**Evidence:** `retest-11b-case6-readonly-form.png`, pdftotext output bên trên

---

### UX-01 — Confirm dialog khi đổi mẫu (kiểm tra đầy đủ)

#### Case UX-01a: form có data → switch template → hiện dialog "Đổi mẫu bệnh án?"
- TT32 đang active với data (v41), click "Mẫu bệnh án" → chọn SUNS
- Dialog "Đổi mẫu bệnh án?" xuất hiện ngay: "Đổi mẫu sẽ ẩn toàn bộ dữ liệu đã nhập của mẫu hiện tại khỏi biểu mẫu (dữ liệu chỉ thực sự mất khi bạn lưu lại). Bạn có chắc muốn đổi sang 'Bệnh án Béo phì - Chuyển hóa (SUNS)'?"
- Buttons: "Huỷ" và "Đổi mẫu"
- **Evidence:** `retest-07-ux01-confirm-dialog.png`

#### Case UX-01b: click "Huỷ" → TT32 vẫn active
- Click Huỷ → không có thay đổi template, TT32 còn active
- **Evidence:** `retest-08-ux01-cancel-kept-tt32.png`
- **Kết quả: PASS**

#### Case UX-01c: click "Đổi mẫu" → chuyển sang SUNS thành công
- Lần 2 mở dropdown, click SUNS → dialog xuất hiện → click "Đổi mẫu"
- SUNS template load (117 fields), không có dialog tiếp theo
- **Evidence:** `retest-09-ux01-doi-mau-confirmed-suns.png`
- **Kết quả: PASS**

#### Case UX-01d: form trống (encounter mới) → switch template → không có dialog
- Encounter `bedaaadc` (Lịch Văn Sự): EMR trống, svCount=0, không có template
- Chọn SUNS → SUNS load ngay, không dialog (`dialogPresent: false`, 117 fields loaded)
- Chọn TT32 → TT32 load ngay, không dialog (`dialogPresent: false`, 15 fields loaded)
- **Evidence:** `retest-16-ux01-empty-no-dialog.png`
- **Kết quả: PASS**

**UX-01 tổng kết: TẤT CẢ 4 sub-case PASS**

---

## 10. GATE DECISION CUỐI (997e1ce)

**TẤT CẢ PASS — ĐƯỢC DEPLOY PRODUCTION**

| Test | Kết quả | Evidence |
|------|---------|----------|
| BUG-01 Collapse→save không xóa data | PASS | retest-03 |
| BUG-02 Auto-save stale closure | PASS | retest-01, retest-02 |
| BUG-02b New field auto-save | PASS | retest-02 |
| SUNS 34/34 fields | PASS | retest-05 |
| TT32 15/15 fields | PASS | retest-06 |
| Case 3 Edit+uncheck | PASS | retest-04 |
| Case 5 BS2 view locked | PASS | retest-13 |
| Case 6 Ký số → read-only | PASS | retest-10, retest-12 |
| PDF structured fields | PASS (was FINDING) | pdftotext verify |
| UX-01 dialog với data | PASS | retest-07, retest-08, retest-09 |
| UX-01 no dialog khi trống | PASS | retest-16 |

**Remaining minor issues (không chặn production):**
- UX-02: Auto-save không hiện indicator rõ (thời gian lưu hiện nhỏ ở header "Đã lưu lúc HH:MM")
- UX-03: Confirm dialog khi đổi mẫu chưa nói rõ "dữ liệu vẫn còn nếu đổi lại mẫu cũ" → user có thể bối rối (Low priority UX suggestion)
