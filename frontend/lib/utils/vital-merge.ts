// HIS-003: "bo sinh hieu hien hanh" cua 1 luot kham = voi MOI chi so, lay gia tri moi nhat
// (khac null) trong tat ca cac lan nhap/sua (CO, dieu duong, bac si). Khong liet ke tung lan do;
// ai sua gi xem o "Lịch sử chỉnh sửa".

import type { VitalSignsRequest, VitalSignsResponse } from "@/lib/api/types";

export const VITAL_FIELDS = [
  "temperature_c",
  "heart_rate_bpm",
  "respiratory_rate",
  "bp_systolic",
  "bp_diastolic",
  "spo2_percent",
  "height_cm",
  "weight_kg",
  "waist_cm",
  "glucose_mg_dl",
  "pain_scale",
] as const;

export type VitalField = (typeof VITAL_FIELDS)[number];

export interface MergedVitals {
  values: Partial<Record<VitalField, number>>;
  /** Lan cap nhat gan nhat (bat ky chi so nao) */
  updatedAt: string | null;
  updatedBy: string | null;
  /** So lan nhap/sua (de hien link lich su) */
  recordCount: number;
}

type VitalLike = Partial<VitalSignsResponse> & Record<string, unknown>;

export function mergeVitals(records: ReadonlyArray<object> | null | undefined): MergedVitals {
  const list = [...((records ?? []) as VitalLike[])].sort(
    (a, b) => new Date(String(b.created_at ?? 0)).getTime() - new Date(String(a.created_at ?? 0)).getTime(),
  );
  const values: Partial<Record<VitalField, number>> = {};
  for (const f of VITAL_FIELDS) {
    // Huyet ap: tam thu/tam truong lay cung 1 lan do de khong ghep lech cap.
    if (f === "bp_diastolic") continue;
    if (f === "bp_systolic") {
      const r = list.find((x) => typeof x.bp_systolic === "number" && typeof x.bp_diastolic === "number");
      if (r) {
        values.bp_systolic = r.bp_systolic as number;
        values.bp_diastolic = r.bp_diastolic as number;
      }
      continue;
    }
    const r = list.find((x) => typeof x[f] === "number" && !Number.isNaN(x[f]));
    if (r) values[f] = r[f] as number;
  }
  return {
    values,
    updatedAt: (list[0]?.created_at as string | undefined) ?? null,
    updatedBy: (list[0]?.recorded_by_name as string | undefined) ?? null,
    recordCount: list.length,
  };
}

/** Gia tri prefill cho form "Ghi sinh hiệu" = bo hien hanh (khong gom ghi chu cu). */
export function mergedToFormDefaults(m: MergedVitals): Partial<VitalSignsRequest> {
  return { ...m.values } as Partial<VitalSignsRequest>;
}
