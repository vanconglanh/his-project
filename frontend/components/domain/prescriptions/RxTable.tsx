"use client";

import { useRef, useState } from "react";
import { Copy, FileText, Plus, Trash2, X } from "lucide-react";
import { Checkbox } from "@/components/ui/checkbox";
import type { DrugMasterResponse } from "@/lib/api/drugs";
import { autoQty, DOSE_KEYS, dailyDose, patchRow, rowFromDrug, rowOffCatalog, toNum, type RxRow } from "@/lib/utils/rx-draft";
import { cn } from "@/lib/utils";
import { RxDrugSearch } from "./RxDrugSearch";
import { StockLabelBadge } from "@/components/domain/StockLabelBadge";

const VIGA = "[font-family:var(--font-viga)]";
const CELL = "min-h-10 w-full min-w-0 rounded-[10px] border bg-card px-1.5 text-sm outline-none focus-visible:border-primary disabled:bg-muted/60 disabled:text-muted-foreground";
const NUM = cn(CELL, VIGA, "text-primary");
const RO = cn(VIGA, "flex min-h-10 items-center rounded-[10px] border bg-muted/60 px-1 text-[12.5px] text-primary");
const BTN = "inline-flex min-h-9 items-center gap-1.5 rounded-lg border bg-card px-3 text-[13px] font-medium hover:bg-accent disabled:pointer-events-none disabled:opacity-50";
const UNITS = ["Viên", "Gói", "Ống", "Lọ", "ml", "Đơn vị", "Giọt", "Nhát xịt", "mg"];
const money = (n: number) => Math.round(n).toLocaleString("vi-VN");

interface Props {
  rows: RxRow[];
  days: string;
  editable: boolean;
  usages: string[];
  onRows: (rows: RxRow[]) => void;
  onNewRx?: () => void;
  onCopyLatest: () => void;
  copying: boolean;
  footer?: React.ReactNode;
  rxKind?: "THUOC" | "TPCN";
}

