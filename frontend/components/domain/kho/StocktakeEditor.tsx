"use client";

import { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { PrintDocButton } from "./PrintDocButton";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Skeleton } from "@/components/ui/skeleton";
import { usePermissions } from "@/lib/hooks/use-permissions";
import { cn } from "@/lib/utils";
import {
  apiErrorMessage, createStocktake, getStocktake, stocktakeAction, updateStocktake, STOCKTAKE_STATUS_LABEL,
} from "@/lib/api/warehouse-docs";
import {
  ApprovalActions, HistoryList, Section, StatusPill, StatusSteps, fmtDate, fmtDateTime, fmtMoney, fmtNum, selectCls, useIsMe, useWarehouseList,
} from "./KhoShared";

/** Mở phiên kiểm kê: chọn kho → hệ thống chụp tồn theo lô. */
export function NewStocktakeForm() {
  const router = useRouter();
  const { data: whs } = useWarehouseList();
  const [wh, setWh] = useState("");
  const [note, setNote] = useState("");
  const create = useMutation({
    mutationFn: () => createStocktake({ warehouse_id: Number(wh), note: note || null }),
    onSuccess: (d) => { toast.success(`Đã mở phiên ${d.code} (${d.line_count} dòng)`); router.push(`/pharmacy/stocktakes/${d.id}`); },
    onError: (e) => toast.error(apiErrorMessage(e, "Không mở được phiên kiểm kê")),
  });
  return (
    <div className="max-w-xl space-y-4">
      <Link href="/pharmacy/stocktakes" className="text-sm text-muted-foreground hover:underline">← Kiểm kê kho</Link>
      <h1 className="text-xl font-semibold">Mở phiên kiểm kê</h1>
      <Section title="Kho kiểm kê">
        <div className="space-y-3">
          <div><Label>Kho</Label>
            <select className={selectCls} value={wh} onChange={(e) => setWh(e.target.value)}>
              <option value="">— Chọn kho —</option>
              {(whs ?? []).filter((w) => w.is_active).map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}
            </select>
          </div>
          <div><Label>Ghi chú</Label><Input value={note} onChange={(e) => setNote(e.target.value)} placeholder="VD: Kiểm kê cuối tháng 12" /></div>
          <p className="text-sm text-muted-foreground">Tồn hệ thống được chụp theo từng lô tại thời điểm mở phiên. Tồn chỉ thay đổi khi kế toán duyệt phiếu điều chỉnh.</p>
          <Button disabled={!wh || create.isPending} onClick={() => create.mutate()}>Mở phiên</Button>
        </div>
      </Section>
    </div>
  );
}

interface Edit { counted: string; reason: string }

