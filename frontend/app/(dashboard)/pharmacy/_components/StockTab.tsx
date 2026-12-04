"use client";

// Figma "2. Kho" 06.1 Tồn kho (K-401 phần đọc) + Lark HIS-051 (tìm tên/mã/hoạt chất), HIS-052 (SL nhập/xuất theo khoảng ngày).
// Không sửa tồn trực tiếp tại đây; chỉnh tồn bằng phiếu điều chỉnh.

import { useMemo, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { AlertTriangle, CalendarClock, PackageMinus, Search } from "lucide-react";
import { useKhoStock } from "@/lib/hooks/use-kho";
import type { KhoStockRow, KhoStockStatus } from "@/lib/api/kho";
import { WarehouseSelect } from "@/components/domain/kho/WarehouseSelect";
import { Input } from "@/components/ui/input";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { Badge } from "@/components/ui/badge";
import { Skeleton } from "@/components/ui/skeleton";
import { cn } from "@/lib/utils";

const ITEM_TYPES: Record<string, string> = { THUOC: "Thuốc", TPCN: "TPCN", VATTU: "Vật tư y tế" };
const STATUS_LABEL: Record<KhoStockRow["status"], { text: string; cls: string }> = {
  QUA_HAN: { text: "Quá hạn", cls: "bg-red-100 text-red-700" },
  HET_HANG: { text: "Hết hàng", cls: "bg-slate-200 text-slate-700" },
  SAP_HET_HAN: { text: "Sắp hết hạn", cls: "bg-amber-100 text-amber-800" },
  TON_THAP: { text: "Sắp hết", cls: "bg-orange-100 text-orange-800" },
  CO_HANG: { text: "Có trong kho", cls: "bg-emerald-100 text-emerald-800" },
};
const nf = new Intl.NumberFormat("vi-VN", { maximumFractionDigits: 3 });

function fmtDate(iso: string | null) {
  if (!iso) return "—";
  const [y, m, d] = iso.slice(0, 10).split("-");
  return `${d}/${m}/${y}`;
}

export function StockTab() {
  const router = useRouter();
  const sp = useSearchParams();
  const initialStatus = sp.get("status") as KhoStockStatus | null;

  const [warehouseId, setWarehouseId] = useState<number | undefined>(
    sp.get("warehouse_id") ? Number(sp.get("warehouse_id")) : undefined
  );
  const [search, setSearch] = useState("");
  const [q, setQ] = useState("");
  const [itemType, setItemType] = useState("");
  const [lot, setLot] = useState("");
  const [status, setStatus] = useState<KhoStockStatus | undefined>(initialStatus ?? undefined);
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");

  const hasRange = Boolean(from || to);
  const { data, isLoading, isError } = useKhoStock({
    warehouse_id: warehouseId,
    q: q || undefined,
    item_type: itemType || undefined,
    lot: lot || undefined,
    status,
    from: from || undefined,
    to: to || undefined,
  });

  const { active, expired } = useMemo(() => {
    const items = data?.items ?? [];
    return { active: items.filter((r) => !r.is_expired), expired: items.filter((r) => r.is_expired) };
  }, [data]);

  const toggle = (s: KhoStockStatus) => setStatus((cur) => (cur === s ? undefined : s));

  const cards: { key: KhoStockStatus; label: string; value: number; icon: typeof AlertTriangle; tone: string }[] = [
    { key: "low", label: "Tồn thấp", value: data?.summary.low_stock ?? 0, icon: PackageMinus, tone: "text-orange-700" },
    { key: "near_expiry", label: "Sắp hết hạn (60 ngày)", value: data?.summary.near_expiry ?? 0, icon: CalendarClock, tone: "text-amber-700" },
    { key: "expired", label: "Quá hạn", value: data?.summary.expired ?? 0, icon: AlertTriangle, tone: "text-red-700" },
  ];

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 className="text-lg font-semibold">Tồn kho {data?.warehouse_label ?? ""}</h2>
          <p className="text-sm text-muted-foreground">
            Tồn theo lô, hạn dùng và tình trạng. Nhân sự chi nhánh chỉ thấy kho của mình.
          </p>
        </div>
        <WarehouseSelect value={warehouseId} onChange={setWarehouseId} />
      </div>

      {/* Thẻ đầu trang: bấm để lọc, số thẻ = số dòng danh sách */}
      <div className="grid gap-3 sm:grid-cols-3">
        {cards.map((c) => (
          <button
            key={c.key}
            type="button"
            onClick={() => toggle(c.key)}
            className={cn(
              "rounded-lg border p-3 text-left transition hover:bg-muted/40",
              status === c.key && "ring-2 ring-primary"
            )}
          >
            <div className="flex items-center gap-2 text-sm text-muted-foreground">
              <c.icon className={cn("h-4 w-4", c.tone)} /> {c.label}
            </div>
            <div className={cn("mt-1 text-2xl font-semibold", c.tone)}>{isLoading ? "…" : c.value}</div>
          </button>
        ))}
      </div>

      {/* Bộ lọc */}
      <div className="flex flex-wrap items-end gap-3">
        <form
          className="relative min-w-[240px] flex-1"
          onSubmit={(e) => {
            e.preventDefault();
            setQ(search.trim());
          }}
        >
          <Search className="absolute left-2 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            className="pl-8"
            placeholder="Tìm theo tên, mã, hoạt chất…"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            onBlur={() => setQ(search.trim())}
          />
        </form>
        <div className="space-y-1">
          <Label className="text-xs">Loại hàng</Label>
          <select
            className="h-9 rounded-md border border-input bg-background px-2 text-sm"
            value={itemType}
            onChange={(e) => setItemType(e.target.value)}
          >
            <option value="">Tất cả</option>
            {Object.entries(ITEM_TYPES).map(([k, v]) => (
              <option key={k} value={k}>{v}</option>
            ))}
          </select>
        </div>
        <div className="space-y-1">
          <Label className="text-xs">Số lô</Label>
          <select
            className="h-9 max-w-[160px] rounded-md border border-input bg-background px-2 text-sm"
            value={lot}
            onChange={(e) => setLot(e.target.value)}
          >
            <option value="">Tất cả lô</option>
            {(data?.lots ?? []).map((l) => (
              <option key={l} value={l}>{l}</option>
            ))}
          </select>
        </div>
        <Button
          type="button"
          variant={status === "near_expiry" ? "default" : "outline"}
          onClick={() => toggle("near_expiry")}
        >
          Gần hết hạn
        </Button>
        <div className="space-y-1">
          <Label className="text-xs">Từ ngày</Label>
          <Input type="date" className="w-[150px]" value={from} onChange={(e) => setFrom(e.target.value)} />
        </div>
        <div className="space-y-1">
          <Label className="text-xs">Đến ngày</Label>
          <Input type="date" className="w-[150px]" value={to} onChange={(e) => setTo(e.target.value)} />
        </div>
      </div>

      {isError && <p className="text-sm text-destructive">Không tải được tồn kho.</p>}
      {isLoading ? (
        <Skeleton className="h-64 w-full" />
      ) : (
        <>
          <StockRows
            rows={active}
            hasRange={hasRange}
            onRequest={(r) => router.push(`/pharmacy/requests/new?drug=${encodeURIComponent(r.drug_id)}${r.warehouse_id ? `&warehouse_id=${r.warehouse_id}` : ""}`)}
          />
          {expired.length > 0 && (
            <div className="space-y-2">
              <h3 className="flex items-center gap-2 font-semibold text-red-700">
                <AlertTriangle className="h-4 w-4" /> Lô quá hạn ({expired.length}) — không được phát
              </h3>
              <StockRows rows={expired} hasRange={hasRange} expired />
            </div>
          )}
        </>
      )}
    </div>
  );
}

