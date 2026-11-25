import type { LabResultResponse } from "@/lib/api/lab-results";
import type { RadResultResponse } from "@/lib/api/rad-results";
import type { EmrFormValues } from "@/lib/api/types";
import { icdLines } from "@/lib/utils/icd-lines";

/** Nối gợi ý vào cuối ô, ngăn cách "; ", không nối nếu đã có. */
export function appendHint(current: string, hint: string): string {
  const parts = current.split(/[;\n]/).map((p) => p.trim().replace(/\.$/, "").toLowerCase());
  if (parts.includes(hint.trim().toLowerCase())) return current;
  const base = current.trim().replace(/[;.]+$/, "");
  return base ? `${base}; ${hint}` : hint;
}

export interface IcdLine {
  code: string | null;
  name: string;
}

/** Dòng chẩn đoán "Tên bệnh (Mã ICD)"; chữ gõ tay cũ không có mã thì code = null. */
export function parseIcdLine(line: string): IcdLine {
  const m = /^(.*?)\s*\(([A-Z]\d{2}[0-9A-Z.]*[+*†]?)\)$/i.exec(line.trim());
  return m ? { code: m[2].toUpperCase(), name: m[1] } : { code: null, name: line.trim() };
}

export const formatIcdLine = (l: IcdLine) => (l.code ? `${l.name.trim()} (${l.code})`.trim() : l.name);

/** Nguồn của tóm tắt CLS: nhãn tự lấy + dòng bác sĩ đã gõ (bệnh án cũ). */
export const CLS_AUTO_KEY = "tom_tat_kqcls_tu_dong";
export const CLS_DISMISSED_KEY = "tom_tat_kqcls_bo";
/** Bác sĩ đã tự sửa chẩn đoán ra viện: không đồng bộ lại từ chẩn đoán ban đầu. */
export const DISCHARGE_EDITED_KEY = "chan_doan_ra_vien_da_sua";

export interface ClsBadge {
  id: string;
  label: string;
}

export function clsBadges(lab: LabResultResponse[], rad: RadResultResponse[]): ClsBadge[] {
  const one = (s: string) => s.replace(/\s+/g, " ").trim();
  return [
    ...rad
      .filter((r) => (r.conclusion || r.findings || "").trim())
      .map((r) => ({ id: r.id, label: one(`${r.modality}: ${r.conclusion || r.findings}`) })),
    ...lab.filter((r) => (r.value ?? "").trim()).map((r) => ({ id: r.id, label: one(`${r.test_name} ${r.value} ${r.unit ?? ""}`) })),
  ];
}

const strings = (v: unknown): string[] => (Array.isArray(v) ? v.filter((x): x is string => typeof x === "string") : []);
export const dismissedCls = (values: EmrFormValues) => strings(values[CLS_DISMISSED_KEY]);

/** Dòng tóm tắt CLS do bác sĩ gõ trước đây (không phải nhãn tự lấy). */
export function manualClsLines(values: EmrFormValues): string[] {
  const auto = new Set(strings(values[CLS_AUTO_KEY]));
  return icdLines(values.tom_tat_kqcls).filter((l) => !auto.has(l));
}

/** Giá trị gửi lưu: ghép dòng gõ tay + badge kết quả chưa bị bỏ. Chưa tải xong kết quả (badges = null) thì giữ nguyên. */
export function withClsSummary(values: EmrFormValues, badges: ClsBadge[] | null): EmrFormValues {
  if (!badges) return values;
  const off = new Set(dismissedCls(values));
  const labels = badges.filter((b) => !off.has(b.id)).map((b) => b.label);
  const hadAuto = strings(values[CLS_AUTO_KEY]).length > 0;
  if (labels.length === 0 && !hadAuto) return values;
  return { ...values, tom_tat_kqcls: [...manualClsLines(values), ...labels].join("\n"), [CLS_AUTO_KEY]: labels };
}

const filled = (v: unknown) => (typeof v === "string" ? v.trim() !== "" : v !== undefined && v !== null);

export interface OutpatientCheck {
  missingHistory: boolean;
  missingMainDiagnosis: boolean;
  summaryEmpty: boolean;
}

/** Cùng quy tắc chặn ký ở backend: Quá trình bệnh lý và Chẩn đoán chính kèm ICD. */
export function checkOutpatient(values: EmrFormValues, encounterHasPrimary: boolean): OutpatientCheck {
  return {
    missingHistory: !filled(values.qua_trinh_benh_ly),
    missingMainDiagnosis: !filled(values.chan_doan_ra_vien_icd) && !encounterHasPrimary,
    summaryEmpty: !["phuong_phap_dieu_tri", "tinh_trang_ra_vien", "huong_dieu_tri_tiep_theo"].some((k) => filled(values[k])),
  };
}

/** Bệnh án có mã ICD để ghi sang lượt khám (chẩn đoán chính, hoặc chẩn đoán ban đầu ở bệnh án cũ). */
export function recordHasIcd(values: EmrFormValues): boolean {
  return filled(values.chan_doan_ra_vien_icd) || icdLines(values.chan_doan_ban_dau).some((l) => parseIcdLine(l).code);
}

/** Đổi chẩn đoán ban đầu: tự điền chẩn đoán chính ra viện (kèm ICD) khi bác sĩ chưa tự sửa. */
export function setInitialDiagnosis(values: EmrFormValues, next: string): EmrFormValues {
  const out: EmrFormValues = { ...values, chan_doan_ban_dau: next };
  if (values[DISCHARGE_EDITED_KEY] === true) return out;
  const first = (text: unknown) => icdLines(text).map(parseIcdLine).find((l) => l.code);
  const before = first(values.chan_doan_ban_dau);
  const current = typeof values.chan_doan_ra_vien_icd === "string" ? values.chan_doan_ra_vien_icd : "";
  // Chẩn đoán ra viện khác chẩn đoán ban đầu trước đó = đã được chọn riêng, không đè
  if (current && current !== before?.code) return out;
  const after = first(next);
  out.chan_doan_ra_vien_icd = after?.code ?? "";
  out.chan_doan_ra_vien_ten = after?.name ?? "";
  return out;
}

export function parseVitalNumber(s: string): number | null {
  const t = s.trim().replace(",", ".");
  if (!/^\d+(\.\d+)?$/.test(t)) return null;
  return Number(t);
}

export function parseBloodPressure(s: string): { sys: number; dia: number } | null {
  const m = /^\s*(\d{2,3})\s*\/\s*(\d{2,3})\s*$/.exec(s);
  return m ? { sys: Number(m[1]), dia: Number(m[2]) } : null;
}