export function StocktakeEditor({ id }: { id: string }) {
  const qc = useQueryClient();
  const { has } = usePermissions();
  const { data: d, isLoading } = useQuery({ queryKey: ["kho-st-detail", id], queryFn: () => getStocktake(id) });
  const [edits, setEdits] = useState<Record<string, Edit>>({});
  const [note, setNote] = useState("");
  const [onlyDiff, setOnlyDiff] = useState(false);
  const [q, setQ] = useState("");
  const isMine = useIsMe(d?.maker_id);

  useEffect(() => {
    if (!d) return;
    setNote(d.note ?? "");
    setEdits(Object.fromEntries(d.items.map((i) => [i.id, { counted: i.counted_qty == null ? "" : String(i.counted_qty), reason: i.reason ?? "" }])));
  }, [d]);

  const editable = d?.status === "DRAFT" && has("stocktake.write") && d.warehouse_id != null;
  const dirty = useMemo(() => !!d && d.items.some((i) => {
    const e = edits[i.id];
    return e && (e.counted !== (i.counted_qty == null ? "" : String(i.counted_qty)) || e.reason !== (i.reason ?? ""));
  }), [d, edits]);

  const set = (data: Awaited<ReturnType<typeof getStocktake>>) => { qc.setQueryData(["kho-st-detail", id], data); qc.invalidateQueries({ queryKey: ["kho-st"] }); };
  const save = useMutation({
    mutationFn: () => updateStocktake(id, {
      note: note || null,
      items: d!.items.map((i) => ({ item_id: i.id, counted_qty: edits[i.id]?.counted === "" ? null : Number(edits[i.id]?.counted), reason: edits[i.id]?.reason || null })),
    }),
    onSuccess: (x) => { set(x); toast.success("Đã lưu số đếm"); },
    onError: (e) => toast.error(apiErrorMessage(e, "Lưu thất bại")),
  });
  const act = useMutation({
    mutationFn: (a: "submit" | "recall" | "cancel") => stocktakeAction(id, a),
    onSuccess: (x) => { set(x); toast.success("Đã cập nhật phiên kiểm kê"); },
    onError: (e) => toast.error(apiErrorMessage(e)),
  });

  if (isLoading || !d) return <Skeleton className="h-96 w-full" />;
  const rows = d.items.filter((i) => {
    const e = edits[i.id];
    const diff = e && e.counted !== "" ? Number(e.counted) - i.system_qty : null;
    if (onlyDiff && !diff) return false;
    const s = q.trim().toLowerCase();
    return !s || `${i.drug_code} ${i.drug_name} ${i.lot_no}`.toLowerCase().includes(s);
  });

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <Link href="/pharmacy/stocktakes" className="text-sm text-muted-foreground hover:underline">← Kiểm kê kho</Link>
          <h1 className="text-xl font-semibold">Phiên kiểm kê {d.code}{d.adjust_no && <span className="ml-2 text-base text-muted-foreground">· Phiếu điều chỉnh {d.adjust_no}</span>}</h1>
          <div className="mt-1 flex flex-wrap gap-2 text-sm">
            <StatusPill status={d.status} label={STOCKTAKE_STATUS_LABEL[d.status] ?? d.status} />
            <span className="text-muted-foreground">{d.warehouse_code ?? "—"} · {fmtDate(d.stocktake_date)} · {d.maker_name ?? "—"}</span>
          </div>
        </div>
        <div className="flex flex-wrap gap-2">
          {editable && <Button size="sm" variant="outline" disabled={!dirty || save.isPending} onClick={() => save.mutate()}>Lưu số đếm</Button>}
          {editable && <Button size="sm" variant="ghost" onClick={() => { if (confirm("Hủy phiên kiểm kê này?")) act.mutate("cancel"); }}>Hủy phiên</Button>}
          {editable && <Button size="sm" disabled={dirty || !d.can_submit || act.isPending} title={dirty ? "Lưu số đếm trước" : undefined} onClick={() => act.mutate("submit")}>Gửi duyệt điều chỉnh</Button>}
          {d.status === "PENDING_APPROVAL" && isMine && <Button size="sm" variant="outline" onClick={() => act.mutate("recall")}>Thu hồi</Button>}
          <PrintDocButton kind="stocktakes" id={id} size="sm" />
          {d.status === "PENDING_APPROVAL" && <ApprovalActions pendingApprovalId={d.pending_approval_id} isMine={isMine} />}
        </div>
      </div>

      <StatusSteps current={d.status === "CANCELLED" ? "DRAFT" : d.status} steps={[
        { key: "DRAFT", label: "Đang kiểm", sub: `${d.counted_lines}/${d.line_count} dòng đã đếm` },
        { key: "PENDING_APPROVAL", label: "Chờ kế toán duyệt", sub: d.submitted_at ? fmtDateTime(d.submitted_at) : null },
        { key: "APPROVED", label: "Đã điều chỉnh tồn", sub: d.approved_at ? `${d.approved_by_name ?? ""} · ${fmtDateTime(d.approved_at)}` : null },
      ]} />

      {d.reject_reason && d.status === "DRAFT" && <div className="rounded-md border border-red-200 bg-red-50 p-3 text-sm text-red-700">Kế toán từ chối: {d.reject_reason}</div>}

      <div className="grid gap-3 sm:grid-cols-4">
        {[["Số dòng", fmtNum(d.line_count)], ["Đã đếm", fmtNum(d.counted_lines)], ["Dòng lệch", fmtNum(d.diff_lines)], ["Giá trị lệch", fmtMoney(d.diff_value)]].map(([k, v]) => (
          <div key={k} className="rounded-md border p-3"><div className="text-xs text-muted-foreground">{k}</div><div className="text-lg font-semibold">{v}</div></div>
        ))}
      </div>

      <Section title="Chi tiết kiểm đếm">
        <div className="mb-3 flex flex-wrap items-center gap-3">
          <Input className="max-w-xs" placeholder="Tìm mã, tên, lô…" value={q} onChange={(e) => setQ(e.target.value)} />
          <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={onlyDiff} onChange={(e) => setOnlyDiff(e.target.checked)} />Chỉ dòng lệch</label>
          {editable && <Button size="sm" variant="ghost" onClick={() => setEdits((m) => Object.fromEntries(d.items.map((i) => [i.id, m[i.id]?.counted ? m[i.id] : { counted: String(i.system_qty), reason: m[i.id]?.reason ?? "" }])))}>Điền SL đếm = tồn hệ thống cho dòng trống</Button>}
        </div>
        <div className="overflow-x-auto">
          <table className="w-full text-sm">
            <thead><tr className="border-b text-left text-muted-foreground">
              <th className="py-2">Hàng</th><th>Lô</th><th>HSD</th><th className="text-right">Tồn hệ thống</th><th className="text-right">SL đếm</th><th className="text-right">Chênh lệch</th><th>Lý do điều chỉnh</th>
            </tr></thead>
            <tbody>
              {rows.length === 0 && <tr><td colSpan={7} className="py-6 text-center text-muted-foreground">Không có dòng.</td></tr>}
              {rows.map((i) => {
                const e = edits[i.id] ?? { counted: "", reason: "" };
                const diff = e.counted === "" ? null : Number(e.counted) - i.system_qty;
                const needReason = !!diff && e.reason.trim().length < 3;
                return (
                  <tr key={i.id} className="border-b align-top">
                    <td className="py-2"><div className="font-medium">{i.drug_name}</div><div className="text-xs text-muted-foreground">{i.drug_code} · {i.unit}</div></td>
                    <td className="font-mono">{i.lot_no ?? "—"}</td>
                    <td>{fmtDate(i.expiry_date)}</td>
                    <td className="text-right">{fmtNum(i.system_qty)}</td>
                    <td className="text-right">{editable
                      ? <Input className="ml-auto w-24 text-right" type="number" min={0} value={e.counted} onChange={(ev) => setEdits((m) => ({ ...m, [i.id]: { ...e, counted: ev.target.value } }))} />
                      : fmtNum(i.counted_qty)}</td>
                    <td className={cn("text-right font-medium", diff && diff > 0 && "text-emerald-600", diff && diff < 0 && "text-red-600")}>{diff == null ? "—" : diff > 0 ? `+${fmtNum(diff)}` : fmtNum(diff)}</td>
                    <td>{editable
                      ? <Input className={cn("min-w-48", needReason && "border-red-400")} disabled={!diff} placeholder={diff ? "Bắt buộc khi lệch" : ""} value={e.reason} onChange={(ev) => setEdits((m) => ({ ...m, [i.id]: { ...e, reason: ev.target.value } }))} />
                      : (i.reason ?? "—")}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        {editable && <div className="mt-3"><Label>Ghi chú phiên</Label><Input value={note} onChange={(e) => setNote(e.target.value)} /></div>}
        {editable && !d.can_submit && !dirty && <p className="mt-2 text-sm text-amber-700">{d.items.find((i) => i.line_error)?.line_error ?? "Chưa có dòng lệch để điều chỉnh."}</p>}
      </Section>

      <Section title="Lịch sử"><HistoryList history={d.history} /></Section>
    </div>
  );
}
