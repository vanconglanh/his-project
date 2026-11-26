import type { DrugMasterResponse } from "@/lib/api/drugs";
import type { PrescriptionItemResponse, PrescriptionResponse, SavePrescriptionItem } from "@/lib/api/prescriptions";
import { splitCancelNote } from "./cancel-note";

export type DoseKey = "morning" | "noon" | "afternoon" | "evening";
export const DOSE_KEYS: [DoseKey, string][] = [["morning", "Sáng"], ["noon", "Trưa"], ["afternoon", "Chiều"], ["evening", "Tối"]];

export interface RxRow {
  key: string;
  /** Rỗng = thuốc ngoài danh mục */
  drugId: string;
  name: string;
  strength: string;
  generic: string;
  unit: string;
  doseUnit: string;
  morning: string;
  noon: string;
  afternoon: string;
  evening: string;
  usage: string;
  days: string;
  qty: string;
  manual: boolean;
  price: number;
  route: string;
  instructions: string;
}

export interface RxDraft {
  note: string;
  allergy: string;
  days: string;
  rows: RxRow[];
}

export const DEFAULT_DAYS = "5";
export const emptyDraft = (): RxDraft => ({ note: "", allergy: "", days: DEFAULT_DAYS, rows: [] });

let seq = 0;
export const rowKey = () => `r${++seq}`;

export const toNum = (s: string) => {
  const n = Number(s.trim().replace(",", "."));
  return Number.isFinite(n) && n > 0 ? n : 0;
};
const str = (n: number | null | undefined) => (n == null ? "0" : String(Number(n)).replace(".", ","));
const daysOf = (s: string, fallback: string) => Math.max(1, Math.trunc(toNum(s)) || Math.trunc(toNum(fallback)) || 1);

export function dailyDose(r: RxRow): number {
  return DOSE_KEYS.reduce((s, [k]) => s + toNum(r[k]), 0);
}

/** SL = tổng liều mỗi ngày × số ngày, trừ khi bác sĩ sửa tay. */
export function autoQty(r: RxRow): string {
  return str(Math.round(dailyDose(r) * toNum(r.days) * 100) / 100);
}

/** Sửa một ô rồi tính lại SL; xoá trống ô SL thì quay về tự tính. */
export function patchRow(r: RxRow, patch: Partial<RxRow>): RxRow {
  const next = { ...r, ...patch };
  if ("qty" in patch) next.manual = patch.qty !== "";
  if (!next.manual && (!("qty" in patch) || patch.qty === "") && (dailyDose(next) > 0 || next.drugId)) next.qty = autoQty(next);
  return next;
}

const blank = (days: string): RxRow => ({
  key: rowKey(), drugId: "", name: "", strength: "", generic: "", unit: "", doseUnit: "", morning: "0", noon: "0", afternoon: "0", evening: "0",
  usage: "", days: days || DEFAULT_DAYS, qty: "0", manual: false, price: 0, route: "", instructions: "",
});

export function rowFromDrug(d: DrugMasterResponse, days: string): RxRow {
  return {
    ...blank(days), drugId: d.id, name: d.name_vi || d.generic_name || d.code, strength: d.strength ?? "", generic: d.generic_name ?? "",
    unit: d.unit ?? "", doseUnit: d.unit ?? "", price: Number(d.price ?? 0),
  };
}

export function rowOffCatalog(name: string, days: string): RxRow {
  return { ...blank(days), name };
}

export function rowFromItem(i: PrescriptionItemResponse): RxRow {
  return {
    key: rowKey(), drugId: i.drug_id ?? "", name: i.drug_name ?? "", strength: i.strength ?? "", generic: i.generic_name ?? "", unit: i.unit ?? "",
    doseUnit: i.dose_unit || i.unit || "", morning: str(i.morning_dose), noon: str(i.noon_dose), afternoon: str(i.afternoon_dose), evening: str(i.evening_dose),
    usage: i.cach_dung ?? "", days: String(i.duration_days), qty: str(i.quantity),
    // Đơn cũ chưa có cờ sửa tay: SL khác công thức coi như sửa tay để không bị tính đè
    manual: !!i.is_manual_quantity, price: Number(i.unit_price ?? 0), route: i.route ?? "", instructions: i.instructions ?? "",
  };
}

export function draftFrom(p: PrescriptionResponse): RxDraft {
  return {
    note: splitCancelNote(p.note).note,
    allergy: p.allergy_note ?? "",
    days: p.default_days ? String(p.default_days) : DEFAULT_DAYS,
    rows: p.items.map(rowFromItem).map((r) => (r.manual || autoQty(r) === r.qty ? r : { ...r, manual: true })),
  };
}

export function rowToItem(r: RxRow, defaultDays: string): SavePrescriptionItem {
  return {
    drug_id: r.drugId || null, drug_name: r.name.trim() || null, unit: r.unit.trim() || null, dose_unit: r.doseUnit.trim() || null,
    morning_dose: toNum(r.morning), noon_dose: toNum(r.noon), afternoon_dose: toNum(r.afternoon), evening_dose: toNum(r.evening),
    cach_dung: r.usage.trim() || null, route: r.route || null, duration_days: daysOf(r.days, defaultDays),
    quantity: toNum(r.qty), is_manual_quantity: r.manual, instructions: r.instructions || null,
  };
}

/** Nội dung để so "đã sửa hay chưa" (bỏ khoá hiển thị). */
export const draftKey = (d: RxDraft) =>
  JSON.stringify([d.note.trim(), d.allergy.trim(), toNum(d.days), d.rows.map((r) => rowToItem(r, d.days))]);

export function sameDrug(a: RxRow, b: RxRow) {
  return a.drugId ? a.drugId === b.drugId : !b.drugId && a.name.trim().toLowerCase() === b.name.trim().toLowerCase();
}

/** Ghép thuốc vào bảng, bỏ thuốc đã có. */
export function mergeRows(current: RxRow[], added: RxRow[]): { rows: RxRow[]; skipped: number } {
  const rows = [...current];
  let skipped = 0;
  for (const r of added) {
    if (rows.some((x) => sameDrug(x, r))) skipped++;
    else rows.push(r);
  }
  return { rows, skipped };
}

/** Lý do chưa ký được (phía client, server kiểm lại). */
export function signBlocker(p: PrescriptionResponse | undefined): string | null {
  if (!p || p.items.length === 0) return "Đơn thuốc chưa có thuốc nào";
  for (const i of p.items) {
    // Thuốc dùng khi cần / vật tư: không có liều theo buổi nhưng đã ghi Cách dùng thì vẫn ký được
    if ([i.morning_dose, i.noon_dose, i.afternoon_dose, i.evening_dose].reduce<number>((s, v) => s + Number(v ?? 0), 0) <= 0 && !(i.cach_dung ?? "").trim())
      return `Thuốc "${i.drug_name}" chưa nhập liều theo buổi hoặc Cách dùng`;
    if (!i.duration_days || i.duration_days <= 0) return `Thuốc "${i.drug_name}" chưa nhập số ngày dùng`;
    if (!i.quantity || i.quantity <= 0) return `Thuốc "${i.drug_name}" chưa nhập số lượng cấp phát`;
  }
  return null;
}
