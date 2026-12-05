"use client";

import { useState } from "react";
import { Copy, Search } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle,
} from "@/components/ui/dialog";
import { AdminEmpty, AdminLoading, apiErrorOf } from "@/components/domain/AdminStates";
import { useBranches } from "@/lib/hooks/use-branches";
import { useBranchCatalog, useCopyBranchCatalog } from "@/lib/hooks/use-branch-config";
import { useDebounce } from "@/lib/hooks/use-debounce";
import { useHasPermission } from "@/lib/hooks/use-users";
import type { BranchCatalogRow, CatalogStatus } from "@/lib/api/branch-config";
import { formatNumber } from "@/lib/utils/format";

const STATUS_LABEL: Record<CatalogStatus, string> = { STANDARD: "Giá chuẩn", OVERRIDE: "Giá riêng", HIDDEN: "Không bán" };

function money(v: number | null | undefined, unit?: string | null) {
  if (v == null) return "—";
  return `${formatNumber(v)} ₫${unit ? ` / ${unit}` : ""}`;
}

/** Danh mục thuốc theo chi nhánh (Figma 660-216) + hộp thoại Sao chép cấu hình danh mục (660-360). */
export function BranchCatalogPanel() {
  const { data: branches } = useBranches();
  const list = branches?.data ?? [];
  const [picked, setPicked] = useState<number | null>(null);
  const branchId = picked ?? list[0]?.id ?? null;
  const [q, setQ] = useState("");
  const dq = useDebounce(q, 300);
  const { data, isLoading, error } = useBranchCatalog(branchId, dq);
  const canCopy = useHasPermission("drug.price_override");
  const [copyOpen, setCopyOpen] = useState(false);

  return (
    <section className="space-y-3 rounded-xl border bg-card p-4">
      <div className="flex flex-wrap items-center gap-3">
        <h3 className="text-sm font-semibold">Danh mục thuốc theo chi nhánh</h3>
        <div className="flex items-center gap-2">
          <label htmlFor="cat-branch" className="text-sm">Chi nhánh</label>
          <select id="cat-branch" className="h-9 rounded-md border bg-background px-2 text-sm"
            value={branchId ?? ""} onChange={(e) => setPicked(Number(e.target.value))}>
            {list.map((b) => <option key={b.id} value={b.id}>{b.code} · {b.name}</option>)}
          </select>
        </div>
        <div className="relative min-w-[200px] flex-1 max-w-xs">
          <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <Input className="pl-9" placeholder="Tìm mã, tên hàng..." value={q} onChange={(e) => setQ(e.target.value)} />
        </div>
        {canCopy && (
          <Button size="sm" variant="outline" disabled={branchId == null} onClick={() => setCopyOpen(true)}>
            <Copy className="mr-1 h-4 w-4" />Sao chép cấu hình
          </Button>
        )}
      </div>
      <p className="text-xs text-muted-foreground">
        Hàng mới vào danh mục pháp nhân mặc định bán ở mọi chi nhánh với giá chuẩn. Giá chuẩn lấy từ danh mục pháp nhân.
        {data?.catalog_source ? ` Nguồn cấu hình: ${data.catalog_source}.` : ""}
      </p>

      {isLoading ? <AdminLoading rows={4} /> : error ? (
        <p role="alert" className="text-sm text-destructive">{apiErrorOf(error).message}</p>
      ) : (data?.rows ?? []).length === 0 ? (
        <AdminEmpty title="Không có hàng hoá nào" />
      ) : (
        <div className="overflow-x-auto rounded-lg border">
          <table className="w-full text-sm">
            <thead className="text-xs text-muted-foreground">
              <tr className="border-b">
                <th className="px-3 py-2 text-left font-medium">Mã</th>
                <th className="px-3 py-2 text-left font-medium">Hàng hoá</th>
                <th className="px-3 py-2 text-left font-medium">Bán tại chi nhánh</th>
                <th className="px-3 py-2 text-right font-medium">Giá chuẩn (ĐV dùng)</th>
                <th className="px-3 py-2 text-right font-medium">Giá chi nhánh (ĐV dùng)</th>
                <th className="px-3 py-2 text-right font-medium">Giá chuẩn (quy cách)</th>
                <th className="px-3 py-2 text-right font-medium">Giá chi nhánh (quy cách)</th>
                <th className="px-3 py-2 text-left font-medium">Trạng thái</th>
              </tr>
            </thead>
            <tbody>
              {data!.rows.map((r) => <CatalogRow key={r.drug_id} r={r} />)}
            </tbody>
          </table>
        </div>
      )}

      {branchId != null && (
        <CopyCatalogDialog open={copyOpen} onOpenChange={setCopyOpen} targetId={branchId}
          branches={list.map((b) => ({ id: b.id, label: `${b.code} · ${b.name}` }))} />
      )}
    </section>
  );
}

