import { cn } from "@/lib/utils";
import type { StockLabel } from "@/lib/api/drugs";

/** K-401/K-402/K-404: nhãn tình trạng kho của mặt hàng. */
export const STOCK_LABEL_TEXT: Record<StockLabel, string> = {
  CO_TRONG_KHO: "Có trong kho",
  SAP_HET: "Sắp hết",
  HET_HANG: "Hết hàng",
  CHUA_RO: "Chưa rõ tồn",
  NGOAI_KHO: "Ngoài kho",
};

const TONE: Record<StockLabel, string> = {
  CO_TRONG_KHO: "bg-emerald-50 text-emerald-700 border-emerald-200",
  SAP_HET: "bg-amber-50 text-amber-700 border-amber-200",
  HET_HANG: "bg-red-50 text-red-700 border-red-200",
  CHUA_RO: "bg-muted text-muted-foreground border-border",
  NGOAI_KHO: "bg-slate-100 text-slate-700 border-slate-300",
};

export function StockLabelBadge({ label, qty, className }: { label?: StockLabel | null; qty?: number | null; className?: string }) {
  if (!label) return null;
  return (
    <span className={cn("inline-flex items-center gap-1 whitespace-nowrap rounded-full border px-2 py-0.5 text-[11px] font-medium", TONE[label], className)} data-testid="stock-label">
      {STOCK_LABEL_TEXT[label]}
      {qty != null && label !== "NGOAI_KHO" && label !== "CHUA_RO" && <span className="opacity-80">· {Number(qty).toLocaleString("vi-VN")}</span>}
    </span>
  );
}
