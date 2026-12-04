"use client";

import { Input } from "@/components/ui/input";
import { Badge } from "@/components/ui/badge";
import { Lock } from "lucide-react";
import { format, parseISO } from "date-fns";
import type { DispenseLineOptions, DispenseLotPick } from "@/lib/api/pharmacy-dispensing";
import { cn } from "@/lib/utils";

/** Khởi tạo lựa chọn lô theo gợi ý của server (hết hạn sớm nhất trước). */
export function initialPicks(lines: DispenseLineOptions[]): Record<string, Record<string, number>> {
  return Object.fromEntries(lines.map((l) => [l.prescription_item_id, Object.fromEntries(l.suggested_picks.map((p) => [p.stock_id, p.quantity]))]));
}

/** Kiểm tra nhanh phía FE (server vẫn chặn lại): tổng theo lô phải bằng số lượng kê, không chọn lô bị khoá. */
export function lineError(line: DispenseLineOptions, picks: Record<string, number> | undefined): string | null {
  if (line.charge_status === "NO_CHARGE" || line.off_catalog) return null;
  const total = Object.values(picks ?? {}).reduce((a, b) => a + (Number(b) || 0), 0);
  if (line.lots.some((l) => l.locked && (picks?.[l.stock_id] ?? 0) > 0)) return "Có lô bị khoá đang được chọn";
  if (total !== line.quantity) return `Tổng theo lô ${total}/${line.quantity}`;
  return null;
}

export function toBatchPicks(line: DispenseLineOptions, picks: Record<string, number> | undefined): DispenseLotPick[] {
  return line.lots
    .filter((l) => (picks?.[l.stock_id] ?? 0) > 0)
    .map((l) => ({ stock_id: l.stock_id, batch_no: l.batch_no, quantity: Number(picks![l.stock_id]) }));
}

interface Props {
  lines: DispenseLineOptions[];
  picks: Record<string, Record<string, number>>;
  onChange: (itemId: string, stockId: string, qty: number) => void;
}

/** K-406: chọn lô mỗi dòng; gợi ý lô hết hạn sớm nhất; lô quá hạn bị khoá kèm lý do. */
export function DispenseLotPicker({ lines, picks, onChange }: Props) {
  return (
    <div className="space-y-3" data-testid="dispense-lot-picker">
      {lines.map((line) => {
        const err = lineError(line, picks[line.prescription_item_id]);
        return (
          <div key={line.prescription_item_id} className="rounded-md border">
            <div className="flex items-center justify-between gap-2 border-b bg-muted/40 px-3 py-2 text-sm">
              <span className="font-medium">{line.drug_name}</span>
              <span className="flex items-center gap-1">
                {line.charge_status === "NO_CHARGE" && <Badge variant="outline" className="text-xs">Không thu · không phát</Badge>}
                {line.off_catalog && <Badge variant="outline" className="text-xs">Ngoài kho</Badge>}
                <Badge variant="outline">{line.quantity} {line.unit}</Badge>
              </span>
            </div>
            {line.charge_status === "NO_CHARGE" || line.off_catalog ? null : line.lots.length === 0 ? (
              <p className="px-3 py-2 text-sm text-destructive">Kho chi nhánh không còn lô nào của thuốc này.</p>
            ) : (
              <table className="w-full text-sm">
                <thead className="text-xs text-muted-foreground">
                  <tr><th className="px-3 py-1 text-left">Lô</th><th className="text-left">HSD</th><th className="text-right">Tồn</th><th className="px-3 text-right">SL phát</th></tr>
                </thead>
                <tbody>
                  {line.lots.map((lot, i) => (
                    <tr key={lot.stock_id} className={cn(lot.locked && "text-muted-foreground")}>
                      <td className="px-3 py-1">
                        {lot.batch_no}
                        {i === 0 && !lot.locked && <span className="ml-1 text-xs text-primary">(hết hạn sớm nhất)</span>}
                        {lot.locked && <p className="flex items-center gap-1 text-xs text-destructive"><Lock className="h-3 w-3" aria-hidden="true" />{lot.lock_reason}</p>}
                      </td>
                      <td>{format(parseISO(lot.expiry_date), "dd/MM/yyyy")}</td>
                      <td className="text-right">{lot.available}</td>
                      <td className="px-3 py-1 text-right">
                        <Input type="number" min={0} max={lot.available} disabled={lot.locked} aria-label={`Số lượng phát lô ${lot.batch_no}`}
                          className="ml-auto h-8 w-20 text-right"
                          value={picks[line.prescription_item_id]?.[lot.stock_id] ?? 0}
                          onChange={(e) => onChange(line.prescription_item_id, lot.stock_id, Math.max(0, Math.min(lot.available, Number(e.target.value) || 0)))} />
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
            {err && <p className="px-3 pb-2 text-xs text-destructive">{err}</p>}
            {line.shortage > 0 && <p className="px-3 pb-2 text-xs text-destructive">Thiếu {line.shortage} {line.unit} so với số lượng kê.</p>}
          </div>
        );
      })}
    </div>
  );
}