function StockRows({
  rows,
  hasRange,
  expired,
  onRequest,
}: {
  rows: KhoStockRow[];
  hasRange: boolean;
  expired?: boolean;
  onRequest?: (r: KhoStockRow) => void;
}) {
  return (
    <div className={cn("overflow-x-auto rounded-md border", expired && "border-red-300")}>
      <table className="w-full text-sm">
        <thead className={cn("bg-muted/60", expired && "bg-red-50")}>
          <tr className="text-left">
            <th className="px-3 py-2">Mã</th>
            <th className="px-3 py-2">Tên hàng</th>
            <th className="px-3 py-2">Loại hàng</th>
            <th className="px-3 py-2">Kho</th>
            <th className="px-3 py-2">Số lô</th>
            <th className="px-3 py-2">HSD (còn lại)</th>
            <th className="px-3 py-2 text-right">Tồn (quy cách)</th>
            <th className="px-3 py-2 text-right">Tồn (ĐV dùng)</th>
            <th className="px-3 py-2 text-right">Đặt trước (ĐV dùng)</th>
            {hasRange && <th className="px-3 py-2 text-right">SL nhập</th>}
            {hasRange && <th className="px-3 py-2 text-right">SL xuất</th>}
            <th className="px-3 py-2">Tình trạng</th>
            <th className="px-3 py-2" />
          </tr>
        </thead>
        <tbody>
          {rows.length === 0 && (
            <tr>
              <td colSpan={hasRange ? 13 : 11} className="px-3 py-6 text-center text-muted-foreground">
                Không có lô nào phù hợp.
              </td>
            </tr>
          )}
          {rows.map((r) => {
            const st = STATUS_LABEL[r.status];
            return (
              <tr key={r.stock_id} className={cn("border-t", expired && "bg-red-50/60 text-red-800")}>
                <td className="px-3 py-2 font-mono text-xs">{r.drug_code}</td>
                <td className="px-3 py-2">
                  <div className="font-medium">{r.drug_name}</div>
                  <div className="text-xs text-muted-foreground">
                    {[r.generic_name, r.strength].filter(Boolean).join(" ")}
                    {r.pack_unit && r.pack_factor > 1 ? ` · ${r.pack_unit} ${r.pack_factor} ${r.unit ?? ""}` : ""}
                  </div>
                </td>
                <td className="px-3 py-2">{ITEM_TYPES[r.item_type] ?? r.item_type}</td>
                <td className="px-3 py-2 text-xs">{r.warehouse_code ?? "—"}</td>
                <td className="px-3 py-2 font-mono text-xs">{r.lot}</td>
                <td className="px-3 py-2 whitespace-nowrap">
                  {fmtDate(r.expiry_date)} · {r.days_to_expiry < 0 ? `−${-r.days_to_expiry}` : r.days_to_expiry} ngày
                </td>
                <td className="px-3 py-2 text-right whitespace-nowrap">{r.qty_pack_text}</td>
                <td className="px-3 py-2 text-right tabular-nums">{nf.format(r.quantity)} {r.unit}</td>
                <td className="px-3 py-2 text-right tabular-nums">{nf.format(r.reserved)}</td>
                {hasRange && <td className="px-3 py-2 text-right tabular-nums">{nf.format(r.in_qty ?? 0)}</td>}
                {hasRange && <td className="px-3 py-2 text-right tabular-nums">{nf.format(r.out_qty ?? 0)}</td>}
                <td className="px-3 py-2">
                  <Badge className={cn("border-0", st.cls)}>{st.text}</Badge>
                </td>
                <td className="px-3 py-2 text-right">
                  {onRequest && r.is_low && (
                    <Button size="sm" variant="outline" onClick={() => onRequest(r)}>
                      Xin hàng
                    </Button>
                  )}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
