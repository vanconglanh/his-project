"use client";

import { useState } from "react";
import { DynamicFormRenderer } from "@/components/emr/DynamicFormRenderer";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useEmergencyContacts, usePatient } from "@/lib/hooks/use-patients";
import { useProvinces, useWardsByProvince } from "@/lib/hooks/use-catalog";
import { useEncounter } from "@/lib/hooks/use-encounters";
import { useCodeItems } from "@/lib/hooks/use-codes";
import { useIcd10Search } from "@/lib/hooks/use-icd10";
import { CUSTOMER_SOURCE_LABELS } from "@/lib/constants/code-labels";
import { formatDateTime, formatDob } from "@/lib/utils/format";
import type { EmrFormSchema, EmrFormValues } from "@/lib/api/types";

/**
 * Các ô của bản in Bệnh án ngoại trú BV-01. Khoá trùng mẫu "Bệnh án ngoại trú (TT32)" nên ô nào
 * mẫu đang dùng đã có thì không hiện lại. Giá trị nằm trong structured_values (đi cùng phiên bản + ký số).
 */
const G1 = "III. Hỏi bệnh";
const G2 = "IV. Khám bệnh";
const G3 = "Ra viện & điều trị";
const G4 = "Hồ sơ, phim, ảnh (số tờ)";
const TA = { type: "textarea" as const, colSpan: 2 as const };
const num = (key: string, label: string) => ({ key, label, type: "number" as const, group: G4, min: 0, max: 9999 });

/** Mẫu hệ thống "Bệnh án ngoại trú (TT32)": mẫu mặc định và là mẫu duy nhất in được BV-01. */
export const OUTPATIENT_TEMPLATE_ID = "aaaaaaaa-0004-0000-0000-000000000004";

export const BV01_FIELDS: EmrFormSchema = [
  { key: "chan_doan_noi_gioi_thieu", label: "Chẩn đoán nơi giới thiệu", type: "text", group: "I. Hành chính", colSpan: 2 },
  { key: "qua_trinh_benh_ly", label: "Quá trình bệnh lý", group: G1, ...TA },
  { key: "tien_su_ban_than", label: "Tiền sử bản thân (bệnh mạn tính, dị ứng, phẫu thuật)", group: G1, ...TA },
  { key: "tien_su_gia_dinh", label: "Tiền sử gia đình", group: G1, ...TA },
  { key: "kham_toan_than", label: "Khám toàn thân", group: G2, ...TA },
  { key: "kham_cac_bo_phan", label: "Khám các bộ phận", group: G2, ...TA },
  { key: "tom_tat_kqcls", label: "Tóm tắt kết quả cận lâm sàng", group: G2, ...TA },
  { key: "chan_doan_ban_dau", label: "Chẩn đoán ban đầu (kèm mã ICD trong ngoặc)", group: G2, ...TA },
  { key: "da_xu_ly", label: "Đã xử trí (thuốc, chăm sóc)", group: G2, ...TA },
  { key: "chan_doan_ra_vien_phu", label: "Chẩn đoán phụ khi ra viện (kèm mã ICD trong ngoặc)", group: G3, ...TA },
  { key: "dieu_tri_tu_ngay", label: "Điều trị ngoại trú từ ngày", type: "date", group: G3 },
  { key: "dieu_tri_den_ngay", label: "Đến ngày", type: "date", group: G3 },
  { key: "tinh_trang_ra_vien", label: "Tình trạng người bệnh ra viện", group: G3, ...TA },
  { key: "huong_dieu_tri_tiep_theo", label: "Hướng điều trị và các chế độ tiếp theo", group: G3, ...TA },
  num("so_to_xquang", "X-quang"),
  num("so_to_ct", "CT Scanner"),
  num("so_to_sieu_am", "Siêu âm"),
  num("so_to_xet_nghiem", "Xét nghiệm"),
  num("so_to_khac", "Khác"),
  { key: "so_to_khac_ten", label: "Khác (ghi rõ)", type: "text", group: G4 },
  num("so_to_toan_bo", "Toàn bộ hồ sơ"),
];

