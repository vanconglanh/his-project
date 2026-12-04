"use client";

import { useState } from "react";
import { useRouter } from "next/navigation";
import { useMutation } from "@tanstack/react-query";
import { toast } from "sonner";
import { Minus, Plus, Search, ShoppingCart, Trash2 } from "lucide-react";
import { Input } from "@/components/ui/input";
import { Button } from "@/components/ui/button";
import { StockLabelBadge } from "@/components/domain/StockLabelBadge";
import { useDebounce } from "@/lib/hooks/use-debounce";
import { useDrugSearch } from "@/lib/hooks/use-drugs";
import { usePatientSearch } from "@/lib/hooks/use-patients";
import { retailCheckout } from "@/lib/api/billing";
import type { DrugMasterResponse } from "@/lib/api/drugs";
import type { PatientResponse } from "@/lib/api/types";
import { formatCurrency } from "@/lib/utils/format";
import { getErrorMessage } from "@/lib/utils/errors";

type CartLine = { drug: DrugMasterResponse; packs: number };

/** Giá theo quy cách đóng gói: ưu tiên giá quy cách, không có thì giá đơn vị × hệ số. */
const packPrice = (d: DrugMasterResponse) => (d.pack_price && d.pack_price > 0 ? d.pack_price : Number(d.price ?? 0) * Math.max(d.pack_factor ?? 1, 1));
const packLabel = (d: DrugMasterResponse) => {
  const unit = d.pack_unit || d.unit;
  return (d.pack_factor ?? 1) > 1 ? `${unit} ${d.pack_factor} ${d.unit}` : unit;
};