function CatalogRow({ r }: { r: BranchCatalogRow }) {
  return (
    <tr className="border-b last:border-0">
      <td className="px-3 py-2 font-mono text-xs">{r.code}</td>
      <td className="px-3 py-2">
        <div className="font-medium">{r.name}</div>
        <div className="text-xs text-muted-foreground">{[r.strength, r.pack_desc].filter(Boolean).join(" · ")}</div>
      </td>
      <td className="px-3 py-2">{r.sold_at_branch ? "Bán" : "Không bán"}</td>
      <td className="px-3 py-2 text-right">{money(r.standard_price, r.unit)}</td>
      <td className="px-3 py-2 text-right">{r.status === "OVERRIDE" ? money(r.branch_price, r.unit) : "—"}</td>
      <td className="px-3 py-2 text-right">{money(r.standard_pack_price, r.pack_unit)}</td>
      <td className="px-3 py-2 text-right">{r.status === "OVERRIDE" ? money(r.branch_pack_price, r.pack_unit) : "—"}</td>
      <td className="px-3 py-2">{STATUS_LABEL[r.status] ?? r.status}</td>
    </tr>
  );
}

function CopyCatalogDialog({ open, onOpenChange, targetId, branches }: {
  open: boolean; onOpenChange: (o: boolean) => void; targetId: number; branches: { id: number; label: string }[];
}) {
  const copy = useCopyBranchCatalog();
  const [mode, setMode] = useState<"legal" | "branch">("legal");
  const [sourceId, setSourceId] = useState<number | null>(null);
  const [include, setInclude] = useState(true);
  const [err, setErr] = useState<string | null>(null);
  const sources = branches.filter((b) => b.id !== targetId);
  const target = branches.find((b) => b.id === targetId);

  function submit() {
    setErr(null);
    const src = mode === "branch" ? (sourceId ?? sources[0]?.id ?? null) : null;
    if (mode === "branch" && src == null) { setErr("Chọn chi nhánh nguồn."); return; }
    copy.mutate(
      { target_branch_id: targetId, source_branch_id: src, include_overrides: mode === "branch" && include },
      { onSuccess: () => { toast.success("Đã sao chép cấu hình danh mục"); onOpenChange(false); },
        onError: (e) => setErr(apiErrorOf(e).message) },
    );
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Sao chép cấu hình danh mục</DialogTitle>
          <DialogDescription>
            Đích: {target?.label}. Cấu hình hiện có của chi nhánh đích sẽ bị ghi đè. Không đổi hoá đơn đã xác nhận.
          </DialogDescription>
        </DialogHeader>
        <div className="space-y-3">
          <Label>Nguồn</Label>
          <label className="flex items-start gap-2 text-sm">
            <input type="radio" name="src" checked={mode === "legal"} onChange={() => setMode("legal")} />
            <span><b>Danh mục pháp nhân</b><br /><span className="text-xs text-muted-foreground">Giá chuẩn, mọi hàng bán</span></span>
          </label>
          <label className="flex items-start gap-2 text-sm">
            <input type="radio" name="src" checked={mode === "branch"} onChange={() => setMode("branch")} />
            <span><b>Chi nhánh khác</b></span>
          </label>
          {mode === "branch" && (
            <div className="space-y-2 pl-6">
              <select className="h-9 w-full rounded-md border bg-background px-2 text-sm"
                value={sourceId ?? sources[0]?.id ?? ""} onChange={(e) => setSourceId(Number(e.target.value))}>
                {sources.map((b) => <option key={b.id} value={b.id}>{b.label}</option>)}
              </select>
              <label className="flex items-center gap-2 text-sm">
                <input type="checkbox" checked={include} onChange={(e) => setInclude(e.target.checked)} />
                Gồm giá riêng và hàng không bán
              </label>
            </div>
          )}
          {err && <p role="alert" className="text-sm text-destructive">{err}</p>}
        </div>
        <DialogFooter>
          <Button variant="ghost" onClick={() => onOpenChange(false)}>Hủy</Button>
          <Button onClick={submit} disabled={copy.isPending}>{copy.isPending ? "Đang sao chép..." : "Sao chép"}</Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
