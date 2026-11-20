"use client";

import { Activity, AlertTriangle, History, Pencil, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { formatVnTime } from "@/lib/utils/encounter-format";
import { GlucoseUnitToggle } from "@/components/domain/GlucoseUnitToggle";
import { useGlucoseUnitStore } from "@/lib/stores/glucose-unit-store";
import { formatGlucoseFromMgdl, type GlucoseUnit } from "@/lib/utils/glucose";
import type { MergedVitals } from "@/lib/utils/vital-merge";

export interface VitalSignsSummaryCardProps {
  /** HIS-003: bo sinh hieu hien hanh (gia tri moi nhat cua tung chi so, da gop). */
  merged: MergedVitals;
  /** Mo "Lịch sử chỉnh sửa" (ai nhap/sua gi, luc nao). */
  onViewHistory: () => void;
  /** "Ghi sinh hiệu" = sua/bo sung vao bo hien hanh. */
  onAddNew?: () => void;
}

interface VitalItem {
  label: string;
  value: string | null;
  abnormal: boolean;
}

/** Danh sach DAY DU chi so (thieu thi hien "—") de bac si thay het tren 1 man. */
export function buildVitalItems(v: MergedVitals["values"], glucoseUnit: GlucoseUnit): VitalItem[] {
  const { temperature_c: temp, heart_rate_bpm: hr, respiratory_rate: rr, bp_systolic: sys, bp_diastolic: dia,
    spo2_percent: spo2, height_cm: height, weight_kg: weight, waist_cm: waist, glucose_mg_dl: glucose,
    pain_scale: pain } = v;
  const bmi =
    height != null && weight != null && height > 0
      ? Math.round((weight / Math.pow(height / 100, 2)) * 10) / 10
      : null;
  return [
    { label: "Nhiệt độ", value: temp != null ? `${temp}°C` : null, abnormal: temp != null && temp > 38 },
    { label: "Mạch", value: hr != null ? `${hr} l/ph` : null, abnormal: hr != null && (hr < 50 || hr > 100) },
    {
      label: "Huyết áp",
      value: sys != null && dia != null ? `${sys}/${dia}` : null,
      abnormal: sys != null && dia != null && (sys > 140 || dia > 90),
    },
    { label: "Nhịp thở", value: rr != null ? `${rr} l/ph` : null, abnormal: rr != null && (rr < 12 || rr > 24) },
    { label: "SpO2", value: spo2 != null ? `${spo2}%` : null, abnormal: spo2 != null && spo2 < 95 },
    { label: "Chiều cao", value: height != null ? `${height} cm` : null, abnormal: false },
    { label: "Cân nặng", value: weight != null ? `${weight} kg` : null, abnormal: false },
    { label: "BMI", value: bmi != null ? `${bmi}` : null, abnormal: bmi != null && (bmi >= 25 || bmi < 18.5) },
    { label: "Vòng eo", value: waist != null ? `${waist} cm` : null, abnormal: false },
    {
      label: "Đường huyết",
      // Nguong so tren gia tri LUU mg/dL (>180 mg/dL ~ 10.0 mmol/L), doc lap don vi hien thi.
      value: glucose != null ? formatGlucoseFromMgdl(glucose, glucoseUnit) : null,
      abnormal: glucose != null && glucose > 180,
    },
    { label: "Đau", value: pain != null ? `${pain}/10` : null, abnormal: pain != null && pain >= 7 },
  ];
}

export function VitalSignsGrid({ merged }: { merged: MergedVitals }) {
  const glucoseUnit = useGlucoseUnitStore((s) => s.unit);
  const items = buildVitalItems(merged.values, glucoseUnit);
  return (
    <div className="grid grid-cols-2 gap-x-3 gap-y-2" data-testid="vital-current-set">
      {items.map((item) => (
        <div key={item.label}>
          <p className="text-xs text-muted-foreground">{item.label}</p>
          <p
            className={
              item.abnormal
                ? "text-sm font-semibold text-[color:var(--status-critical)] flex items-center gap-1"
                : "text-sm font-medium tabular-nums"
            }
          >
            {item.abnormal && (
              <AlertTriangle className="h-3.5 w-3.5 shrink-0" aria-label="Giá trị bất thường" />
            )}
            <span className={item.value ? "tabular-nums" : "text-muted-foreground"}>{item.value ?? "—"}</span>
          </p>
        </div>
      ))}
    </div>
  );
}

export function VitalSignsSummaryCard({ merged, onViewHistory, onAddNew }: VitalSignsSummaryCardProps) {
  const hasAny = Object.keys(merged.values).length > 0;
  const hasGlucose = merged.values.glucose_mg_dl != null;

  return (
    <Card>
      <CardHeader className="pb-2 pt-3 px-4">
        <CardTitle className="text-sm font-semibold flex items-center gap-1.5">
          <Activity className="h-4 w-4" aria-hidden="true" />
          Sinh hiệu
        </CardTitle>
      </CardHeader>
      <CardContent className="px-4 pb-3 space-y-3">
        {hasGlucose && (
          // BM-69: bộ chọn đơn vị đường huyết, đồng bộ với form nhập & lịch sử sinh hiệu
          <div className="flex justify-end">
            <GlucoseUnitToggle label="Đường huyết:" />
          </div>
        )}

        <VitalSignsGrid merged={merged} />

        {hasAny ? (
          <div className="flex flex-wrap items-center justify-between gap-1 text-xs text-muted-foreground">
            <span>
              Cập nhật {merged.updatedAt ? formatVnTime(merged.updatedAt) : ""}
              {merged.updatedBy ? ` — ${merged.updatedBy}` : ""}
            </span>
            <button
              type="button"
              onClick={onViewHistory}
              className="inline-flex items-center gap-1 text-primary hover:underline"
              data-testid="vital-history-link"
            >
              <History className="h-3.5 w-3.5" aria-hidden="true" />
              Lịch sử chỉnh sửa
            </button>
          </div>
        ) : (
          <p className="text-xs text-muted-foreground">Chưa có sinh hiệu.</p>
        )}

        {onAddNew && (
          <Button
            variant="outline"
            size="sm"
            className="w-full gap-1 min-h-[44px]"
            onClick={onAddNew}
            data-tour="enc-vital"
          >
            {hasAny ? <Pencil className="h-4 w-4" aria-hidden="true" /> : <Plus className="h-4 w-4" aria-hidden="true" />}
            Ghi sinh hiệu
          </Button>
        )}
      </CardContent>
    </Card>
  );
}