/** K-407: bán lẻ TPCN không có toa — chỉ hàng cho phép bán lẻ, giỏ theo quy cách, chuyển thu ngân tạo hoá đơn nháp. */
export function RetailTab() {
  const router = useRouter();
  const [q, setQ] = useState("");
  const term = useDebounce(q.trim(), 250);
  const { data: drugs, isFetching } = useDrugSearch(term, { retail_only: true, with_stock: true });
  const [cart, setCart] = useState<CartLine[]>([]);
  const [pq, setPq] = useState("");
  const pterm = useDebounce(pq.trim(), 250);
  const [patient, setPatient] = useState<PatientResponse | null>(null);
  const { data: patients } = usePatientSearch({ q: pterm, page_size: 6 }, !patient && pterm.length >= 2);

  const add = (d: DrugMasterResponse) =>
    setCart((c) => (c.some((l) => l.drug.id === d.id) ? c.map((l) => (l.drug.id === d.id ? { ...l, packs: l.packs + 1 } : l)) : [...c, { drug: d, packs: 1 }]));
  const setPacks = (id: string, packs: number) => setCart((c) => c.map((l) => (l.drug.id === id ? { ...l, packs: Math.max(1, packs) } : l)));
  const total = cart.reduce((s, l) => s + packPrice(l.drug) * l.packs, 0);

  const checkout = useMutation({
    mutationFn: () => retailCheckout({ patient_id: patient!.id, items: cart.map((l) => ({ drug_id: l.drug.id, packs: l.packs })) }),
    onSuccess: (b) => {
      toast.success("Đã chuyển thu ngân (hoá đơn nháp)");
      setCart([]);
      router.push(`/billings/${b.id}`);
    },
    onError: (e) => toast.error(getErrorMessage(e, "Không tạo được hoá đơn, vui lòng thử lại")),
  });

  return (
    <div className="grid gap-4 lg:grid-cols-[1.3fr_1fr]" data-testid="retail-tab">
      <section className="space-y-2">
        <div className="relative">
          <Search className="absolute left-2 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <Input value={q} onChange={(e) => setQ(e.target.value)} placeholder="Tìm hàng bán lẻ (TPCN, vật tư được phép bán lẻ)..." className="pl-8" />
        </div>
        <div className="rounded-md border divide-y">
          {!term ? (
            <p className="px-3 py-6 text-center text-sm text-muted-foreground">Gõ tên hoặc mã hàng để tìm</p>
          ) : (drugs ?? []).length === 0 ? (
            <p className="px-3 py-6 text-center text-sm text-muted-foreground">{isFetching ? "Đang tìm…" : "Không có hàng được phép bán lẻ phù hợp"}</p>
          ) : (
            (drugs ?? []).map((d) => (
              <button key={d.id} type="button" onClick={() => add(d)} className="flex w-full items-center justify-between gap-2 px-3 py-2 text-left text-sm hover:bg-accent">
                <span>
                  <span className="font-medium">{d.name_vi}</span>
                  <span className="ml-2 text-xs text-muted-foreground">{d.code} · {packLabel(d)}</span>
                </span>
                <span className="flex items-center gap-2">
                  <StockLabelBadge label={d.stock_label ?? "CHUA_RO"} qty={d.stock_on_hand} />
                  <span className="w-24 text-right">{formatCurrency(packPrice(d))}</span>
                  <Plus className="h-4 w-4 text-primary" />
                </span>
              </button>
            ))
          )}
        </div>
      </section>

      <section className="space-y-3 rounded-md border p-3">
        <p className="flex items-center gap-2 font-medium"><ShoppingCart className="h-4 w-4" />Giỏ hàng</p>
        <div className="space-y-1">
          <label className="text-xs text-muted-foreground" htmlFor="retail-customer">Khách hàng</label>
          {patient ? (
            <div className="flex items-center justify-between rounded-md border px-2 py-1.5 text-sm">
              <span>{patient.full_name} <span className="text-xs text-muted-foreground">{patient.code}</span></span>
              <Button size="sm" variant="ghost" onClick={() => setPatient(null)}>Đổi</Button>
            </div>
          ) : (
            <>
              <Input id="retail-customer" value={pq} onChange={(e) => setPq(e.target.value)} placeholder="Tìm khách theo tên, SĐT, mã..." />
              {(patients?.data ?? []).map((p) => (
                <button key={p.id} type="button" className="block w-full rounded px-2 py-1 text-left text-sm hover:bg-accent" onClick={() => setPatient(p)}>
                  {p.full_name} <span className="text-xs text-muted-foreground">{p.code}</span>
                </button>
              ))}
            </>
          )}
        </div>
        {cart.length === 0 ? (
          <p className="py-4 text-center text-sm text-muted-foreground">Chưa có hàng trong giỏ</p>
        ) : (
          <ul className="divide-y text-sm">
            {cart.map((l) => (
              <li key={l.drug.id} className="flex items-center justify-between gap-2 py-2">
                <span className="min-w-0">
                  <span className="block truncate font-medium">{l.drug.name_vi}</span>
                  <span className="text-xs text-muted-foreground">{packLabel(l.drug)} · {formatCurrency(packPrice(l.drug))}</span>
                </span>
                <span className="flex items-center gap-1">
                  <Button size="icon" variant="outline" className="h-7 w-7" aria-label="Giảm" onClick={() => setPacks(l.drug.id, l.packs - 1)}><Minus className="h-3 w-3" /></Button>
                  <Input type="number" min={1} value={l.packs} aria-label={`Số ${packLabel(l.drug)}`} className="h-7 w-14 text-center" onChange={(e) => setPacks(l.drug.id, Math.trunc(Number(e.target.value)) || 1)} />
                  <Button size="icon" variant="outline" className="h-7 w-7" aria-label="Tăng" onClick={() => setPacks(l.drug.id, l.packs + 1)}><Plus className="h-3 w-3" /></Button>
                  <Button size="icon" variant="ghost" className="h-7 w-7 text-destructive" aria-label="Xoá" onClick={() => setCart((c) => c.filter((x) => x.drug.id !== l.drug.id))}><Trash2 className="h-3 w-3" /></Button>
                </span>
              </li>
            ))}
          </ul>
        )}
        <div className="flex items-center justify-between border-t pt-2 font-semibold">
          <span>Tổng</span><span>{formatCurrency(total)}</span>
        </div>
        <Button className="w-full" disabled={!patient || cart.length === 0 || checkout.isPending} onClick={() => checkout.mutate()} data-testid="retail-checkout">
          {checkout.isPending ? "Đang chuyển..." : "Chuyển thu ngân"}
        </Button>
      </section>
    </div>
  );
}
