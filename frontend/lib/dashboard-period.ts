// Giải quyết các preset kỳ -> from/to (yyyy-MM-dd) dùng chung cho dashboard.
import type { ResolvedPeriod } from "@/lib/hooks/use-dashboard";

export type PeriodPreset = "today" | "7d" | "30d" | "90d" | "month" | "custom";

export const PERIOD_OPTIONS: { value: PeriodPreset; label: string }[] = [
  { value: "today", label: "Hôm nay" },
  { value: "7d", label: "7 ngày" },
  { value: "30d", label: "30 ngày" },
  { value: "90d", label: "90 ngày" },
  { value: "month", label: "Tháng này" },
  { value: "custom", label: "Tùy chọn" },
];

function fmt(d: Date): string {
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, "0");
  const day = String(d.getDate()).padStart(2, "0");
  return `${y}-${m}-${day}`;
}

export function resolvePeriod(
  preset: PeriodPreset,
  custom?: { from?: string; to?: string }
): ResolvedPeriod {
  const today = new Date();
  const to = fmt(today);

  if (preset === "custom" && custom?.from && custom?.to) {
    return { key: `custom:${custom.from}:${custom.to}`, from: custom.from, to: custom.to };
  }
  if (preset === "today") {
    return { key: "today", from: to, to };
  }
  if (preset === "month") {
    const first = new Date(today.getFullYear(), today.getMonth(), 1);
    return { key: "month", from: fmt(first), to };
  }
  const days = preset === "7d" ? 7 : preset === "90d" ? 90 : 30;
  const from = new Date(today);
  from.setDate(from.getDate() - (days - 1));
  return { key: preset, from: fmt(from), to };
}
