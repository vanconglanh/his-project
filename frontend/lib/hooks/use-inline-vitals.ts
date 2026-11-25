"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { createVitalSign, updateVitalSign } from "@/lib/api/vital-signs";
import { encounterKeys } from "@/lib/hooks/use-encounters";
import { useVitalSigns, vitalKeys } from "@/lib/hooks/use-vital-signs";
import { getErrorMessage } from "@/lib/utils/errors";
import { parseBloodPressure, parseVitalNumber } from "@/lib/utils/emr-outpatient";
import { mgdlToMmol, mmolToMgdl, roundGlucose } from "@/lib/utils/glucose";
import { mergeVitals, mergedToFormDefaults, type MergedVitals } from "@/lib/utils/vital-merge";
import type { VitalSignsRequest } from "@/lib/api/types";

export type InlineVitalKey =
  | "heart_rate_bpm" | "temperature_c" | "bp" | "respiratory_rate" | "weight_kg" | "height_cm" | "waist_cm"
  | "spo2_percent" | "glucose" | "pain_scale";

/** Khoảng hợp lệ trùng form "Ghi sinh hiệu" (VitalSignsForm) và backend. */
const RANGE: Record<Exclude<InlineVitalKey, "bp" | "glucose">, [number, number, boolean]> = {
  heart_rate_bpm: [20, 250, true], temperature_c: [30, 45, false], respiratory_rate: [5, 60, true],
  weight_kg: [1, 300, false], height_cm: [30, 250, false], waist_cm: [20, 300, false],
  spo2_percent: [50, 100, true], pain_scale: [0, 10, true],
};

const show = (n: number | undefined) => (n === undefined ? "" : String(n).replace(".", ","));

export function vitalText(v: MergedVitals["values"], key: InlineVitalKey): string {
  if (key === "bp") return v.bp_systolic != null && v.bp_diastolic != null ? `${v.bp_systolic}/${v.bp_diastolic}` : "";
  if (key === "glucose") return v.glucose_mg_dl != null ? show(roundGlucose(mgdlToMmol(v.glucose_mg_dl), "mmol/L")) : "";
  return show(v[key]);
}

export function bmiText(v: MergedVitals["values"]): string {
  return v.weight_kg && v.height_cm ? (v.weight_kg / (v.height_cm / 100) ** 2).toFixed(1).replace(".", ",") : "";
}

/** Ngưỡng cảnh báo trùng thẻ Sinh hiệu (buildVitalItems). */
export function vitalAbnormal(v: MergedVitals["values"], key: InlineVitalKey | "bmi"): boolean {
  switch (key) {
    case "temperature_c": return (v.temperature_c ?? 0) > 38;
    case "heart_rate_bpm": return v.heart_rate_bpm != null && (v.heart_rate_bpm < 50 || v.heart_rate_bpm > 100);
    case "bp": return (v.bp_systolic ?? 0) > 140 || (v.bp_diastolic ?? 0) > 90;
    case "respiratory_rate": return v.respiratory_rate != null && (v.respiratory_rate < 12 || v.respiratory_rate > 24);
    case "spo2_percent": return v.spo2_percent != null && v.spo2_percent < 95;
    case "glucose": return (v.glucose_mg_dl ?? 0) > 180;
    case "pain_scale": return (v.pain_scale ?? 0) >= 7;
    case "bmi": {
      const bmi = v.weight_kg && v.height_cm ? v.weight_kg / (v.height_cm / 100) ** 2 : null;
      return bmi != null && (bmi >= 25 || bmi < 18.5);
    }
    default: return false;
  }
}

function parse(key: InlineVitalKey, raw: string): Partial<VitalSignsRequest> | string {
  if (key === "bp") {
    const bp = parseBloodPressure(raw);
    if (!bp) return "Nhập dạng 120/80";
    if (bp.sys < 50 || bp.sys > 260 || bp.dia < 30 || bp.dia > 180) return "Ngoài khoảng hợp lệ (50–260 / 30–180)";
    return { bp_systolic: bp.sys, bp_diastolic: bp.dia };
  }
  const n = parseVitalNumber(raw);
  if (n === null) return "Chỉ nhập số";
  if (key === "glucose") {
    const mg = Math.round(mmolToMgdl(n) * 100) / 100;
    return mg < 20 || mg > 800 ? "Ngoài khoảng hợp lệ (1,1–44,4)" : { glucose_mg_dl: mg };
  }
  const [min, max, int] = RANGE[key];
  if (int && !Number.isInteger(n)) return "Nhập số nguyên";
  if (n < min || n > max) return `Ngoài khoảng hợp lệ (${min}–${max})`;
  return { [key]: n };
}