export const BV01_KEYS = new Set([...BV01_FIELDS.map((f) => f.key), "chan_doan_ra_vien_icd", "chan_doan_ra_vien_ten"]);

/** UTC -> ngày giờ Việt Nam (yyyy-MM-dd) */
function vnDate(iso?: string | null): string | undefined {
  if (!iso) return undefined;
  const d = new Date(iso);
  return Number.isNaN(d.getTime()) ? undefined : d.toLocaleDateString("en-CA", { timeZone: "Asia/Ho_Chi_Minh" });
}

/** Ô chẩn đoán ra viện dạng chữ của mẫu TT32 cũ: chỉ hiện khi bệnh án đã có dữ liệu (bản in vẫn đọc). */
const LEGACY_FIELDS: EmrFormSchema = [
  { key: "benh_chinh", label: "Bệnh chính (mẫu cũ)", type: "textarea", group: G3, colSpan: 2 },
  { key: "benh_kem_theo", label: "Bệnh kèm theo (mẫu cũ)", type: "textarea", group: G3, colSpan: 2 },
];

/** Bệnh án dùng mẫu khác nhưng còn dữ liệu BV-01 đã nhập trước đây: vẫn hiện để không mất. */
export function hasBv01Leftover(values: EmrFormValues, schema: EmrFormSchema | null): boolean {
  const inTemplate = new Set((schema ?? []).map((f) => f.key));
  return [...BV01_KEYS].some((k) => !inTemplate.has(k) && values[k] !== undefined && values[k] !== null && values[k] !== "");
}

interface Props {
  encounterId: string;
  activeSchema: EmrFormSchema | null;
  values: EmrFormValues;
  onChange: (key: string, value: unknown) => void;
  readOnly: boolean;
}

export function Bv01Section({ encounterId, activeSchema, values, onChange, readOnly }: Props) {
  const { data: encounter } = useEncounter(encounterId);
  const { data: patient } = usePatient(encounter?.patient_id ?? "");
  const sources = useCodeItems("CUSTOMER_SOURCE", CUSTOMER_SOURCE_LABELS);

  const { data: contacts } = useEmergencyContacts(encounter?.patient_id ?? "");
  const { data: provinces } = useProvinces();
  const province = provinces?.find((p) => p.code === patient?.address?.province_code);
  const { data: wards } = useWardsByProvince(province?.code);
  // Cùng quy tắc bản in: giữ nguyên ô nhập, chỉ nối đơn vị hành chính chưa có
  const address = [wards?.find((w) => w.code === patient?.address?.ward_code)?.name_with_type, province?.name_with_type].reduce<string>(
    (line, u) => (!u || line.toLowerCase().includes(u.toLowerCase()) ? line : line ? `${line}, ${u}` : u),
    patient?.address?.street ?? "",
  );
  const relative = contacts?.[0] ?? patient?.guardians?.[0];

  const inTemplate = new Set((activeSchema ?? []).map((f) => f.key));
  const schema = [...BV01_FIELDS, ...LEGACY_FIELDS.filter((f) => !!values[f.key])].filter((f) => !inTemplate.has(f.key));
  // Tự điền từ lượt khám, bác sĩ sửa được; chỉ lưu khi bác sĩ sửa (bản in dùng cùng quy tắc)
  const shown: EmrFormValues = { ...values };
  if (!shown.dieu_tri_tu_ngay) shown.dieu_tri_tu_ngay = vnDate(encounter?.started_at ?? encounter?.created_at);
  if (!shown.dieu_tri_den_ngay) shown.dieu_tri_den_ngay = vnDate(encounter?.finished_at);

  const genderText = patient?.gender === "MALE" ? "Nam" : patient?.gender === "FEMALE" ? "Nữ" : "Chưa có (cần chọn Nam/Nữ để in)";
  const primary = encounter?.diagnoses?.find((d) => d.type === "PRIMARY") ?? encounter?.diagnoses?.[0];
  const info: [string, string | null | undefined][] = [
    ["Họ và tên", patient?.full_name],
    ["Giới tính", genderText],
    ["Ngày sinh", formatDob(patient?.date_of_birth, patient?.dob_year_only)],
    ["Điện thoại", patient?.phone],
    ["Email", patient?.email],
    ["Dân tộc", patient?.ethnicity],
    ["Nghề nghiệp", patient?.occupation],
    ["Địa chỉ", address],
    ["Người nhà báo tin", relative?.full_name],
    ["SĐT người nhà", relative?.phone],
    ["Đến khám lúc", encounter ? formatDateTime(encounter.started_at ?? encounter.created_at) : ""],
    ["Lý do đến khám", encounter?.chief_complaint || encounter?.reason_for_visit],
    ["Bác sĩ", encounter?.doctor_name],
    ["Quốc tịch", patient?.nationality === "VN" ? "Việt Nam" : patient?.nationality],
    ["Nguồn khách (quyết định ô Nơi giới thiệu)", patient?.customer_source ? (sources[patient.customer_source] ?? patient.customer_source) : "Chưa chọn, in là Tự đến"],
  ];

  return (
    <div className="rounded-lg border bg-card p-4 space-y-4" data-testid="bv01-section">
      <h3 className="text-sm font-semibold">Bệnh án ngoại trú: thông tin in trên bệnh án</h3>
      <dl className="grid grid-cols-1 gap-x-6 gap-y-1 text-sm sm:grid-cols-2 lg:grid-cols-3">
        {info.map(([label, v]) => (
          <div key={label} className="min-w-0">
            <dt className="text-xs text-muted-foreground">{label}</dt>
            <dd className="break-words font-medium">{v || "—"}</dd>
          </div>
        ))}
      </dl>
      <DynamicFormRenderer schema={schema} values={shown} onChange={onChange} readOnly={readOnly} />
      <DischargeIcd values={values} onChange={onChange} readOnly={readOnly}
        fallback={primary ? `${primary.icd10_code} – ${primary.name}` : undefined} />
    </div>
  );
}

