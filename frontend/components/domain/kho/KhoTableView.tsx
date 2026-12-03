"use client";

import type { KhoRow, KhoTable } from "@/lib/api/kho";
import { cn } from "@/lib/utils";

const nf = new Intl.NumberFormat("vi-VN", { maximumFractionDigits: 3 });

function fmt(v: string | number | null | undefined, numeric: boolean) {
  if (v === null || v === undefined || v === "") return "";
  if (numeric && typeof v === "number") return nf.format(v);
  return String(v);
}

interface Props {
  table: KhoTable;
  onRowClick?: (row: KhoRow) => void;
  emptyText?: string;
}

/** Bảng dữ liệu chung cho Báo cáo kho và danh sách thẻ Tổng quan kho. */
export function KhoTableView({ table, onRowClick, emptyText = "Không có dữ liệu." }: Props) {
  return (
    <div className="overflow-x-auto rounded-md border">
      <table className="w-full text-sm">
        <thead className="bg-muted/60">
          <tr>
            {table.columns.map((c) => (
              <th
                key={c.key}
                className={cn("px-3 py-2 font-medium whitespace-nowrap", c.numeric ? "text-right" : "text-left")}
              >
                {c.label}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {table.rows.length === 0 && (
            <tr>
              <td colSpan={table.columns.length} className="px-3 py-6 text-center text-muted-foreground">
                {emptyText}
              </td>
            </tr>
          )}
          {table.rows.map((r, i) => (
            <tr
              key={i}
              className={cn("border-t", onRowClick && "cursor-pointer hover:bg-muted/40")}
              onClick={onRowClick ? () => onRowClick(r) : undefined}
            >
              {table.columns.map((c) => (
                <td key={c.key} className={cn("px-3 py-2", c.numeric && "text-right tabular-nums")}>
                  {fmt(r[c.key], c.numeric)}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
        {table.totals && table.rows.length > 0 && (
          <tfoot>
            <tr className="border-t bg-muted/40 font-semibold">
              {table.columns.map((c) => (
                <td key={c.key} className={cn("px-3 py-2", c.numeric && "text-right tabular-nums")}>
                  {fmt(table.totals?.[c.key], c.numeric)}
                </td>
              ))}
            </tr>
          </tfoot>
        )}
      </table>
    </div>
  );
}