/** Sinh hiệu nhập tại chỗ: mỗi ô lưu khi rời ô; các lần sửa trong phiên gộp vào một bản ghi của chính người nhập. */
export function useInlineVitals(encounterId: string, fallback: ReadonlyArray<object>, enabled: boolean) {
  const qc = useQueryClient();
  const { data: list, isSuccess } = useVitalSigns(enabled ? encounterId : "");
  const merged = useMemo(() => mergeVitals(list ?? fallback), [list, fallback]);
  const [drafts, setDrafts] = useState<Partial<Record<InlineVitalKey, string>>>({});
  const [errors, setErrors] = useState<Partial<Record<InlineVitalKey, string>>>({});
  const ownId = useRef<string | null>(null);
  const pending = useRef<Partial<VitalSignsRequest>>({});
  const chain = useRef<Promise<void>>(Promise.resolve());

  const mergedRef = useRef(merged);
  // Bản ghi mới nhất: chỉ sửa tiếp bản của mình khi chưa ai nhập bản mới hơn (không thì số vừa sửa bị bản mới che)
  const latestIdRef = useRef<string | null>(null);
  useEffect(() => {
    mergedRef.current = merged;
    // Số vừa lưu chỉ thôi giữ khi danh sách tải lại đã có nó, để lần lưu kế tiếp không ghi đè bằng số cũ
    for (const k of Object.keys(pending.current) as (keyof MergedVitals["values"])[]) {
      if (merged.values[k] === pending.current[k as keyof VitalSignsRequest]) delete pending.current[k as keyof VitalSignsRequest];
    }
    latestIdRef.current = [...(list ?? [])].sort((a, b) => b.created_at.localeCompare(a.created_at))[0]?.id ?? null;
  }, [merged, list]);

  const setDraft = useCallback((key: InlineVitalKey, raw: string) => {
    setDrafts((d) => ({ ...d, [key]: raw }));
    setErrors((e) => ({ ...e, [key]: undefined }));
  }, []);

  const drop = useCallback((key: InlineVitalKey) => setDrafts((d) => {
    const next = { ...d };
    delete next[key];
    return next;
  }), []);

  const commit = useCallback((key: InlineVitalKey, raw: string) => {
    // Để trống thì trả lại giá trị đang có (không xoá số đã đo)
    if (!raw.trim() || raw.trim() === vitalText(mergedRef.current.values, key)) {
      drop(key);
      setErrors((e) => ({ ...e, [key]: undefined }));
      return;
    }
    const patch = parse(key, raw);
    if (typeof patch === "string") {
      setErrors((e) => ({ ...e, [key]: patch }));
      return;
    }
    pending.current = { ...pending.current, ...patch };
    chain.current = chain.current.then(async () => {
      const body = { ...mergedToFormDefaults(mergedRef.current), ...pending.current } as VitalSignsRequest;
      try {
        if (ownId.current && ownId.current === latestIdRef.current) await updateVitalSign(ownId.current, body);
        else ownId.current = ((await createVitalSign(encounterId, body)) as { id?: string } | undefined)?.id ?? null;
        await Promise.all([
          qc.invalidateQueries({ queryKey: vitalKeys.list(encounterId) }),
          qc.invalidateQueries({ queryKey: vitalKeys.latest(encounterId) }),
          qc.invalidateQueries({ queryKey: ["vital-signs", "history"] }),
          qc.invalidateQueries({ queryKey: encounterKeys.detail(encounterId) }),
        ]);
        drop(key);
      } catch (err) {
        for (const k of Object.keys(patch) as (keyof VitalSignsRequest)[]) delete pending.current[k];
        toast.error(getErrorMessage(err) || "Lưu sinh hiệu thất bại");
        setErrors((e) => ({ ...e, [key]: "Chưa lưu được" }));
      }
    });
  }, [drop, encounterId, qc]);

  return { merged, drafts, errors, setDraft, commit, ready: isSuccess };
}

export type InlineVitals = ReturnType<typeof useInlineVitals>;
