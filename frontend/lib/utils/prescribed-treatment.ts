import type { PrescriptionItemResponse, PrescriptionResponse } from "@/lib/api/prescriptions";

const num = (v: number) => v.toLocaleString("vi-VN", { maximumFractionDigits: 2, useGrouping: false });
const numbers = (s: string) => new Set((s.match(/\d+(?:[.,]\d+)?/g) ?? []).map((x) => x.replace(",", ".")));
const lowerFirst = (s: string) => s.charAt(0).toLowerCase() + s.slice(1);

/** Một dòng "tên hàm lượng × tổng liều đơn vị/ngày, cách dùng". Đơn cũ không có liều theo buổi: giữ số lượng + liều dạng chữ. */
function line(d: PrescriptionItemResponse): string {
  const strength = (d.strength ?? "").trim();
  const base = (d.drug_name ?? "").trim();
  const inName = numbers(base);
  // Tên thuốc thường đã kèm hàm lượng -> không lặp lại
  const name = strength && ![...numbers(strength)].every((n) => inName.has(n)) ? `${base} ${strength}` : base;
  const unit = (d.dose_unit || d.unit || "").trim().toLowerCase();
  const daily = [d.morning_dose, d.noon_dose, d.afternoon_dose, d.evening_dose].reduce<number>((s, v) => s + Number(v ?? 0), 0);
  const freeDose = /^\s*0(-0)+\s*$/.test(d.dosage ?? "") ? "" : d.dosage;
  const parts = daily > 0
    ? [`${name} × ${num(daily)} ${unit}`.trimEnd() + "/ngày", lowerFirst((d.cach_dung ?? "").trim()), d.instructions]
    : [name, Number(d.quantity) > 0 ? `${num(Number(d.quantity))} ${unit}`.trim() : "", freeDose, d.frequency, d.cach_dung, d.instructions];
  const seen = new Set<string>();
  return parts
    .map((p) => (p ?? "").trim())
    .filter((p) => p && !seen.has(p.toLowerCase()) && !!seen.add(p.toLowerCase()))
    .join(", ");
}

/**
 * Mục "Đã xử trí": thuốc của mọi toa đã lưu trong lượt khám (trừ toa đã huỷ), mỗi thuốc một dòng.
 * Cùng quy tắc với OutpatientPrintRules.PrescribedTreatment (bản in).
 */
export function prescribedTreatment(prescriptions: PrescriptionResponse[]): string {
  return prescriptions
    .filter((p) => p.status !== "CANCELLED")
    .sort((a, b) => a.created_at.localeCompare(b.created_at) || a.id.localeCompare(b.id))
    .flatMap((p) => p.items)
    .map(line)
    .filter(Boolean)
    .join("\n");
}
