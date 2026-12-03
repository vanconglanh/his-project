"use client";

import { forwardRef, useEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { Search } from "lucide-react";
import { useDebounce } from "@/lib/hooks/use-debounce";
import { useDrugSearch } from "@/lib/hooks/use-drugs";
import type { DrugMasterResponse } from "@/lib/api/drugs";
import { cn } from "@/lib/utils";
import { StockLabelBadge } from "@/components/domain/StockLabelBadge";

interface Props {
  onPick: (drug: DrugMasterResponse) => void;
  onManual: (name: string) => void;
  /** K-403: toa TPCN chỉ tìm TPCN, toa thuốc không lấy TPCN */
  rxKind?: "THUOC" | "TPCN";
}

/** Ô tìm thuốc ở dòng trống cuối bảng. Danh sách vẽ ra body để không bị bảng cuộn ngang che mất. */
export const RxDrugSearch = forwardRef<HTMLInputElement, Props>(function RxDrugSearch({ onPick, onManual, rxKind = "THUOC" }, ref) {
  const [q, setQ] = useState("");
  const [open, setOpen] = useState(false);
  const [active, setActive] = useState(0);
  const [pos, setPos] = useState<{ left: number; top: number; width: number; up: boolean } | null>(null);
  const box = useRef<HTMLDivElement>(null);
  const list = useRef<HTMLDivElement>(null);
  const term = useDebounce(q.trim(), 250);
  const { data, isFetching } = useDrugSearch(term, { item_type: rxKind === "TPCN" ? "TPCN" : "NOT_TPCN", with_stock: true });
  const drugs = term ? (data ?? []) : [];
  const show = open && q.trim().length > 0;
  const count = drugs.length + 1; // dòng cuối: thêm ngoài danh mục

  useEffect(() => {
    if (!show) return;
    const place = () => {
      const r = box.current?.getBoundingClientRect();
      if (!r) return;
      const width = Math.min(860, window.innerWidth - 32);
      const below = window.innerHeight - r.bottom > 300 || r.top < 300;
      setPos({ left: Math.max(16, Math.min(r.left, window.innerWidth - width - 16)), top: below ? r.bottom + 4 : r.top - 4, width, up: !below });
    };
    place();
    const outside = (e: MouseEvent) => {
      if (!box.current?.contains(e.target as Node) && !list.current?.contains(e.target as Node)) setOpen(false);
    };
    window.addEventListener("scroll", place, true);
    window.addEventListener("resize", place);
    document.addEventListener("mousedown", outside);
    return () => {
      window.removeEventListener("scroll", place, true);
      window.removeEventListener("resize", place);
      document.removeEventListener("mousedown", outside);
    };
  }, [show]);

  const reset = () => {
    setQ("");
    setOpen(false);
    setActive(0);
  };
  const choose = (i: number) => {
    if (i < drugs.length) onPick(drugs[i]);
    else onManual(q.trim());
    reset();
  };

  return (
    <div ref={box} className="relative w-full">
      <Search className="pointer-events-none absolute left-2.5 top-1/2 h-3.5 w-3.5 -translate-y-1/2 text-muted-foreground" aria-hidden="true" />
      <input
        ref={ref}
        role="combobox"
        aria-label="Tìm thuốc"
        aria-autocomplete="list"
        aria-expanded={show}
        aria-controls="rx-drug-list"
        data-testid="rx-drug-search"
        placeholder="Gõ mã, tên thuốc…"
        className="min-h-10 w-full rounded-[10px] border-2 border-primary bg-card pl-8 pr-2 text-sm outline-none"
        value={q}
        onChange={(e) => {
          setQ(e.target.value);
          setOpen(true);
          setActive(0);
        }}
        onFocus={() => setOpen(true)}
        onKeyDown={(e) => {
          if (!show) return;
          if (e.key === "ArrowDown") { e.preventDefault(); setActive((a) => Math.min(a + 1, count - 1)); }
          else if (e.key === "ArrowUp") { e.preventDefault(); setActive((a) => Math.max(a - 1, 0)); }
          // Chờ kết quả về mới nhận Enter, tránh chọn nhầm kết quả của từ khoá trước
          else if (e.key === "Enter" && term === q.trim() && !isFetching) { e.preventDefault(); choose(active); }
          else if (e.key === "Escape") setOpen(false);
        }}
      />
      {show && pos && createPortal(
        <div ref={list} id="rx-drug-list" role="listbox" style={{ left: pos.left, top: pos.top, width: pos.width, transform: pos.up ? "translateY(-100%)" : undefined }}
          className="fixed z-50 max-h-72 overflow-y-auto rounded-xl border bg-popover p-1.5 text-[13px] shadow-lg [font-family:var(--font-roboto),var(--font-sans)]">
          <div className="grid grid-cols-[90px_1.6fr_1.2fr_80px_1fr_56px_70px_120px] gap-2 px-2 py-1.5 text-xs text-muted-foreground">
            {["Mã", "Biệt dược", "Hoạt chất", "Hàm lượng", "Quy cách", "ĐVT", "Giá", "Tồn kho"].map((h) => <span key={h}>{h}</span>)}
          </div>
          {drugs.map((d, i) => (
            <button key={d.id} type="button" role="option" aria-selected={i === active} onMouseEnter={() => setActive(i)} onClick={() => choose(i)}
              className={cn("grid w-full grid-cols-[90px_1.6fr_1.2fr_80px_1fr_56px_70px_120px] gap-2 rounded-lg px-2 py-2 text-left", i === active && "bg-accent")}>
              <span className="break-all text-primary">{d.code}</span>
              <span className="font-medium">
                {d.name_vi || d.generic_name || d.code}
                {(d.is_psychotropic || d.is_narcotic) && <span className="ml-1 text-xs text-destructive">{d.is_narcotic ? "Gây nghiện" : "Hướng thần"}</span>}
              </span>
              <span>{d.generic_name}</span><span>{d.strength}</span>
              <span>{d.pack_desc || (d.pack_unit && (d.pack_factor ?? 1) > 1 ? `${d.pack_unit} ${d.pack_factor} ${d.unit}` : d.drug_category)}</span><span>{d.unit}</span>
              <span>{Number(d.price ?? 0).toLocaleString("vi-VN")}</span>
              {/* Thuốc hết vẫn kê được (K-402) — chỉ gắn nhãn */}
              <span><StockLabelBadge label={d.stock_label ?? "CHUA_RO"} qty={d.stock_on_hand} /></span>
            </button>
          ))}
          {drugs.length === 0 && <p className="px-2 py-2 text-muted-foreground">{isFetching || term !== q.trim() ? "Đang tìm…" : "Không tìm thấy thuốc trong danh mục"}</p>}
          <button type="button" role="option" aria-selected={active === drugs.length} onMouseEnter={() => setActive(drugs.length)} onClick={() => choose(drugs.length)}
            data-testid="rx-add-manual"
            className={cn("mt-1 w-full rounded-lg border-t px-2 py-2 text-left text-primary", active === drugs.length && "bg-accent")}>
            + Thêm “{q.trim()}” ngoài danh mục (Ngoài kho): nhập tay tên thuốc và số lượng
          </button>
        </div>,
        document.body,
      )}
    </div>
  );
});