export function RxTable({ rows, days, editable, usages, onRows, onNewRx, onCopyLatest, copying, footer, rxKind }: Props) {
  const search = useRef<HTMLInputElement>(null);
  const [picked, setPicked] = useState<ReadonlySet<string>>(new Set());
  const selected = rows.filter((r) => picked.has(r.key));
  const total = rows.reduce((s, r) => s + toNum(r.qty) * r.price, 0);

  const patch = (key: string, p: Partial<RxRow>) => onRows(rows.map((r) => (r.key === key ? patchRow(r, p) : r)));
  const toggle = (key: string) => setPicked((s) => {
    const n = new Set(s);
    if (!n.delete(key)) n.add(key);
    return n;
  });
  const add = (r: RxRow) => onRows([...rows, r]);
  const num = (r: RxRow, k: "morning" | "noon" | "afternoon" | "evening" | "days" | "qty", label: string) => (
    <input aria-label={`${label}: ${r.name}`} inputMode="decimal" disabled={!editable} value={r[k]} className={cn(NUM, k !== "days" && k !== "qty" && "text-center")}
      onFocus={(e) => e.target.select()} onChange={(e) => patch(r.key, { [k]: e.target.value.replace(/[^\d.,]/g, "") })} />
  );

  return (
    <section className="rounded-2xl border bg-card px-5 py-4 [font-family:var(--font-roboto),var(--font-sans)]" data-testid="rx-table">
      <div className="mb-2 flex flex-wrap items-center gap-2">
        <h3 className="text-base font-extrabold text-primary [font-family:var(--font-nunito)]">Thuốc xử trí</h3>
        <span className="rounded-full bg-[#EAEDEE] px-2.5 py-0.5 text-xs text-neutral-700">{rows.length} thuốc</span>
        <div className="ml-auto flex flex-wrap gap-1.5">
          <button type="button" className={BTN} disabled={!editable} onClick={() => search.current?.focus()}><Plus className="h-4 w-4 text-primary" aria-hidden="true" />Thêm</button>
          <button type="button" className={BTN} disabled={!onNewRx} onClick={onNewRx} data-testid="rx-new"><FileText className="h-4 w-4 text-primary" aria-hidden="true" />Toa mới</button>
          <button type="button" className={BTN} disabled={!editable || copying} onClick={onCopyLatest} data-testid="rx-copy-latest"><Copy className="h-4 w-4 text-primary" aria-hidden="true" />Toa gần nhất</button>
          <button type="button" disabled={!editable || selected.length === 0} data-testid="rx-delete-selected"
            className={cn(BTN, "border-[#F86F6F] bg-[#FFE9E9] text-[#AF0000] hover:bg-[#ffdada]")}
            onClick={() => { onRows(rows.filter((r) => !picked.has(r.key))); setPicked(new Set()); }}>
            <Trash2 className="h-4 w-4" aria-hidden="true" />Xoá đã chọn
          </button>
        </div>
      </div>

      <div className="overflow-x-auto">
        <table className="w-full min-w-[780px] table-fixed text-sm">
          <thead>
            <tr className="border-b text-left text-xs text-muted-foreground [&>th]:px-0.5 [&>th]:py-2 [&>th]:font-normal">
              <th className="w-6">#</th>
              <th className="w-7"><Checkbox aria-label="Chọn tất cả thuốc" disabled={!editable || rows.length === 0} checked={rows.length > 0 && selected.length === rows.length}
                onCheckedChange={(c) => setPicked(c ? new Set(rows.map((r) => r.key)) : new Set())} /></th>
              <th>Thuốc</th>
              {DOSE_KEYS.map(([k, l]) => <th key={k} className="w-10 !text-center">{l}</th>)}
              <th className="w-15">ĐV dùng</th><th className="w-24 2xl:w-36">Cách dùng</th><th className="w-14">TG dùng</th><th className="w-13">SL</th>
              <th className="w-19">Đơn giá</th><th className="w-22">Thành tiền</th><th className="w-8"><span className="sr-only">Xoá</span></th>
            </tr>
          </thead>
          <tbody className="[&>tr]:border-b [&>tr>td]:px-0.5 [&>tr>td]:py-2">
            {rows.map((r, i) => (
              <tr key={r.key} data-testid="rx-row">
                <td className="text-muted-foreground">{i + 1}</td>
                <td><Checkbox aria-label={`Chọn ${r.name}`} disabled={!editable} checked={picked.has(r.key)} onCheckedChange={() => toggle(r.key)} /></td>
                <td className="break-words pr-1.5">
                  {r.drugId ? (
                    <>
                      <p className="font-medium">{r.name}{r.strength && !r.name.replace(/\s/g, "").toLowerCase().includes(r.strength.replace(/\s/g, "").toLowerCase()) ? ` ${r.strength}` : ""}</p>
                      <p className="text-xs text-muted-foreground">{[r.generic, r.unit].filter(Boolean).join(" · ")}</p>
                    </>
                  ) : (
                    <>
                      <input aria-label="Tên thuốc ngoài danh mục" disabled={!editable} maxLength={255} value={r.name} className={CELL} onChange={(e) => patch(r.key, { name: e.target.value })} />
                      <p className="mt-0.5"><StockLabelBadge label="NGOAI_KHO" /></p>
                    </>
                  )}
                  {r.instructions && <p className="text-xs text-muted-foreground">{r.instructions}</p>}
                </td>
                {DOSE_KEYS.map(([k, l]) => <td key={k}>{num(r, k, l)}</td>)}
                <td><input aria-label={`Đơn vị dùng: ${r.name}`} list="rx-units" maxLength={r.drugId ? 50 : 20} disabled={!editable} value={r.doseUnit} className={CELL} onChange={(e) => patch(r.key, { doseUnit: e.target.value })} /></td>
                <td><input aria-label={`Cách dùng: ${r.name}`} list="rx-usages" maxLength={100} disabled={!editable} value={r.usage} className={CELL} onChange={(e) => patch(r.key, { usage: e.target.value })} /></td>
                <td>{num(r, "days", "TG dùng")}</td>
                <td>
                  {num(r, "qty", "Số lượng")}
                  {dailyDose(r) > 0 && toNum(r.qty) !== toNum(autoQty(r)) && (
                    <p className="mt-0.5 text-[10.5px] leading-tight text-amber-700 dark:text-amber-400" data-testid="rx-qty-warning" title={`Tổng liều × số ngày = ${autoQty(r)}. Vẫn lưu và in được.`}>≠ {autoQty(r)}</p>
                  )}
                </td>
                <td><span className={RO}>{money(r.price)}</span></td>
                <td><span className={RO}>{money(toNum(r.qty) * r.price)}</span></td>
                <td>{editable && <button type="button" aria-label={`Xoá ${r.name}`} className="rounded p-1.5 text-muted-foreground hover:bg-accent hover:text-foreground" onClick={() => onRows(rows.filter((x) => x.key !== r.key))}><X className="h-4 w-4" aria-hidden="true" /></button>}</td>
              </tr>
            ))}
            {editable && (
              <tr>
                <td className="text-muted-foreground">{rows.length + 1}</td>
                <td />
                <td><RxDrugSearch ref={search} rxKind={rxKind} onPick={(d: DrugMasterResponse) => add(rowFromDrug(d, days))} onManual={(name) => add(rowOffCatalog(name, days))} /></td>
                {DOSE_KEYS.map(([k]) => <td key={k}><span className={cn(RO, "justify-center text-muted-foreground")}>0</span></td>)}
                <td><span className={RO} /></td><td><span className={RO} /></td>
                <td><span className={cn(RO, "text-muted-foreground")}>{days}</span></td>
                {[0, 1, 2].map((x) => <td key={x}><span className={cn(RO, "text-muted-foreground")}>0</span></td>)}
                <td />
              </tr>
            )}
          </tbody>
        </table>
        <datalist id="rx-units">{UNITS.map((u) => <option key={u} value={u} />)}</datalist>
        <datalist id="rx-usages">{usages.map((u) => <option key={u} value={u} />)}</datalist>
      </div>

      {rows.some((r) => dailyDose(r) > 0 && toNum(r.qty) !== toNum(autoQty(r))) && (
        <p className="mt-2 text-xs text-amber-700 dark:text-amber-400" data-testid="rx-qty-note">
          {rows.filter((r) => dailyDose(r) > 0 && toNum(r.qty) !== toNum(autoQty(r))).map((r) => `${r.name}: SL ${r.qty || 0}, tổng liều × số ngày = ${autoQty(r)}`).join(" · ")}. Vẫn lưu và in được.
        </p>
      )}
      <div className="mt-3 flex flex-wrap items-center gap-2 text-[13px] text-muted-foreground">
        <span>Tổng {rows.length} thuốc</span>
        <span className="ml-auto">Tổng tiền <b className={cn("text-lg font-normal text-primary", VIGA)}>{money(total)}</b> đ</span>
      </div>
      {footer}
    </section>
  );
}
