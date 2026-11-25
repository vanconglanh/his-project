import type { PrescriptionItemResponse, PrescriptionResponse } from "@/lib/api/prescriptions";

const num = (v: number) => v.toLocaleString("vi-VN", { maximumFractionDigits: 2, useGrouping: false });
const numbers = (s: string) => new Set((s.match(/\d+(?:[.,]\d+)?/g) ?? []).map((x) => x.replace(",", ".")));

function usage(d: PrescriptionItemResponse): string {
  const doses = (
    [["sáng", d.morning_dose], ["trưa", d.noon_dose], ["chiều", d.afternoon_dose], ["tối", d.evening_dose]] as const
  )
    .filter(([, v]) => (v ?? 0) > 0)
    .map(([label, v]) => `${label} ${num(Number(v))}`);
  const parts = doses.length > 0
    ? [doses.join(" - "), d.cach_dung, d.instructions]
    : [d.dosage, d.frequency, d.cach_dung, d.instructions];
  const seen = new Set<string>();
  return parts
    .map((p) => (p ?? "").trim())
    .filter((p) => p && !seen.has(p.toLowerCase()) && !!seen.add(p.toLowerCase()))
    .join(", ");
}

/**
 * Mục 5 "Đã xử trí": mọi đơn đã ký của lượt khám (trừ nháp, đã huỷ), mỗi thuốc một dòng.
 * Cùng quy tắc với OutpatientPrintRules.PrescribedTreatment (bản in).
 */
export function prescribedTreatment(prescriptions: PrescriptionResponse[]): string {
  return prescriptions
    .filter((p) => p.status !== "DRAFT" && p.status !== "CANCELLED")
    .sort((a, b) => a.created_at.localeCompare(b.created_at))
    .flatMap((p) => p.items)
    .map((d, i) => {
      const strength = (d.strength ?? "").trim();
      const inName = numbers(d.drug_name ?? "");
      const name = strength && ![...numbers(strength)].every((n) => inName.has(n)) ? `${d.drug_name} ${strength}` : d.drug_name;
      return `${i + 1}. ` + [name, `${num(Number(d.quantity))} ${d.unit ?? ""}`.trim(), usage(d)].filter(Boolean).join(", ");
    })
    .join("\n");
}
