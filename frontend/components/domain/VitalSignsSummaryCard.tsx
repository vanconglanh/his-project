"use client";

import { Activity, AlertTriangle, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/EmptyState";
import { formatVnTime } from "@/lib/utils/encounter-format";
import { GlucoseUnitToggle } from "@/components/domain/GlucoseUnitToggle";
import { useGlucoseUnitStore } from "@/lib/stores/glucose-unit-store";
import { formatGlucoseFromMgdl, type GlucoseUnit } from "@/lib/utils/glucose";

export interface VitalSignsSummaryCardProps {
  vital?: Record<string, unknown> | null;
  measuredAt?: string | null;
  onViewAll: () => void;
  onAddNew?: () => void;
}

interface VitalItem {
  label: string;
  value: string;
  abnormal: boolean;
}

function num(v: unknown): number | null {
  return typeof v === "number" && !Number.isNaN(v) ? v : null;
}

function buildItems(vital: Record<string, unknown>, glucoseUnit: GlucoseUnit): VitalItem[] {
  const temp = num(vital.temperature_c);
  const hr = num(vital.heart_rate_bpm);
  const sys = num(vital.bp_systolic);
  const dia = num(vital.bp_diastolic);
  const spo2 = num(vital.spo2_percent);
  const weight = num(vital.weight_kg);
  const height = num(vital.height_cm);
  const glucose = num(vital.glucose_mg_dl);

  const items: VitalItem[] = [];
  if (temp != null) items.push({ label: "Nhiệt độ", value: `${temp}°C`, abnormal: temp > 38 });
  if (hr != null) items.push({ label: "Mạch", value: `${hr} l/ph`, abnormal: hr < 50 || hr > 100 });
  if (sys != null && dia != null)
    items.push({ label: "Huyết áp", value: `${sys}/${dia}`, abnormal: sys > 140 || dia > 90 });
  if (spo2 != null) items.push({ label: "SpO2", value: `${spo2}%`, abnormal: spo2 < 95 });
  // HIS-003: bac si can thay Chieu cao da nhap ngay tren the tom tat
  if (height != null) items.push({ label: "Chiều cao", value: `${height} cm`, abnormal: false });
  if (weight != null) items.push({ label: "Cân nặng", value: `${weight} kg`, abnormal: false });
  if (height != null && weight != null && height > 0) {
    const bmi = Math.round((weight / Math.pow(height / 100, 2)) * 10) / 10;
    items.push({ label: "BMI", value: `${bmi}`, abnormal: bmi >= 25 || bmi < 18.5 });
  }
  if (glucose != null)
    // Ngưỡng bất thường so trên giá trị LƯU mg/dL (>180 mg/dL ≈ 10.0 mmol/L),
    // độc lập đơn vị hiển thị để không lệch khi đổi đơn vị.
    items.push({
      label: "Đường huyết",
      value: formatGlucoseFromMgdl(glucose, glucoseUnit),
      abnormal: glucose > 180,
    });
  return items;
}

export function VitalSignsSummaryCard({
  vital,
  measuredAt,
  onViewAll,
  onAddNew,
}: VitalSignsSummaryCardProps) {
  const glucoseUnit = useGlucoseUnitStore((s) => s.unit);
  const items = vital ? buildItems(vital, glucoseUnit) : [];
  const hasGlucose = vital != null && typeof vital.glucose_mg_dl === "number";

  return (
    <Card>
      <CardHeader className="pb-2 pt-3 px-4">
        <CardTitle className="text-sm font-semibold flex items-center justify-between gap-2">
          <span className="flex items-center gap-1.5">
            <Activity className="h-4 w-4" aria-hidden="true" />
            Sinh hiệu
          </span>
          <Button variant="ghost" size="sm" className="h-7 text-xs" onClick={onViewAll}>
            Xem tất cả
          </Button>
        </CardTitle>
      </CardHeader>
      <CardContent className="px-4 pb-3 space-y-3">
        {hasGlucose && (
          // BM-69: bộ chọn đơn vị đường huyết, đồng bộ với form nhập & nhật ký sinh hiệu
          <div className="flex justify-end">
            <GlucoseUnitToggle label="Đường huyết:" />
          </div>
        )}
        {items.length === 0 ? (
          // BM-78: EmptyState action button không có data-tour → tour không bắt được;
          // tách action ra ngoài để gắn data-tour="enc-vital" cho cả 2 trạng thái (có/chưa có sinh hiệu)
          <div>
            <EmptyState
              variant="generic"
              title="Chưa có sinh hiệu"
              description="Ghi sinh hiệu để theo dõi trong suốt ca khám."
              className="py-6"
            />
            {onAddNew && (
              <Button
                variant="outline"
                size="sm"
                className="w-full gap-1 min-h-[44px]"
                onClick={onAddNew}
                data-tour="enc-vital"
              >
                <Plus className="h-4 w-4" aria-hidden="true" />
                Ghi sinh hiệu
              </Button>
            )}
          </div>
        ) : (
          <>
            <div className="grid grid-cols-2 gap-2">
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
                      <AlertTriangle
                        className="h-3.5 w-3.5 shrink-0"
                        aria-label="Giá trị bất thường"
                      />
                    )}
                    <span className="tabular-nums">{item.value}</span>
                  </p>
                </div>
              ))}
            </div>
            {measuredAt && (
              <p className="text-xs text-muted-foreground">Đo lúc {formatVnTime(measuredAt)}</p>
            )}
            {onAddNew && (
              <Button
                variant="outline"
                size="sm"
                className="w-full gap-1 min-h-[44px]"
                onClick={onAddNew}
                data-tour="enc-vital"
              >
                <Plus className="h-4 w-4" aria-hidden="true" />
                Ghi sinh hiệu
              </Button>
            )}
          </>
        )}
      </CardContent>
    </Card>
  );
}