function DischargeIcd({ values, onChange, readOnly, fallback }: Pick<Props, "values" | "onChange" | "readOnly"> & { fallback?: string }) {
  const [q, setQ] = useState("");
  const { data: results } = useIcd10Search({ q, type: "all", limit: 8 });
  const code = typeof values.chan_doan_ra_vien_icd === "string" ? values.chan_doan_ra_vien_icd : "";
  const name = typeof values.chan_doan_ra_vien_ten === "string" ? values.chan_doan_ra_vien_ten : "";

  return (
    <div className="space-y-1.5">
      <Label htmlFor="bv01-icd">Chẩn đoán chính khi ra viện (mã ICD-10)</Label>
      {code ? (
        <div className="flex flex-wrap items-center gap-2 text-sm">
          <span className="rounded-md border px-2 py-1 font-medium">{code} – {name}</span>
          {!readOnly && (
            <Button type="button" size="sm" variant="outline"
              onClick={() => { onChange("chan_doan_ra_vien_icd", ""); onChange("chan_doan_ra_vien_ten", ""); }}>
              Chọn lại
            </Button>
          )}
        </div>
      ) : (
        <p className="text-xs text-muted-foreground">
          {fallback ? `Chưa chọn riêng, bản in lấy chẩn đoán chính của lượt khám: ${fallback}` : "Chưa chọn"}
        </p>
      )}
      {!readOnly && !code && (
        <>
          <Input id="bv01-icd" value={q} onChange={(e) => setQ(e.target.value)} placeholder="Gõ mã hoặc tên bệnh, ví dụ E11" />
          {q.trim() && (
            <ul className="max-h-52 overflow-auto rounded-md border text-sm">
              {(results ?? []).map((r) => (
                <li key={r.code}>
                  <button type="button" className="w-full px-2 py-1.5 text-left hover:bg-accent"
                    onClick={() => { onChange("chan_doan_ra_vien_icd", r.code); onChange("chan_doan_ra_vien_ten", r.name_vi); setQ(""); }}>
                    <span className="font-medium">{r.code}</span> – {r.name_vi}
                  </button>
                </li>
              ))}
              {results && results.length === 0 && <li className="px-2 py-1.5 text-muted-foreground">Không có mã phù hợp</li>}
            </ul>
          )}
        </>
      )}
    </div>
  );
}
